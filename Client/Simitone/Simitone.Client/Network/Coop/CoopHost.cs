using FSO.SimAntics.NetPlay.Model;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Simitone.Client.Network.Coop
{
    public enum CoopGuestChange
    {
        Joined,
        Returned, //has played here before
        Left,     //on purpose
        Lost      //the connection dropped
    }

    /// <summary>
    /// The host's side of a co-op session: accepts guests and relays between them and the lot's driver.
    /// The session outlives any one lot - when the host moves to another lot, <see cref="Attach"/> hands
    /// the connected guests to the new lot's driver and they are sent its state.
    /// Everything except accepting connections and sending object files happens on the game thread, in <see cref="Update"/>.
    ///
    /// A guest joins in steps: it says Hello, is sent a Welcome with this game's files listed, and compares them with
    /// its own. If they differ it says how (ModReport), and both players have to agree to go on (ModAnswer). It then
    /// asks for the files it lacks (ContentRequest), and says Ready once it has them. Only then is it told where the
    /// host is (<see cref="Greeting"/>) and, if that is on a lot, given the lot.
    /// </summary>
    public class CoopHost
    {
        public int Port { get; private set; }

        /// <summary>The guests that are playing. Guests still fetching objects are not counted.</summary>
        public int GuestCount { get { return Guests.Count; } }

        /// <summary>This game's version, which each guest compares with its own.</summary>
        public string GameVersion = SimitoneVersion.Current;

        /// <summary>
        /// This game's object files, which each guest compares with its own and fetches what it lacks from.
        /// Guests that arrive before it is ready wait for it.
        /// </summary>
        public Task<CoopManifest> Content = Task.FromResult(new CoopManifest());

        /// <summary>The name of this game's player, for guests to see. May be empty.</summary>
        public string HostName;

        /// <summary>What guests have to know to join, or empty to let in anyone. A change only matters to those who come after.</summary>
        public string Password = "";

        /// <summary>A connection that said hello and has yet to give the password.</summary>
        private class Stranger
        {
            public byte[] Hello;
            public byte[] Salt;
            public int Wrong;
        }

        private const int MaxPasswordTries = 5; //on one connection
        private readonly CoopPasswordGuard Guard = new CoopPasswordGuard();

        /// <summary>How many object files have been sent to guests.</summary>
        public int ContentFilesSent { get { return SentCount; } }

        /// <summary>
        /// The frames to send a guest the moment it is ready, before anything about a lot: where the host is, and
        /// its neighbourhood if that is what it is looking at.
        /// </summary>
        public Func<List<KeyValuePair<CoopFrameKind, byte[]>>> Greeting;

        /// <summary>
        /// Reads one of this game's house files by name, for guests that ask for it. Called off the game thread.
        /// </summary>
        public Func<string, byte[]> ReadHouse;

        /// <summary>A guest (by player ID) asked for a game speed (0 pause, 1-3 as on the clock).</summary>
        public event Action<uint, int> OnSpeedRequest;
        /// <summary>A guest (an ID and their name) came or went.</summary>
        public event Action<uint, string, CoopGuestChange> OnGuestChange;
        /// <summary>
        /// A guest that is joining (an ID and their name) has different mods. The guest waits for <see cref="AnswerMods"/>
        /// if the two can play together. If not, it has been turned away already.
        /// </summary>
        public event Action<uint, string, CoopModReport> OnModsDiffer;
        /// <summary>
        /// A guest whose mods differ no longer waits for this player's answer: they declined themselves (true), or left (false).
        /// </summary>
        public event Action<uint, string, CoopModReport, bool> OnModsDropped;
        /// <summary>A guest is being sent this many object files, of this many bytes. The string is their name.</summary>
        public event Action<string, int, long> OnContentRequest;
        /// <summary>A guest (by player ID) sent its changes to the family in Create-a-Family (a packed CoopCasState).</summary>
        public event Action<uint, byte[]> OnCasEdit;
        /// <summary>A guest (by player ID) gave control of Create-a-Family back.</summary>
        public event Action<uint> OnCasRelease;
        /// <summary>A guest (by player ID) answered whether their Sim comes along on a trip.</summary>
        public event Action<uint, bool> OnTripAnswer;
        /// <summary>A guest (by player ID) picked up an object to move, or let go of it (0).</summary>
        public event Action<uint, short> OnHold;
        /// <summary>A guest (by player ID) said something in the chat.</summary>
        public event Action<uint, string> OnSay;
        /// <summary>A guest (by player ID) moved its mouse over the neighbourhood: where to, and whether it is on it at all.</summary>
        public event Action<uint, float, float, bool> OnPointer;

        /// <summary>
        /// Someone who has been let in. If their connection drops and they come back with the ticket, they are the same
        /// player as before: they get their Sim back, and nobody is asked about their mods again.
        /// </summary>
        private class Ticket
        {
            public uint PlayerID;
            public string Name;
            public bool Played;       //got as far as playing
            public string AgreedMods; //the mod differences both players agreed to
        }

        private readonly Dictionary<string, Ticket> Tickets = new Dictionary<string, Ticket>();

        private class GuestState
        {
            public Ticket Ticket;
            public VMNetClient Client;
            public bool Ready;           //has its objects and is in Guests
            public bool AskedForContent; //one request per guest
            public CoopModReport Report; //how its mods differ from ours, or null if it did not say they do
            public bool GuestAgreed;     //to play although they do
            public bool HostAgreed;
            public bool TurnedAway;

            public bool Undecided { get { return Report != null && !(GuestAgreed && HostAgreed); } }
        }

        //a guest is only sent more object files while less than this is waiting to go out to it
        private const long MaxQueuedContent = 8 * 1024 * 1024;

        private TcpListener Listener;
        private volatile bool Running;
        private readonly ConcurrentQueue<CoopFrame> Incoming = new ConcurrentQueue<CoopFrame>();
        private readonly List<VMNetClient> Guests = new List<VMNetClient>();
        private readonly ConcurrentDictionary<CoopConnection, bool> Connections = new ConcurrentDictionary<CoopConnection, bool>(); //every open one, even before its Hello
        private readonly List<KeyValuePair<CoopConnection, byte[]>> WaitingHellos = new List<KeyValuePair<CoopConnection, byte[]>>();
        private byte[] PackedContent;
        private CoopServerDriver Driver;
        private uint NextGuestID = CoopProtocol.FirstGuestID;
        private int SentCount;

        public void Start(int port)
        {
            Port = port;
            Listener = new TcpListener(IPAddress.Any, port);
            Listener.Start();
            Running = true;
            new Thread(AcceptLoop) { IsBackground = true, Name = "Coop accept" }.Start();
        }

        private void AcceptLoop()
        {
            while (Running)
            {
                try
                {
                    var socket = Listener.AcceptTcpClient();
                    var conn = new CoopConnection(socket, Incoming); //says Hello next, which Update handles
                    Connections[conn] = true;
                    if (!Running) conn.Close(); //Shutdown may have gone through the list already
                }
                catch (Exception)
                {
                    if (!Running) return;
                }
            }
        }

        public void Shutdown()
        {
            Running = false;
            try { Listener?.Stop(); } catch { }
            Attach(null);
            foreach (var conn in Connections.Keys) Reject(conn, "The host ended the co-op session.");
            Connections.Clear();
            WaitingHellos.Clear();
            Guests.Clear();
        }

        /// <summary>
        /// Makes this the driver guests play on, or null while the host is not on a lot.
        /// </summary>
        public void Attach(CoopServerDriver driver)
        {
            if (Driver != null)
            {
                Driver.OnTickBroadcast -= BroadcastTicks;
                Driver.OnDirectMessage -= SendDirect;
                Driver.OnDropClient -= DropClient;
            }
            Driver = driver;
            if (driver == null) return;

            driver.OnTickBroadcast += BroadcastTicks;
            driver.OnDirectMessage += SendDirect;
            driver.OnDropClient += DropClient;
            foreach (var guest in Guests) AddToDriver(guest);
        }

        private void AddToDriver(VMNetClient guest)
        {
            guest.HadAvatar = false;
            guest.InactivityTicks = 0;
            Driver.GuestIDs.Add(guest.PersistID);
            Driver.ConnectClient(guest); //queues the lot state for them
            Driver.GuestJoined();
        }

        public void Update()
        {
            if (WaitingHellos.Count > 0 && Content.IsCompleted)
            {
                var waiting = WaitingHellos.ToArray();
                WaitingHellos.Clear();
                foreach (var hello in waiting)
                {
                    if (!hello.Key.Closed) HandleHello(hello.Key, hello.Value);
                }
            }

            while (Incoming.TryDequeue(out var frame))
            {
                var conn = frame.Connection;
                var state = conn.Tag as GuestState;
                var guest = (state != null && state.Ready) ? state.Client : null;
                switch (frame.Kind)
                {
                    case CoopFrameKind.Hello:
                        if (conn.Tag == null) HandleHello(conn, frame.Data);
                        break;
                    case CoopFrameKind.Hold:
                        if (guest != null && frame.Data.Length == 2) OnHold?.Invoke(guest.PersistID, BitConverter.ToInt16(frame.Data, 0));
                        break;
                    case CoopFrameKind.Password:
                        if (conn.Tag is Stranger stranger) HandlePassword(conn, stranger, frame.Data);
                        break;
                    case CoopFrameKind.ContentRequest:
                        if (state != null && !state.Ready && !state.AskedForContent && !state.Undecided && !state.TurnedAway)
                        {
                            state.AskedForContent = true;
                            HandleContentRequest(conn, state, frame.Data);
                        }
                        break;
                    case CoopFrameKind.ModReport:
                        if (state != null && !state.Ready && state.Report == null && !state.AskedForContent) HandleModReport(conn, state, frame.Data);
                        break;
                    case CoopFrameKind.ModAnswer:
                        if (state == null || !state.Undecided || state.TurnedAway || frame.Data.Length != 1) break;
                        if (frame.Data[0] == 1)
                        {
                            state.GuestAgreed = true;
                            if (!state.Undecided) ModsAgreed(conn, state);
                        }
                        else
                        {
                            TurnAway(conn, state, "The connection was cancelled, because your mods and the host's are not the same.");
                            OnModsDropped?.Invoke(state.Client.PersistID, state.Client.AvatarState.Name, state.Report, true);
                        }
                        break;
                    case CoopFrameKind.Ready:
                        if (state != null && !state.Ready && !state.Undecided && !state.TurnedAway)
                        {
                            state.Ready = true;
                            Guests.Add(state.Client);
                            SendPlayers();
                            var greeting = Greeting?.Invoke();
                            if (greeting != null)
                            {
                                foreach (var item in greeting) conn.Send(item.Key, item.Value);
                            }
                            if (Driver != null) AddToDriver(state.Client);
                            var change = state.Ticket.Played ? CoopGuestChange.Returned : CoopGuestChange.Joined;
                            state.Ticket.Played = true;
                            OnGuestChange?.Invoke(state.Client.PersistID, state.Client.AvatarState.Name, change);
                        }
                        break;
                    case CoopFrameKind.HouseRequest:
                        if (guest != null) HandleHouseRequest(conn, frame.Data);
                        break;
                    case CoopFrameKind.CasEdit:
                        if (guest != null) OnCasEdit?.Invoke(guest.PersistID, frame.Data);
                        break;
                    case CoopFrameKind.CasRelease:
                        if (guest != null) OnCasRelease?.Invoke(guest.PersistID);
                        break;
                    case CoopFrameKind.TripAnswer:
                        if (guest != null && frame.Data.Length == 1) OnTripAnswer?.Invoke(guest.PersistID, frame.Data[0] == 1);
                        break;
                    case CoopFrameKind.Pointer:
                        if (guest != null && frame.Data.Length == 9)
                            OnPointer?.Invoke(guest.PersistID, BitConverter.ToSingle(frame.Data, 0), BitConverter.ToSingle(frame.Data, 4), frame.Data[8] != 0);
                        break;
                    case CoopFrameKind.Command:
                        if (guest != null && Driver != null)
                            Driver.HandleMessage(guest, new VMNetMessage(VMNetMessageType.Command, frame.Data));
                        break;
                    case CoopFrameKind.SpeedRequest:
                        if (guest != null && frame.Data.Length == 1 && frame.Data[0] <= 3)
                            OnSpeedRequest?.Invoke(guest.PersistID, frame.Data[0]);
                        break;
                    case CoopFrameKind.Say:
                        if (guest == null) break;
                        string said;
                        try
                        {
                            using (var reader = new BinaryReader(new MemoryStream(frame.Data))) said = reader.ReadString();
                        }
                        catch (Exception) { break; }
                        OnSay?.Invoke(guest.PersistID, said);
                        break;
                    case CoopFrameKind.Leave:
                        if (state != null) Remove(conn, state, CoopGuestChange.Left);
                        break;
                    case CoopFrameKind.Closed:
                        if (state != null) Remove(conn, state, CoopGuestChange.Lost);
                        else Connections.TryRemove(conn, out _);
                        break;
                }
            }
        }

        /// <summary>
        /// A guest is gone, whether or not it had begun to play. Anything else its connection still brings is ignored.
        /// </summary>
        private void Remove(CoopConnection conn, GuestState state, CoopGuestChange how)
        {
            Connections.TryRemove(conn, out _);
            conn.Close();
            var guest = state.Client;
            var undecided = state.Undecided && !state.TurnedAway;
            state.TurnedAway = true;
            state.Ready = false;
            if (undecided) OnModsDropped?.Invoke(guest.PersistID, guest.AvatarState.Name, state.Report, false);
            if (!Guests.Remove(guest)) return;
            if (Driver != null)
            {
                Driver.GuestIDs.Remove(guest.PersistID);
                Driver.DisconnectClient(guest);
            }
            SendPlayers();
            OnGuestChange?.Invoke(guest.PersistID, guest.AvatarState.Name, how);
        }

        /// <summary>
        /// The ticket for a guest that says hello: theirs from before if they have been here, else a new one.
        /// </summary>
        private Ticket TicketFor(ref string code, string name)
        {
            if (code != "" && Tickets.TryGetValue(code, out var ticket))
            {
                //their old connection can seem alive to us for a while after it is not. They cannot be here twice
                foreach (var conn in Connections.Keys)
                {
                    if (conn.Tag is GuestState old && old.Ticket == ticket) Remove(conn, old, CoopGuestChange.Lost);
                }
                ticket.Name = name;
                return ticket;
            }

            //without a ticket (their game was closed since) a name is enough to get their Sim back, if they are not here
            var id = 0u;
            foreach (var pair in Tickets)
            {
                if (name == "" || pair.Value.Name != name || !pair.Value.Played || IsConnected(pair.Value)) continue;
                id = pair.Value.PlayerID;
                Tickets.Remove(pair.Key);
                break;
            }
            ticket = new Ticket { PlayerID = (id == 0) ? NextGuestID++ : id, Name = name, Played = id != 0 };
            code = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
            Tickets[code] = ticket;
            return ticket;
        }

        /// <summary>The name to show for a guest: what they chose, with a number if someone here already goes by it.</summary>
        private string UniqueName(string name, uint id)
        {
            if (name == "") return name;
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { HostName ?? "" };
            foreach (var conn in Connections.Keys)
            {
                if (conn.Tag is GuestState other && other.Client.PersistID != id) taken.Add(other.Client.AvatarState.Name);
            }
            var result = name;
            for (int i = 2; taken.Contains(result); i++) result = name + " " + i;
            return result;
        }

        private bool IsConnected(Ticket ticket)
        {
            foreach (var conn in Connections.Keys)
            {
                if ((conn.Tag as GuestState)?.Ticket == ticket) return true;
            }
            return false;
        }

        private void AskPassword(CoopConnection conn, Stranger stranger)
        {
            stranger.Salt = CoopPassword.NewSalt(); //a new one each time, so that an answer is good only once
            conn.Send(CoopFrameKind.PasswordWanted, new byte[] { (byte)((stranger.Wrong > 0) ? 1 : 0) }, stranger.Salt);
        }

        private void HandlePassword(CoopConnection conn, Stranger stranger, byte[] proof)
        {
            if (stranger.Salt == null) return; //turned away already
            var salt = stranger.Salt;
            stranger.Salt = null;
            if (Guard.IsBlocked(conn.RemoteAddress))
            {
                Reject(conn, TooManyWrong);
                return;
            }
            if (Password == "" || (proof.Length == CoopPassword.ProofSize && CoopPassword.Check(Password, salt, proof)))
            {
                Guard.NoteRight(conn.RemoteAddress);
                HandleHello(conn, stranger.Hello, true);
                return;
            }
            stranger.Wrong++;
            Guard.NoteWrong(conn.RemoteAddress);
            Console.WriteLine("COOP wrong password from " + conn.RemoteAddress);
            if (stranger.Wrong >= MaxPasswordTries || Guard.IsBlocked(conn.RemoteAddress)) Reject(conn, TooManyWrong);
            else AskPassword(conn, stranger);
        }

        private const string TooManyWrong = "That was the wrong password too many times. Ask the host for it, and try again in a while.";

        private void HandleHello(CoopConnection conn, byte[] data, bool allowed = false)
        {
            int version;
            string name;
            var code = "";
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(data)))
                {
                    version = reader.ReadInt32();
                    name = reader.ReadString();
                    if (version == CoopProtocol.Version) code = reader.ReadString();
                }
            }
            catch (Exception)
            {
                conn.Close();
                return;
            }

            if (version != CoopProtocol.Version)
            {
                Reject(conn, "This game's co-op version (" + version + ") does not match the host's (" + CoopProtocol.Version + ").");
                return;
            }
            if (!Content.IsCompleted)
            {
                //still fingerprinting our objects. Update comes back to this guest when that is done
                WaitingHellos.Add(new KeyValuePair<CoopConnection, byte[]>(conn, data));
                return;
            }
            if (Content.IsFaulted || Content.IsCanceled)
            {
                Reject(conn, "The host could not read its own game's objects, so nobody can join it.");
                return;
            }
            if (Password != "" && !allowed)
            {
                //before anything else is said or done: a stranger learns nothing, and cannot take a friend's place
                if (Guard.IsBlocked(conn.RemoteAddress))
                {
                    Reject(conn, TooManyWrong);
                    return;
                }
                var stranger = new Stranger { Hello = data };
                conn.Tag = stranger;
                AskPassword(conn, stranger);
                return;
            }
            if (PackedContent == null) PackedContent = Content.Result.Pack();
            name = CoopManager.CleanName(name);

            var ticket = TicketFor(ref code, name);
            var id = ticket.PlayerID;
            var guest = new VMNetClient
            {
                PersistID = id,
                RemoteIP = conn.RemoteAddress,
                NetHandle = conn,
                AvatarState = new VMNetAvatarPersistState { Name = UniqueName(name, id), PersistID = id }
            };
            conn.Tag = new GuestState { Client = guest, Ticket = ticket };
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream)) writer.Write(code);
                conn.Send(CoopFrameKind.Ticket, stream.ToArray());
            }

            //the guest answers with ContentRequest and then Ready, or leaves if it cannot play here
            conn.Send(CoopFrameKind.Welcome, CoopCompat.PackWelcome(id, GameVersion, PackedContent));
        }

        private void HandleModReport(CoopConnection conn, GuestState state, byte[] data)
        {
            try
            {
                state.Report = CoopModReport.Unpack(data);
            }
            catch (Exception)
            {
                conn.Close();
                return;
            }
            if (!state.Report.CanSync) TurnAway(conn, state, "You cannot join, because your game lacks something the host's has and it cannot be sent. Both players need to have it installed.");
            else if (state.Ticket.AgreedMods == state.Report.Fingerprint)
            {
                state.HostAgreed = true; //the same as before the connection was lost
                return;
            }
            OnModsDiffer?.Invoke(state.Client.PersistID, state.Client.AvatarState.Name, state.Report);
        }

        private static void ModsAgreed(CoopConnection conn, GuestState state)
        {
            state.Ticket.AgreedMods = state.Report.Fingerprint;
            conn.Send(CoopFrameKind.ModAnswer, new byte[] { 1 });
        }

        /// <summary>
        /// Whether this game's player agrees to play with a guest that has different mods. If not, the guest is turned away.
        /// </summary>
        public void AnswerMods(uint guestID, bool agree)
        {
            foreach (var conn in Connections.Keys)
            {
                var state = conn.Tag as GuestState;
                if (state == null || state.Client.PersistID != guestID || !state.Undecided || state.TurnedAway) continue;
                if (!agree)
                {
                    TurnAway(conn, state, "The host cancelled the connection, because your mods and theirs are not the same.");
                    return;
                }
                state.HostAgreed = true;
                if (!state.Undecided) ModsAgreed(conn, state);
                return;
            }
        }

        private void TurnAway(CoopConnection conn, GuestState state, string why)
        {
            state.TurnedAway = true;
            Reject(conn, why + "\n\n" + state.Report.Describe(false, null));
        }

        private void HandleContentRequest(CoopConnection conn, GuestState state, byte[] data)
        {
            var files = Content.Result.Files;
            var wanted = new List<CoopContentFile>();
            var indices = new List<int>();
            long total = 0;
            try
            {
                if (data.Length < 4) throw new InvalidDataException();
                var count = BitConverter.ToInt32(data, 0);
                if (count < 0 || count > files.Count || data.Length != 4 + count * 4) throw new InvalidDataException();
                var seen = new HashSet<int>();
                for (int i = 0; i < count; i++)
                {
                    var index = BitConverter.ToInt32(data, 4 + i * 4);
                    if (index < 0 || index >= files.Count || !seen.Add(index)) throw new InvalidDataException();
                    indices.Add(index);
                    wanted.Add(files[index]);
                    total += files[index].Size;
                }
            }
            catch (Exception)
            {
                conn.Close();
                return;
            }
            OnContentRequest?.Invoke(state.Client.AvatarState.Name, wanted.Count, total);

            //files are read and queued on their own thread, no faster than the guest's connection takes them
            new Thread(() =>
            {
                try
                {
                    for (int i = 0; i < wanted.Count; i++)
                    {
                        while (conn.QueuedBytes > MaxQueuedContent && !conn.Closed) Thread.Sleep(5);
                        if (conn.Closed || !Running) return;
                        conn.Send(CoopFrameKind.ContentFile, BitConverter.GetBytes(indices[i]), wanted[i].ReadBytes());
                        Interlocked.Increment(ref SentCount);
                    }
                }
                catch (Exception e)
                {
                    Reject(conn, "The host could not send one of its objects.\n\n" + e.Message);
                }
            })
            { IsBackground = true, Name = "Coop content" }.Start();
        }

        private void HandleHouseRequest(CoopConnection conn, byte[] data)
        {
            var names = new List<string>();
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(data)))
                {
                    var count = reader.ReadInt32();
                    if (count < 0 || count > 512) throw new InvalidDataException();
                    for (int i = 0; i < count; i++)
                    {
                        var name = reader.ReadString();
                        if (!CoopWorld.IsHouseName(name)) throw new InvalidDataException();
                        names.Add(name);
                    }
                }
            }
            catch (Exception)
            {
                conn.Close();
                return;
            }
            var read = ReadHouse;
            if (read == null || names.Count == 0) return;

            new Thread(() =>
            {
                foreach (var name in names)
                {
                    while (conn.QueuedBytes > MaxQueuedContent && !conn.Closed) Thread.Sleep(5);
                    if (conn.Closed || !Running) return;
                    byte[] header;
                    byte[] bytes;
                    try
                    {
                        bytes = read(name);
                        using (var stream = new MemoryStream())
                        {
                            using (var writer = new BinaryWriter(stream)) writer.Write(name);
                            header = stream.ToArray();
                        }
                    }
                    catch (Exception)
                    {
                        //gone or being saved. An empty file tells the guest to keep what it has
                        using (var stream = new MemoryStream())
                        {
                            using (var writer = new BinaryWriter(stream)) writer.Write(name);
                            header = stream.ToArray();
                        }
                        bytes = null;
                    }
                    conn.Send(CoopFrameKind.HouseFile, header, bytes);
                }
            })
            { IsBackground = true, Name = "Coop houses" }.Start();
        }

        /// <summary>
        /// Sends a frame to every guest that is playing, or to all but one of them (by player ID).
        /// </summary>
        public void SendToGuests(CoopFrameKind kind, byte[] data, uint except = 0)
        {
            foreach (var guest in Guests)
            {
                if (guest.PersistID != except) ((CoopConnection)guest.NetHandle).Send(kind, data);
            }
        }

        /// <summary>
        /// Sends a frame to one guest that is playing, by player ID.
        /// </summary>
        public void SendTo(uint guestID, CoopFrameKind kind, byte[] data)
        {
            foreach (var guest in Guests)
            {
                if (guest.PersistID == guestID) ((CoopConnection)guest.NetHandle).Send(kind, data);
            }
        }

        /// <summary>The player IDs of the guests that are playing, in the order they joined.</summary>
        public List<uint> GuestIDs()
        {
            var ids = new List<uint>();
            foreach (var guest in Guests) ids.Add(guest.PersistID);
            return ids;
        }

        /// <summary>The name a guest that is playing gave, or null if there is no such guest.</summary>
        /// <summary>How long this guest's game takes to answer, in ms, or null if that is not known yet.</summary>
        public int? GuestPing(uint guestID)
        {
            foreach (var conn in Connections.Keys)
            {
                if (conn.Tag is GuestState state && state.Client.PersistID == guestID && !conn.Closed) return conn.Ping;
            }
            return null;
        }

        public string GuestName(uint guestID)
        {
            foreach (var guest in Guests)
            {
                if (guest.PersistID == guestID) return guest.AvatarState.Name;
            }
            return null;
        }

        /// <summary>
        /// Tells every guest who is in the session, so each knows which Sims are spoken for.
        /// </summary>
        private void SendPlayers()
        {
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(Guests.Count + 1);
                    writer.Write(CoopProtocol.HostPlayerID);
                    writer.Write(HostName ?? "");
                    foreach (var guest in Guests)
                    {
                        writer.Write(guest.PersistID);
                        writer.Write(guest.AvatarState.Name);
                    }
                }
                var data = stream.ToArray();
                foreach (var guest in Guests) ((CoopConnection)guest.NetHandle).Send(CoopFrameKind.Players, data);
            }
        }

        private void Reject(CoopConnection conn, string reason)
        {
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream)) writer.Write(reason);
                conn.Send(CoopFrameKind.Reject, stream.ToArray());
            }
            //give the writer thread a moment to send the reason before the socket closes
            new Thread(() => { Thread.Sleep(1000); conn.Close(); }) { IsBackground = true }.Start();
        }

        private void SendTicks(VMNetClient guest, byte[] packet)
        {
            var conn = guest.NetHandle as CoopConnection;
            if (conn == null) return; //the host's own local client

            var speeds = Driver?.GetSpeeds(packet);
            var budgets = Driver?.GetBudgets(packet);
            var freeWill = Driver?.GetFreeWill(packet);
            if (speeds == null && Driver?.SyncWorld != null)
            {
                //not a packet of ticks, so it is a lot state. The neighbourhood it belongs to goes first.
                conn.Send(CoopFrameKind.World, Driver.SyncWorld);
            }
            var count = (speeds == null || speeds.Length > 255) ? 0 : speeds.Length;
            var header = new byte[1 + count * 7];
            header[0] = (byte)count;
            for (int i = 0; i < count; i++)
            {
                BitConverter.TryWriteBytes(new Span<byte>(header, 1 + i * 2, 2), speeds[i]);
                BitConverter.TryWriteBytes(new Span<byte>(header, 1 + count * 2 + i * 4, 4), budgets[i]);
                header[1 + count * 6 + i] = (byte)(freeWill[i] ? 1 : 0);
            }
            conn.Send(CoopFrameKind.Tick, header, packet);
        }

        private void BroadcastTicks(VMNetMessage msg, HashSet<VMNetClient> ignore)
        {
            foreach (var guest in Guests)
            {
                if (ignore != null && ignore.Contains(guest)) continue; //still waiting for the lot state
                SendTicks(guest, msg.Data);
            }
        }

        private void SendDirect(VMNetClient target, VMNetMessage msg)
        {
            if (msg.Type == VMNetMessageType.BroadcastTick) SendTicks(target, msg.Data);
            else (target.NetHandle as CoopConnection)?.Send(CoopFrameKind.Direct, msg.Data);
        }

        private void DropClient(VMNetClient client)
        {
            var conn = client.NetHandle as CoopConnection;
            if (conn == null) return; //the host's own local client

            if (client.FatalDCMessage != null)
            {
                conn.Close(); //sent something unreadable
                return;
            }
            //FreeSO drops players whose Sim left the lot and players that idle. In co-op a Sim leaving
            //(for work, say) is normal play and friends are welcome to idle, so keep them.
            client.HadAvatar = false;
            client.InactivityTicks = 0;
        }
    }
}
