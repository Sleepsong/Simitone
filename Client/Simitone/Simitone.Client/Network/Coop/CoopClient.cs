using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Simitone.Client.Network.Coop
{
    /// <summary>How a guest's session ended, when it was not its own player who left.</summary>
    public enum CoopEnding
    {
        Final,        //the host ended it or turned us away, or we cannot play there
        Trouble,      //something went wrong in this game. Joining again may well put it right
        NoConnection, //the host could not be reached, or did not answer
        Lost          //the connection dropped while playing
    }

    /// <summary>
    /// A guest's side of a co-op session. Connects to a host, then feeds the host's ticks to the
    /// guest's driver and the guest's commands to the host. Polled on the game thread via <see cref="Update"/>.
    ///
    /// Before it is given the lot, the guest compares the host's files with its own (see <see cref="CoopContent"/>).
    /// If they differ, both players are told how and have to agree to go on; the guest then fetches the ones it
    /// lacks or has a different copy of. Fetched files are kept in <see cref="CacheDir"/>, so each is only ever sent once.
    /// </summary>
    public class CoopClient
    {
        /// <summary>The driver for the lot being played. A new one is made for each lot visit (<see cref="ResetDriver"/>).</summary>
        public CoopClientDriver Driver { get; private set; }

        /// <summary>This guest's player ID in the VM. 0 until the host has welcomed us.</summary>
        public uint PlayerID { get; private set; }

        /// <summary>The player IDs of everyone in the session (the host and all guests, including us).</summary>
        public HashSet<uint> Players { get; private set; } = new HashSet<uint>();

        /// <summary>The names (possibly empty) of everyone in the session, by player ID.</summary>
        public Dictionary<uint, string> PlayerNames { get; private set; } = new Dictionary<uint, string>();

        /// <summary>The host accepted us and we have its objects; PlayerID is set and the lot state will follow.</summary>
        public event Action OnWelcome;
        /// <summary>
        /// Object files are being fetched from the host: bytes received so far, bytes in all, files still to come.
        /// Fired once with (0, total, n) before the first file, then after each one.
        /// </summary>
        public event Action<long, long, int> OnContentProgress;
        /// <summary>
        /// This game's mods differ from the host's, in the way given. The session waits for <see cref="AnswerMods"/>,
        /// and for the host's player to agree too. Not fired if the two cannot play together at all.
        /// </summary>
        public event Action<CoopModReport> OnModsDiffer;
        /// <summary>The host has a password. The session waits for <see cref="AnswerPassword"/>. True if the last answer was wrong.</summary>
        public event Action<bool> OnPasswordWanted;
        /// <summary>The session ended. The string says why, and is empty if we left ourselves.</summary>
        public event Action<string, CoopEnding> OnClosed;
        /// <summary>A command the host sent to this guest alone (a serialized VMNetCommand).</summary>
        public event Action<byte[]> OnDirect;
        /// <summary>The host's neighbourhood as it is now (a packed CoopWorld), for the neighbourhood screen.</summary>
        public event Action<byte[]> OnLobby;
        /// <summary>Where the host is: the scene, the area shown, the house being viewed (0 none), the family being moved in (-1 none).</summary>
        public event Action<CoopScene, ushort, int, int> OnScene;
        /// <summary>Create-a-Family: the player who holds control, and the family as it stands (a packed CoopCasState).</summary>
        public event Action<uint, byte[]> OnCas;
        /// <summary>A question about going along on a trip (see CoopFrameKind.TripQuestion).</summary>
        public event Action<byte[]> OnTripQuestion;
        /// <summary>Something the host wants this player told.</summary>
        public event Action<string> OnNotice;
        /// <summary>Another player (by ID) moved its mouse over the neighbourhood: where to, and whether it is on it at all.</summary>
        public event Action<uint, float, float, bool> OnPointer;
        /// <summary>A house file we asked for: its name, and the frame data with where in it the file starts and how long it is (0: keep ours).</summary>
        public event Action<string, byte[], int, int> OnHouseFile;

        private readonly ConcurrentQueue<CoopFrame> Incoming = new ConcurrentQueue<CoopFrame>();
        private volatile CoopConnection Connection;
        private bool Ended;

        /// <summary>This game's version, compared with the host's on joining.</summary>
        public string GameVersion = SimitoneVersion.Current;

        /// <summary>This game's object files, compared with the host's on joining. The welcome waits for it.</summary>
        public Task<CoopManifest> LocalContent = Task.FromResult(new CoopManifest());

        /// <summary>The folder to keep files fetched from hosts in. Without one, a guest that needs any cannot join.</summary>
        public string CacheDir;

        /// <summary>
        /// Called once all the host's files this game needs are on disk, with the
        /// host's manifest and, for each file, its entry there and where it is on disk, to make the game use them. Throwing ends the session.
        /// </summary>
        public Action<CoopManifest, List<KeyValuePair<CoopContentFile, string>>> ApplyContent;

        /// <summary>How many object files had to be fetched from the host (the rest were already in the cache).</summary>
        public int ContentFilesFetched { get; private set; }

        /// <summary>
        /// Tells the host who we are if we have been in its session before. The host sets it. See CoopHost.Ticket.
        /// </summary>
        public string Ticket = "";

        private byte[] PasswordSalt; //of the question the host is waiting to have answered

        private byte[] PendingWelcome;   //held until LocalContent is ready
        private uint WelcomeID;          //our player ID once content is in place
        private CoopManifest HostContent;
        private readonly List<KeyValuePair<CoopContentFile, string>> ContentInPlace = new List<KeyValuePair<CoopContentFile, string>>();
        private readonly HashSet<int> ContentAwaited = new HashSet<int>();
        private long ContentBytesTotal, ContentBytesDone;
        private bool ModsAsked; //told the host how our mods differ, and not yet told that both players agree
        private byte[] PendingWorld; //the neighbourhood for the lot state in the next Tick frame
        private string PendingEnd; //set by the driver mid-tick; the session ends on the next Update

        public CoopClient()
        {
            ResetDriver();
        }

        /// <summary>
        /// Starts a fresh driver, for the next lot the host takes us to. The session carries on.
        /// </summary>
        public void ResetDriver()
        {
            var driver = new CoopClientDriver();
            driver.OnClientCommand += (data) => Connection?.Send(CoopFrameKind.Command, data);
            driver.OnShutdown += (reason) =>
            {
                //closing a lot shuts its driver down too. That is not the end of the session: the host may
                //just be back at the neighbourhood. Only trouble reading the host's data is.
                if (driver != Driver || reason == FSO.SimAntics.NetPlay.VMCloseNetReason.LeaveLot) return;
                PendingEnd = driver.CloseString ?? "The game lost sync with the host.";
            };
            Driver = driver;
        }

        public void AnswerPassword(string password)
        {
            if (PasswordSalt == null) return;
            Connection?.Send(CoopFrameKind.Password, CoopPassword.Prove(password, PasswordSalt));
            PasswordSalt = null;
        }

        /// <summary>Tells the host whether this player agrees to play although the mods differ. If not, the host ends the session.</summary>
        public void AnswerMods(bool agree)
        {
            if (ModsAsked) Connection?.Send(CoopFrameKind.ModAnswer, new byte[] { (byte)(agree ? 1 : 0) });
        }

        /// <summary>Tells the host whether this player's Sim comes along on the trip it was asked about.</summary>
        public void AnswerTrip(bool comes)
        {
            Connection?.Send(CoopFrameKind.TripAnswer, new byte[] { (byte)(comes ? 1 : 0) });
        }

        /// <summary>Create-a-Family: sends the family as we, holding control, have changed it.</summary>
        public void SendCasEdit(byte[] family)
        {
            Connection?.Send(CoopFrameKind.CasEdit, family);
        }

        /// <summary>Says something in the chat. It is shown once the host has passed it back.</summary>
        public void Say(byte[] text)
        {
            Connection?.Send(CoopFrameKind.Say, text);
        }

        /// <summary>Tells the others where this player's mouse is on the neighbourhood picture, or that it is not on it.</summary>
        public void SendPointer(float x, float y, bool shown)
        {
            var data = new byte[9];
            BitConverter.TryWriteBytes(new Span<byte>(data, 0, 4), x);
            BitConverter.TryWriteBytes(new Span<byte>(data, 4, 4), y);
            data[8] = (byte)(shown ? 1 : 0);
            Connection?.Send(CoopFrameKind.Pointer, data);
        }

        /// <summary>Create-a-Family: gives control back to the host.</summary>
        public void SendCasRelease()
        {
            Connection?.Send(CoopFrameKind.CasRelease, null);
        }

        /// <summary>
        /// Asks the host for house files by name. They arrive one by one through <see cref="OnHouseFile"/>.
        /// </summary>
        public void RequestHouses(ICollection<string> names)
        {
            if (names.Count == 0) return;
            using (var stream = new MemoryStream())
            {
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(names.Count);
                    foreach (var name in names) writer.Write(name);
                }
                Connection?.Send(CoopFrameKind.HouseRequest, stream.ToArray());
            }
        }

        /// <summary>
        /// Parses "host" or "host:port" (or "[v6]:port").
        /// </summary>
        public static void ParseAddress(string address, out string host, out int port)
        {
            host = address.Trim();
            port = CoopProtocol.DefaultPort;
            var colon = host.LastIndexOf(':');
            var isBareV6 = host.IndexOf(':') != colon && !host.StartsWith("[");
            if (colon > 0 && !isBareV6 && int.TryParse(host.Substring(colon + 1), out var parsed))
            {
                port = parsed;
                host = host.Substring(0, colon);
            }
            host = host.Trim('[', ']');
        }

        /// <summary>Whether anything answers at an address. Says nothing to it.</summary>
        public static async Task<bool> CanReach(string address)
        {
            ParseAddress(address, out var host, out var port);
            try
            {
                using (var socket = new TcpClient())
                using (var timeout = new CancellationTokenSource(5000))
                {
                    await socket.ConnectAsync(host, port, timeout.Token).ConfigureAwait(false);
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        public void Connect(string address, string playerName)
        {
            ParseAddress(address, out var host, out var port);
            new Thread(() =>
            {
                try
                {
                    var socket = new TcpClient();
                    socket.Connect(host, port);
                    var conn = new CoopConnection(socket, Incoming);
                    Connection = conn; //before Hello, so the reply always finds it
                    if (Ended)
                    {
                        conn.Close(); //we left while the connection was being made
                        return;
                    }
                    using (var stream = new MemoryStream())
                    {
                        using (var writer = new BinaryWriter(stream))
                        {
                            writer.Write(CoopProtocol.Version);
                            writer.Write(playerName ?? "");
                            writer.Write(Ticket ?? "");
                        }
                        conn.Send(CoopFrameKind.Hello, stream.ToArray());
                    }
                }
                catch (Exception e)
                {
                    Incoming.Enqueue(new CoopFrame
                    {
                        Kind = CoopFrameKind.Closed,
                        Data = Encoding.UTF8.GetBytes("Could not connect to " + host + ":" + port + ".\n\n" + e.Message)
                    });
                }
            })
            { IsBackground = true, Name = "Coop connect" }.Start();
        }

        public void RequestSpeed(int speed)
        {
            Connection?.Send(CoopFrameKind.SpeedRequest, new byte[] { (byte)speed });
        }

        /// <summary>How long the host's game takes to answer, in ms, or null if that is not known yet.</summary>
        public int? Ping { get { return Connection?.Ping; } }

        /// <summary>Tells the host this player has picked up an object to move, or let go of it (0).</summary>
        public void SendHold(short objectID)
        {
            Connection?.Send(CoopFrameKind.Hold, BitConverter.GetBytes(objectID));
        }

        /// <summary>Leaves the session. OnClosed is not fired for this.</summary>
        public void Disconnect()
        {
            Ended = true;
            var conn = Connection;
            if (conn == null) return;
            conn.Send(CoopFrameKind.Leave, null);
            //give the writer thread a moment to send that. The host closes the connection when it gets it
            new Thread(() => { Thread.Sleep(1000); conn.Close(); }) { IsBackground = true }.Start();
        }

        /// <summary>Ends the session over something that went wrong on this side. OnClosed is fired with the reason.</summary>
        public void Fail(string reason)
        {
            End(reason, CoopEnding.Trouble);
        }

        public void Update()
        {
            if (PendingEnd != null)
            {
                var reason = PendingEnd;
                PendingEnd = null;
                End(reason, CoopEnding.Trouble);
            }
            if (PendingWelcome != null && LocalContent.IsCompleted) HandleWelcome();

            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!Ended && Incoming.TryDequeue(out var frame))
            {
                switch (frame.Kind)
                {
                    case CoopFrameKind.Welcome:
                        if (PlayerID != 0 || PendingWelcome != null || HostContent != null) break;
                        PendingWelcome = frame.Data;
                        if (LocalContent.IsCompleted) HandleWelcome();
                        break;
                    case CoopFrameKind.ModAnswer:
                        if (!ModsAsked) break;
                        ModsAsked = false;
                        FetchContent();
                        break;
                    case CoopFrameKind.ContentFile:
                        if (PlayerID == 0 && HostContent != null) HandleContentFile(frame.Data);
                        break;
                    case CoopFrameKind.PasswordWanted:
                        if (PlayerID != 0 || frame.Data.Length != 1 + CoopPassword.SaltSize) break;
                        PasswordSalt = frame.Data.AsSpan(1).ToArray();
                        OnPasswordWanted?.Invoke(frame.Data[0] != 0);
                        break;
                    case CoopFrameKind.Ticket:
                        try
                        {
                            using (var reader = new BinaryReader(new MemoryStream(frame.Data))) Ticket = reader.ReadString();
                        }
                        catch (Exception) { }
                        break;
                    case CoopFrameKind.Reject:
                        string reason;
                        try
                        {
                            using (var reader = new BinaryReader(new MemoryStream(frame.Data))) reason = reader.ReadString();
                        }
                        catch (Exception) { reason = "The host refused the connection."; }
                        End(reason);
                        break;
                    case CoopFrameKind.Tick:
                        if (PlayerID == 0 || frame.Data.Length < 1) break;
                        var count = frame.Data[0];
                        var headerSize = 1 + count * 7;
                        if (frame.Data.Length < headerSize) break;
                        var speeds = new short[count];
                        var budgets = new int[count];
                        var rules = new CoopRules[count];
                        for (int i = 0; i < count; i++)
                        {
                            speeds[i] = BitConverter.ToInt16(frame.Data, 1 + i * 2);
                            budgets[i] = BitConverter.ToInt32(frame.Data, 1 + count * 2 + i * 4);
                            rules[i] = (CoopRules)frame.Data[1 + count * 6 + i];
                        }
                        var ticks = new byte[frame.Data.Length - headerSize];
                        Buffer.BlockCopy(frame.Data, headerSize, ticks, 0, ticks.Length);
                        Driver.EnqueueTicks(ticks, speeds, budgets, rules, PendingWorld);
                        PendingWorld = null;
                        break;
                    case CoopFrameKind.Players:
                        var players = new Dictionary<uint, string>();
                        try
                        {
                            using (var reader = new BinaryReader(new MemoryStream(frame.Data)))
                            {
                                var playerCount = reader.ReadInt32();
                                for (int i = 0; i < playerCount; i++) players[reader.ReadUInt32()] = CoopManager.CleanName(reader.ReadString());
                            }
                        }
                        catch (Exception) { break; }
                        Players = new HashSet<uint>(players.Keys);
                        PlayerNames = players;
                        break;
                    case CoopFrameKind.World:
                        if (PlayerID != 0) PendingWorld = frame.Data;
                        break;
                    case CoopFrameKind.Lobby:
                        if (PlayerID != 0) OnLobby?.Invoke(frame.Data);
                        break;
                    case CoopFrameKind.Scene:
                        if (PlayerID != 0 && frame.Data.Length == 11)
                        {
                            OnScene?.Invoke((CoopScene)frame.Data[0], BitConverter.ToUInt16(frame.Data, 1),
                                BitConverter.ToInt32(frame.Data, 3), BitConverter.ToInt32(frame.Data, 7));
                        }
                        break;
                    case CoopFrameKind.Holds:
                        if (PlayerID != 0) CoopManager.GuestHolds(frame.Data);
                        break;
                    case CoopFrameKind.Weather:
                        if (PlayerID != 0) CoopManager.GuestWeather(frame.Data);
                        break;
                    case CoopFrameKind.SpeedLock:
                        if (PlayerID != 0) CoopManager.GuestSpeedLock(frame.Data);
                        break;
                    case CoopFrameKind.Cas:
                        if (PlayerID != 0 && frame.Data.Length >= 4)
                        {
                            var family = new byte[frame.Data.Length - 4];
                            Buffer.BlockCopy(frame.Data, 4, family, 0, family.Length);
                            OnCas?.Invoke(BitConverter.ToUInt32(frame.Data, 0), family);
                        }
                        break;
                    case CoopFrameKind.Pointers:
                        if (PlayerID != 0 && frame.Data.Length == 13)
                        {
                            OnPointer?.Invoke(BitConverter.ToUInt32(frame.Data, 0), BitConverter.ToSingle(frame.Data, 4),
                                BitConverter.ToSingle(frame.Data, 8), frame.Data[12] != 0);
                        }
                        break;
                    case CoopFrameKind.TripQuestion:
                        if (PlayerID == 0) break;
                        try { OnTripQuestion?.Invoke(frame.Data); }
                        catch (Exception) { }
                        break;
                    case CoopFrameKind.Notice:
                        if (PlayerID == 0) break;
                        try
                        {
                            using (var reader = new BinaryReader(new MemoryStream(frame.Data))) OnNotice?.Invoke(reader.ReadString());
                        }
                        catch (Exception) { }
                        break;
                    case CoopFrameKind.News:
                        if (PlayerID == 0) break;
                        try
                        {
                            using (var reader = new BinaryReader(new MemoryStream(frame.Data))) CoopManager.Say(reader.ReadString());
                        }
                        catch (Exception) { }
                        break;
                    case CoopFrameKind.Chat:
                        if (PlayerID == 0) break;
                        try
                        {
                            using (var reader = new BinaryReader(new MemoryStream(frame.Data))) CoopManager.ShowChat(reader.ReadUInt32(), reader.ReadString());
                        }
                        catch (Exception) { }
                        break;
                    case CoopFrameKind.HouseFile:
                        if (PlayerID == 0) break;
                        try
                        {
                            string houseName;
                            int start;
                            using (var stream = new MemoryStream(frame.Data))
                            using (var reader = new BinaryReader(stream))
                            {
                                houseName = reader.ReadString();
                                start = (int)stream.Position;
                            }
                            OnHouseFile?.Invoke(houseName, frame.Data, start, frame.Data.Length - start);
                        }
                        catch (Exception) { } //not worth ending the session over a picture
                        break;
                    case CoopFrameKind.Direct:
                        if (PlayerID != 0) OnDirect?.Invoke(frame.Data);
                        break;
                    case CoopFrameKind.Closed:
                        var text = Encoding.UTF8.GetString(frame.Data);
                        End(text == "" ? "Connection lost." : text, (PlayerID != 0) ? CoopEnding.Lost :
                            (HostContent != null) ? CoopEnding.Trouble : CoopEnding.NoConnection); //while fetching mods: those that arrived are kept
                        break;
                }
                //files being fetched are checked and saved here, so leave time to draw the progress
                if ((ContentAwaited.Count > 0 || frame.Kind == CoopFrameKind.HouseFile) && timer.ElapsedMilliseconds > 12) break;
            }
        }

        private void HandleWelcome()
        {
            var data = PendingWelcome;
            PendingWelcome = null;
            if (LocalContent.IsFaulted || LocalContent.IsCanceled)
            {
                End("This game could not read its own files to compare them with the host's.");
                return;
            }

            CoopContentPlan plan;
            try
            {
                CoopCompat.ParseWelcome(data, out WelcomeID, out var hostVersion, out HostContent);
                var problem = CoopCompat.VersionProblem(hostVersion, GameVersion);
                if (problem != null)
                {
                    End(problem);
                    return;
                }
                plan = CoopContent.Compare(HostContent, LocalContent.Result);
            }
            catch (Exception)
            {
                End("The host sent a reply this game could not read.");
                return;
            }
            foreach (var index in plan.Needed)
            {
                var file = HostContent.Files[index];
                var path = (CacheDir == null) ? null : CoopContent.CachePath(CacheDir, file);
                if (path != null && File.Exists(path) && new FileInfo(path).Length == file.Size)
                {
                    ContentInPlace.Add(new KeyValuePair<CoopContentFile, string>(file, path)); //fetched in an earlier session
                }
                else
                {
                    ContentAwaited.Add(index);
                    ContentBytesTotal += file.Size;
                }
            }

            if (plan.Report.Any)
            {
                //nothing is sent, or changed in this game, until both players have agreed to it. If the two
                //cannot play together at all, the host ends the session, so that it can tell its player why too
                ModsAsked = true;
                plan.Report.FetchSize = ContentBytesTotal;
                Connection?.Send(CoopFrameKind.ModReport, plan.Report.Pack());
                if (plan.Report.CanSync) OnModsDiffer?.Invoke(plan.Report);
                return;
            }
            FetchContent();
        }

        private void FetchContent()
        {
            if (ContentAwaited.Count == 0)
            {
                FinishJoin();
                return;
            }
            if (CacheDir == null)
            {
                End("The host has " + ContentAwaited.Count + " files this game lacks, and there is nowhere to keep them.");
                return;
            }

            var request = new byte[4 + ContentAwaited.Count * 4];
            BitConverter.TryWriteBytes(new Span<byte>(request, 0, 4), ContentAwaited.Count);
            var at = 4;
            foreach (var index in ContentAwaited)
            {
                BitConverter.TryWriteBytes(new Span<byte>(request, at, 4), index);
                at += 4;
            }
            Connection?.Send(CoopFrameKind.ContentRequest, request);
            OnContentProgress?.Invoke(0, ContentBytesTotal, ContentAwaited.Count);
        }

        private void HandleContentFile(byte[] data)
        {
            if (data.Length < 4) return;
            var index = BitConverter.ToInt32(data, 0);
            if (!ContentAwaited.Contains(index)) return;
            var file = HostContent.Files[index];
            var length = data.Length - 4;

            //the fingerprint is also the file's place in the cache, so it has to be what the host said
            if (length != file.Size || !CoopContent.HashEquals(CoopContent.HashOf(data, 4, length), file.Hash))
            {
                End("A file from the host (" + file.Name + ") did not arrive as the host described it. " +
                    "It may have changed on the host since the session began.");
                return;
            }

            var path = CoopContent.CachePath(CacheDir, file);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var temp = path + ".part";
                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(data, 4, length);
                }
                File.Move(temp, path, true);
            }
            catch (Exception e)
            {
                End("A file from the host could not be saved to " + path + ".\n\n" + e.Message);
                return;
            }

            ContentAwaited.Remove(index);
            ContentInPlace.Add(new KeyValuePair<CoopContentFile, string>(file, path));
            ContentFilesFetched++;
            ContentBytesDone += length;
            OnContentProgress?.Invoke(ContentBytesDone, ContentBytesTotal, ContentAwaited.Count);
            if (ContentAwaited.Count == 0) FinishJoin();
        }

        /// <summary>
        /// Everything the host has that we needed is on disk: use it, and tell the host we can be given the lot.
        /// </summary>
        private void FinishJoin()
        {
            try
            {
                ApplyContent?.Invoke(HostContent, ContentInPlace); //even without files: ours may be numbered differently
            }
            catch (Exception e)
            {
                End("The host's mods could not be loaded.\n\n" + e.Message);
                return;
            }
            PlayerID = WelcomeID;
            Connection?.Send(CoopFrameKind.Ready, null);
            OnWelcome?.Invoke();
        }

        private void End(string reason, CoopEnding ending = CoopEnding.Final)
        {
            if (Ended) return;
            Ended = true;
            Connection?.Close();
            OnClosed?.Invoke(reason, ending);
        }
    }
}
