using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Threading;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// Wire format for co-op play. Every frame is [int32 length][byte kind][payload], little endian,
    /// where length counts the kind byte and the payload.
    /// </summary>
    public enum CoopFrameKind : byte
    {
        //guest -> host
        Hello = 1,        //int32 protocol version, string player name, string the ticket from an earlier connection to this host (empty: none)
        Command = 2,      //a serialized VMNetCommand
        SpeedRequest = 3, //byte speed (0 pause, 1-3 as on the clock)
        ContentRequest = 4, //int32 n, int32[n] indices into the host's manifest of files to send
        Ready = 5,        //empty: the guest has what it needs and can be given the lot
        HouseRequest = 6, //int32 n, string[n] names of house files to send
        CasEdit = 7,      //a packed CoopCasState: the family in Create-a-Family as the guest, holding control, has changed it
        CasRelease = 8,   //empty: the guest gives control of Create-a-Family back to the host
        Pointer = 9,      //float32 x, float32 y, byte shown: where the guest's mouse is on the neighbourhood picture

        ModReport = 10,   //a packed CoopModReport: how the guest's mods differ from the host's. Not sent if they do not
        TripAnswer = 11,  //byte: whether this player's Sim comes along on the trip it was asked about
        Leave = 12,       //empty: this player is leaving on purpose. A connection that ends without it was lost
        Password = 14,    //byte[32]: proof that this player knows the password, for the salt it was sent. See CoopPassword
        Say = 13,         //string: a chat message from this player

        //host -> guest
        Welcome = 16,     //uint32 the guest's player ID in the VM, string host game version, int32 n, byte[n] a packed CoopManifest
        Reject = 17,      //string reason
        Tick = 18,        //byte n, int16[n] game speed for each tick (n is 0 when unknown), int32[n] the family's money after each, byte[n] the CoopRules in each, then a serialized VMNetTickList
        Direct = 19,      //a serialized VMNetCommand, run immediately by this guest only
        Players = 21,     //int32 n, then the player ID (uint32) and name (string) of everyone in the session, the host's first
        ContentFile = 22, //int32 index into the host's manifest, then that file's bytes
        Lobby = 23,       //a packed CoopWorld: the host's neighbourhood as it is now, for the neighbourhood screen
        Scene = 24,       //byte CoopScene where the host is, uint16 area, int32 house being viewed (0 none), int32 family being moved in (-1 none)
        HouseFile = 25,   //string name, then that house file's bytes
        Cas = 26,         //uint32 the player who holds control in Create-a-Family, then a packed CoopCasState: the family as it stands
        Notice = 27,      //string: something to tell this guest, shown as a dialog
        Pointers = 28,    //uint32 player, float32 x, float32 y, byte shown: where another player's mouse is on the neighbourhood picture
        World = 20,       //a packed CoopWorld: the host's neighbourhood as of the lot state in the Tick frame that follows

        //either way
        Ping = 29,        //empty: sent when there is nothing else to say, so a dead connection can be told from a quiet one

        ModAnswer = 30,   //byte: from a guest, whether its player agrees to play with different mods. From the host, 1: both do

        //host -> guest
        TripQuestion = 31, //byte 1 to ask this player whether their Sim comes along on a trip or 0 to say somebody else is asked, string text, string the Sim's name. Empty: it is settled
        News = 32,        //string: something that just happened, shown for a moment at the top of the screen

        Ticket = 33,      //string: says who this guest is, should they have to connect again. Comes before Welcome

        Chat = 34,        //uint32 player, string: what a player said. Everyone gets it from the host, the one who said it too

        PasswordWanted = 35, //byte: whether the last one was wrong, byte[16] a salt. Comes instead of Ticket and Welcome until the password is right

        Weather = 36,     //int16: what the host's weather is set to (see WeatherController). Automatic weather follows the lot's clock, so it needs no more
        Hold = 37,        //int16: from a guest, the object it has picked up to move, or 0 when it lets go
        Holds = 38,       //from the host: int32 n, then for each of n players that hold something, uint32 player, int16 object
        PingAsk = 39,     //either way: int64, whatever the sender likes. Answered at once with PingAnswer and the same number
        PingAnswer = 40,  //either way
        SpeedLock = 41,   //byte: from the host, the speed button (1-3, or 4 for pause) it has locked the game to, or 0

        //never sent: queued locally when a connection ends. payload is a UTF8 reason, possibly empty
        Closed = 255
    }

    /// <summary>The host's settings that change what Sims do, so that everyone's game has to go by them.</summary>
    [Flags]
    public enum CoopRules : byte
    {
        FreeWill = 1,  //Sims do things by themselves
        Reactions = 2  //players choose how their Sim takes what another player's Sim does
    }

    /// <summary>
    /// Which part of the game the host is in. Guests follow.
    /// </summary>
    public enum CoopScene : byte
    {
        None = 0,
        Neighbourhood = 1, //choosing a house. The area and the house being looked at say where
        Lot = 2,           //playing a lot: its state and ticks follow
        CreateFamily = 3   //in Create-a-Family
    }

    public struct CoopFrame
    {
        public CoopConnection Connection;
        public CoopFrameKind Kind;
        public byte[] Data;
    }

    public static class CoopProtocol
    {
        public const int Version = 21;
        public const int DefaultPort = 37565;
        public const int MaxFrameSize = 64 * 1024 * 1024; //lot states are a few MB at most

        /// <summary>The host's player ID in the VM (what TS1GameScreen sets as vm.MyUID).</summary>
        public const uint HostPlayerID = 65537;

        /// <summary>The first player ID given to a guest. The host's own IDs (1 and 65537) are well below it.</summary>
        public const uint FirstGuestID = 0x20000;

        public static bool IsGuestID(uint id)
        {
            return id >= FirstGuestID && id < uint.MaxValue - 1;
        }
    }

    /// <summary>
    /// One TCP connection. Frames are read and written on background threads, so the game thread never
    /// blocks on a slow peer. Received frames go into the shared queue the owner polls once per frame.
    /// </summary>
    public class CoopConnection
    {
        public readonly string RemoteAddress;
        public object Tag; //the owner's per-connection state

        private readonly TcpClient Socket;
        private readonly NetworkStream Stream;
        private readonly ConcurrentQueue<CoopFrame> Incoming;
        private readonly BlockingCollection<byte[]> Outgoing = new BlockingCollection<byte[]>();
        private int ClosedFlag;

        private const int SilenceTimeout = 30000; //ms without hearing anything before the other side counts as gone
        private const int PingAskInterval = 2000; //ms between measurements of how long the other side takes to answer
        private long QueuedByteCount;

        private readonly double[] RoundTrips = new double[5]; //the last few measurements, in ms
        private int RoundTripCount;

        /// <summary>
        /// How long a message takes to get to the other side and back, in ms, or null if it is not known yet.
        /// The middle one of the last few measurements, so that a single slow one does not make it jump.
        /// </summary>
        public int? Ping
        {
            get
            {
                lock (RoundTrips)
                {
                    var count = Math.Min(RoundTripCount, RoundTrips.Length);
                    if (count == 0) return null;
                    var sorted = RoundTrips.AsSpan(0, count).ToArray();
                    Array.Sort(sorted);
                    return (int)Math.Round(sorted[count / 2]);
                }
            }
        }

        public bool Closed { get { return ClosedFlag != 0; } }

        /// <summary>Bytes handed to Send that have not been written to the socket yet.</summary>
        public long QueuedBytes { get { return Interlocked.Read(ref QueuedByteCount); } }

        public CoopConnection(TcpClient socket, ConcurrentQueue<CoopFrame> incoming)
        {
            Socket = socket;
            Socket.NoDelay = true;
            Stream = socket.GetStream();
            Stream.ReadTimeout = SilenceTimeout;
            Incoming = incoming;
            try { RemoteAddress = socket.Client.RemoteEndPoint.ToString(); }
            catch { RemoteAddress = "unknown"; }

            new Thread(ReadLoop) { IsBackground = true, Name = "Coop read" }.Start();
            new Thread(WriteLoop) { IsBackground = true, Name = "Coop write" }.Start();
        }

        public void Send(CoopFrameKind kind, byte[] payload)
        {
            Send(kind, payload, null);
        }

        /// <summary>Sends a frame whose payload is header followed by body (either can be null).</summary>
        public void Send(CoopFrameKind kind, byte[] header, byte[] body)
        {
            if (Closed) return;
            var headerLen = header?.Length ?? 0;
            var bodyLen = body?.Length ?? 0;
            var frame = new byte[5 + headerLen + bodyLen];
            BitConverter.TryWriteBytes(new Span<byte>(frame, 0, 4), 1 + headerLen + bodyLen);
            frame[4] = (byte)kind;
            if (headerLen > 0) Buffer.BlockCopy(header, 0, frame, 5, headerLen);
            if (bodyLen > 0) Buffer.BlockCopy(body, 0, frame, 5 + headerLen, bodyLen);
            Interlocked.Add(ref QueuedByteCount, frame.Length);
            try { Outgoing.Add(frame); }
            catch (InvalidOperationException) { } //closed meanwhile
        }

        public void Close(string reason = "")
        {
            if (Interlocked.Exchange(ref ClosedFlag, 1) != 0) return;
            try { Outgoing.CompleteAdding(); } catch { }
            try { Socket.Close(); } catch { }
            Incoming.Enqueue(new CoopFrame
            {
                Connection = this,
                Kind = CoopFrameKind.Closed,
                Data = System.Text.Encoding.UTF8.GetBytes(reason ?? "")
            });
        }

        private void ReadLoop()
        {
            var reason = "Connection lost.";
            try
            {
                var lengthBytes = new byte[4];
                while (!Closed)
                {
                    ReadExactly(lengthBytes, 4);
                    var length = BitConverter.ToInt32(lengthBytes, 0);
                    if (length < 1 || length > CoopProtocol.MaxFrameSize) throw new IOException("Bad frame size " + length);
                    var body = new byte[length];
                    ReadExactly(body, length);

                    var kind = (CoopFrameKind)body[0];
                    if (kind == CoopFrameKind.Closed) continue; //local only, never accepted from the wire
                    if (kind == CoopFrameKind.Ping) continue; //arriving was all it had to do
                    var data = new byte[length - 1];
                    Buffer.BlockCopy(body, 1, data, 0, length - 1);
                    if (kind == CoopFrameKind.PingAsk)
                    {
                        //answered from here, so that what is measured is the connection and not how busy the game is
                        if (data.Length == 8) Send(CoopFrameKind.PingAnswer, data);
                        continue;
                    }
                    if (kind == CoopFrameKind.PingAnswer)
                    {
                        if (data.Length != 8) continue;
                        var took = Stopwatch.GetElapsedTime(BitConverter.ToInt64(data, 0)).TotalMilliseconds;
                        if (took < 0 || took > SilenceTimeout) continue;
                        lock (RoundTrips) RoundTrips[RoundTripCount++ % RoundTrips.Length] = took;
                        continue;
                    }
                    Incoming.Enqueue(new CoopFrame { Connection = this, Kind = kind, Data = data });
                }
            }
            catch (IOException e) when ((e.InnerException as SocketException)?.SocketErrorCode == SocketError.TimedOut)
            {
                reason = "Connection lost: the other player's game stopped answering.";
            }
            catch (Exception)
            {
                //fall through to close
            }
            Close(reason);
        }

        private void ReadExactly(byte[] buffer, int count)
        {
            var offset = 0;
            while (offset < count)
            {
                var read = Stream.Read(buffer, offset, count - offset);
                if (read <= 0) throw new EndOfStreamException();
                offset += read;
            }
        }

        private void WriteLoop()
        {
            try
            {
                //pings come from this thread, not the game's, so a game busy loading a lot still answers
                var ping = new byte[] { 1, 0, 0, 0, (byte)CoopFrameKind.Ping };
                var ask = new byte[13];
                ask[0] = 9;
                ask[4] = (byte)CoopFrameKind.PingAsk;
                var asked = Stopwatch.GetTimestamp();
                while (!Outgoing.IsCompleted)
                {
                    if (Stopwatch.GetElapsedTime(asked).TotalMilliseconds >= PingAskInterval && !Closed)
                    {
                        asked = Stopwatch.GetTimestamp();
                        BitConverter.TryWriteBytes(new Span<byte>(ask, 5, 8), asked);
                        Stream.Write(ask, 0, ask.Length);
                    }
                    if (!Outgoing.TryTake(out var frame, PingAskInterval))
                    {
                        if (!Closed) Stream.Write(ping, 0, ping.Length);
                        continue;
                    }
                    Stream.Write(frame, 0, frame.Length);
                    Interlocked.Add(ref QueuedByteCount, -frame.Length);
                }
            }
            catch (Exception)
            {
                //fall through to close
            }
            Close("Connection lost.");
        }
    }
}
