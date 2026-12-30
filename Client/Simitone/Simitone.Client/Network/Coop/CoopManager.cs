using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using Simitone.Client.UI.Panels;
using Simitone.Client.UI.Screens;
using System;
using System.Collections.Generic;

namespace Simitone.Client.Network.Coop
{
    public class CoopChatLine
    {
        public string Name;
        public Microsoft.Xna.Framework.Color Colour;
        public string Text;
        public DateTime Time;
    }

    /// <summary>
    /// The co-op session of this game, if it has one. It belongs to no screen: the game swaps whole screens when
    /// moving between the neighbourhood, a lot and Create-a-Family, and the session has to outlive them all.
    ///
    /// A host's screens tell it where the host is (<see cref="CoopScene"/>), and it tells the guests. A guest's
    /// screen is driven from here to follow: it shows the host's neighbourhood while the host is choosing a
    /// house, and the lot while the host is on one.
    /// </summary>
    public static class CoopManager
    {
        /// <summary>The session this game is hosting, or null.</summary>
        public static CoopHost Host { get; private set; }
        /// <summary>The session this game has joined as a guest, or null.</summary>
        public static CoopClient Guest { get; private set; }

        public static bool IsGuest { get { return Guest != null; } }
        /// <summary>True while we host and at least one guest is playing.</summary>
        public static bool HasGuests { get { return Host != null && Host.GuestCount > 0; } }

        /// <summary>A line telling a guest what it is waiting for, or null. The game screen shows it.</summary>
        public static string Status { get; private set; }

        #region Names and news

        private const double NewsTime = 6; //seconds
        private const int MaxNews = 3;

        private struct NewsItem
        {
            public string Text;
            public DateTime Until;
        }

        private static readonly List<NewsItem> News = new List<NewsItem>();

        /// <summary>What happened in the last few seconds, one line each, or null. The game screen shows it.</summary>
        public static string RecentNews
        {
            get { return (News.Count == 0) ? null : string.Join("\n", News.ConvertAll(x => x.Text)); }
        }

        /// <summary>Tells this player, for a few seconds, that something happened.</summary>
        public static void Say(string text)
        {
            text = CleanText(text, 120);
            if (text == "") return;
            Console.WriteLine("COOP news: " + text);
            News.RemoveAll(x => x.Text == text);
            News.Add(new NewsItem { Text = text, Until = DateTime.UtcNow.AddSeconds(NewsTime) });
            if (News.Count > MaxNews) News.RemoveAt(0);
        }

        /// <summary>On the host: tells everyone but the player it is about, who knows.</summary>
        private static void Announce(string text, uint about)
        {
            if (about != CoopProtocol.HostPlayerID) Say(text);
            Host?.SendToGuests(CoopFrameKind.News, PackText(text), about);
        }

        /// <summary>On the host: tells everyone, or everyone but one player.</summary>
        public static void TellAll(string text, uint except = 0)
        {
            Announce(text, except);
        }

        /// <summary>On the host: tells one guest.</summary>
        private static void Tell(uint guestID, string text)
        {
            Host?.SendTo(guestID, CoopFrameKind.News, PackText(text));
        }

        private static byte[] PackText(string text)
        {
            using (var stream = new System.IO.MemoryStream())
            {
                using (var writer = new System.IO.BinaryWriter(stream)) writer.Write(text);
                return stream.ToArray();
            }
        }

        //what other games send ends up on our screen, where brackets would be taken for formatting
        private static string CleanText(string text, int length)
        {
            var clean = new System.Text.StringBuilder();
            foreach (var c in text ?? "")
            {
                if (!char.IsControl(c) && c != '[' && c != ']') clean.Append(c);
            }
            text = clean.ToString().Trim();
            return (text.Length > length) ? text.Substring(0, length) : text;
        }

        public const int MaxNameLength = 20;

        /// <summary>What this player is called in co-op. Empty if they have not said. Remembered in the game's settings.</summary>
        public static string MyName
        {
            get { return CleanName(GlobalSettings.Default.LastUser); }
            set
            {
                GlobalSettings.Default.LastUser = CleanName(value);
                GlobalSettings.Default.Save();
            }
        }

        public static string CleanName(string name)
        {
            return CleanText(name, 32); //longer than can be typed, to leave room for a number
        }

        /// <summary>What to call a player in the session, to start a sentence with.</summary>
        public static string PlayerName(uint player)
        {
            string name = null;
            if (Guest != null) Guest.PlayerNames.TryGetValue(player, out name);
            else if (player == CoopProtocol.HostPlayerID) name = Host?.HostName;
            else name = Host?.GuestName(player);
            if (!string.IsNullOrWhiteSpace(name)) return name;
            return (player == CoopProtocol.HostPlayerID) ? "The host" : (Guest == null && Host?.GuestCount <= 1) ? "Your friend" : "A guest";
        }

        #endregion

        /// <summary>
        /// How long the other games take to answer, to show: on a guest the host's, on the host each guest's.
        /// </summary>
        public static IEnumerable<string> Pings()
        {
            if (Guest != null)
            {
                if (Guest.PlayerID != 0) yield return "Ping " + PingText(Guest.Ping);
                yield break;
            }
            if (Host == null) yield break;
            var guests = Host.GuestIDs();
            foreach (var guest in guests) yield return ((guests.Count == 1) ? "Ping" : PlayerName(guest)) + " " + PingText(Host.GuestPing(guest));
        }

        private static string PingText(int? ping)
        {
            return (ping == null) ? "..." : ping + " ms";
        }

        /// <summary>True while this game is in a session, hosting or as a guest.</summary>
        public static bool InSession { get { return Host != null || Guest != null; } }

        /// <summary>This game's player ID in the session.</summary>
        public static uint MyID { get { return (Guest != null) ? Guest.PlayerID : CoopProtocol.HostPlayerID; } }

        private static TS1GameScreen Game { get { return GameFacade.Screens?.CurrentUIScreen as TS1GameScreen; } }
        private static object ScreenSeen; //the screen the guest's view was last set up on

        /// <summary>
        /// Pumps the session. Called once a frame from the game loop, whichever screen is showing.
        /// </summary>
        public static void Update()
        {
            Host?.Update();
            Guest?.Update(); //can end the session
            News.RemoveAll(x => x.Until < DateTime.UtcNow);
            UpdateAwaited();
            UpdateChat();
            if (AfterSession != null && Game != null)
            {
                //not before: from Create-a-Family the screen is about to change, and would take a dialog with it
                var after = AfterSession;
                AfterSession = null;
                after();
            }
            UpdateRejoin();
            if (Guest != null)
            {
                CheckGuestWorld();
                //the game swaps whole screens between the neighbourhood and Create-a-Family. A new one starts
                //out knowing nothing of the session, so set it up as soon as it appears.
                var screen = GameFacade.Screens?.CurrentUIScreen;
                if (screen != ScreenSeen && (screen is TS1GameScreen || screen is TS1CASScreen))
                {
                    NeighbourhoodStale = true;
                    ApplyGuestScene();
                }
            }
        }

        private static bool StartupDone;

        /// <summary>
        /// Called when the game first reaches the neighbourhood: starts hosting if that was asked for (see CoopOptions).
        /// </summary>
        public static void Startup()
        {
            if (StartupDone) return;
            StartupDone = true;
            if (CoopOptions.HostPort > 0 && !CoopOptions.JoinPending) StartHosting(CoopOptions.HostPort);
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 1024 * 1024) return Math.Max(1, bytes / 1024) + " KB";
            return (bytes / (1024.0 * 1024.0)).ToString("0.0") + " MB";
        }

        #region Password

        private static string PasswordFile { get { return System.IO.Path.Combine(CoopContentScanner.CacheRoot, "hostpassword.txt"); } }
        private static string HostPasswordNow;

        /// <summary>
        /// What guests have to know to join when this game hosts, or empty to let in anyone. Remembered. It is not hidden
        /// in the file: the host has to be able to look it up to pass it on.
        /// </summary>
        public static string HostPassword
        {
            get
            {
                if (HostPasswordNow == null)
                {
                    HostPasswordNow = "";
                    try
                    {
                        if (CoopOptions.Password != null) HostPasswordNow = CleanPassword(CoopOptions.Password);
                        else if (System.IO.File.Exists(PasswordFile)) HostPasswordNow = CleanPassword(System.IO.File.ReadAllText(PasswordFile));
                    }
                    catch (Exception) { }
                }
                return HostPasswordNow;
            }
            set
            {
                HostPasswordNow = CleanPassword(value);
                if (Host != null) Host.Password = HostPasswordNow;
                try
                {
                    System.IO.Directory.CreateDirectory(CoopContentScanner.CacheRoot);
                    if (HostPasswordNow == "") System.IO.File.Delete(PasswordFile);
                    else
                    {
                        System.IO.File.WriteAllText(PasswordFile, HostPasswordNow);
                        if (!OperatingSystem.IsWindows()) System.IO.File.SetUnixFileMode(PasswordFile, System.IO.UnixFileMode.UserRead | System.IO.UnixFileMode.UserWrite);
                    }
                }
                catch (Exception) { } //then it lasts until the game is closed
            }
        }

        /// <summary>The same for the host and the guest, however it was typed: no spaces around it, and accents written one way.</summary>
        public static string CleanPassword(string password)
        {
            return CleanText(password, CoopPassword.MaxLength).Normalize();
        }

        private static string LastPassword; //what this guest gave the host at LastPasswordAddress. Only kept while the game runs
        private static string LastPasswordAddress;
        private static UIMobileAlert PasswordDialog;

        private static void PasswordWanted(CoopClient guest, string address, bool wrong)
        {
            if (LastPasswordAddress != address)
            {
                LastPasswordAddress = address;
                LastPassword = (CoopOptions.Password == null) ? null : CleanPassword(CoopOptions.Password);
            }
            if (!wrong && !string.IsNullOrEmpty(LastPassword))
            {
                guest.AnswerPassword(LastPassword); //it was right before, or was given up front
                return;
            }
            LastPassword = null;
            Status = "The host's game has a password (Esc to leave)";
            PasswordDialog?.Close();
            var dialog = new UIMobileAlert(new UIAlertOptions()
            {
                Title = "Password",
                Message = wrong ? "That is not the password. Capital letters matter." : "The host's game has a password. Type it to join.",
                TextEntry = true,
                MaxChars = CoopPassword.MaxLength,
                Buttons = new UIAlertButton[]
                {
                    new UIAlertButton(UIAlertButtonType.OK, (b) =>
                    {
                        var password = CleanPassword(PasswordDialog?.ResponseText);
                        if (password == "") return;
                        ClosePasswordDialog();
                        if (Guest != guest) return;
                        LastPassword = password;
                        Status = "Joining " + address + "...";
                        guest.AnswerPassword(password);
                    }, "Join"),
                    new UIAlertButton(UIAlertButtonType.Cancel, (b) =>
                    {
                        ClosePasswordDialog();
                        if (Guest == guest) Leave();
                    }, "Cancel")
                }
            });
            PasswordDialog = dialog;
            UIScreen.GlobalShowDialog(dialog, true);
        }

        private static void ClosePasswordDialog()
        {
            PasswordDialog?.Close();
            PasswordDialog = null;
        }

        #endregion

        #region Chat

        public const int MaxChatLength = 160;
        private const int MaxChatLines = 50;
        private const int ChatBurst = 8; //messages a guest can send in ChatBurstTime seconds. The rest are dropped
        private const double ChatBurstTime = 6;

        /// <summary>What was said in this session, the oldest first.</summary>
        public static readonly List<CoopChatLine> Chat = new List<CoopChatLine>();
        /// <summary>How many things were said since the game was started.</summary>
        public static int ChatCount { get; private set; }
        private static readonly Dictionary<uint, Queue<DateTime>> ChatTimes = new Dictionary<uint, Queue<DateTime>>();
        private static bool ChatHintShown;

        /// <summary>Whether there is anyone to talk to.</summary>
        public static bool CanChat { get { return HasGuests || (Guest != null && Guest.PlayerID != 0); } }

        /// <summary>This player says something.</summary>
        public static void SendChat(string text)
        {
            text = CleanText(text, MaxChatLength);
            if (text == "") return;
            if (Guest != null) Guest.Say(PackText(text));
            else if (Host != null) Spread(CoopProtocol.HostPlayerID, text);
        }

        private static void GuestSays(uint guestID, string text)
        {
            text = CleanText(text, MaxChatLength);
            if (text == "") return;
            if (!ChatTimes.TryGetValue(guestID, out var times)) ChatTimes[guestID] = times = new Queue<DateTime>();
            while (times.Count > 0 && times.Peek() < DateTime.UtcNow.AddSeconds(-ChatBurstTime)) times.Dequeue();
            if (times.Count >= ChatBurst)
            {
                Tell(guestID, "Not so fast: that message was not sent");
                return;
            }
            times.Enqueue(DateTime.UtcNow);
            Spread(guestID, text);
        }

        /// <summary>On the host: shows what a player said to everyone.</summary>
        private static void Spread(uint player, string text)
        {
            ShowChat(player, text);
            using (var stream = new System.IO.MemoryStream())
            {
                using (var writer = new System.IO.BinaryWriter(stream))
                {
                    writer.Write(player);
                    writer.Write(text);
                }
                Host?.SendToGuests(CoopFrameKind.Chat, stream.ToArray());
            }
        }

        public static void ShowChat(uint player, string text)
        {
            Chat.Add(new CoopChatLine
            {
                Name = PlayerName(player), //as it is now: they can be gone by the time this is read again
                Colour = UI.Controls.UICoopPointers.ColourFor(player),
                Text = CleanText(text, MaxChatLength),
                Time = DateTime.UtcNow
            });
            if (Chat.Count > MaxChatLines) Chat.RemoveAt(0);
            ChatCount++;
        }

        private static void UpdateChat()
        {
            if (CanChat && !ChatHintShown)
            {
                ChatHintShown = true;
                Say("Press T to chat");
            }
            UI.Controls.UICoopChat.Attend(GameFacade.Screens?.CurrentUIScreen);
        }

        #endregion

        #region Speed

        /// <summary>
        /// The speed button (1-3, or 4 for pause) the host has locked the game to, or 0. Only the host can change the
        /// speed then. The host's own choices of another speed move the lock along.
        /// </summary>
        public static int SpeedLock { get; private set; }

        /// <summary>On the host: locks the game to a speed (as on the buttons: 1-3, or 4 for pause), or unlocks it if it already was.</summary>
        public static void ToggleSpeedLock(int button)
        {
            if (Host == null || Game?.vm == null) return;
            var unlock = SpeedLock == button;
            SetSpeedLock(unlock ? 0 : button);
            if (!unlock) Game.ChangeSpeedTo((button == 4) ? 0 : button);
            Say(unlock ? "The speed is unlocked: anyone can change it" : "The speed is locked: only you can change it");
            Announce("The host " + (unlock ? "unlocked the speed" : (button == 4) ? "locked the game on pause" : "locked the speed to " + SpeedName(button)), CoopProtocol.HostPlayerID);
        }

        private static void SetSpeedLock(int button)
        {
            if (SpeedLock == button) return;
            SpeedLock = button;
            Host?.SendToGuests(CoopFrameKind.SpeedLock, new byte[] { (byte)button });
        }

        /// <summary>On a guest: the host says whether the speed is locked.</summary>
        public static void GuestSpeedLock(byte[] data)
        {
            if (data.Length == 1 && data[0] <= 4) SpeedLock = data[0];
        }

        private static string SpeedName(int speed)
        {
            return (speed == 1) ? "normal" : (speed == 2) ? "fast" : "ultra fast";
        }

        private static int SpeedBeforePause = 1; //as on the clock

        /// <summary>A guest's player chose a speed (0 pause, 1-3 as on the clock). The host decides.</summary>
        public static void RequestSpeed(int speed)
        {
            Guest?.RequestSpeed(speed);
        }

        /// <summary>
        /// The host's player chose a speed, and the game now runs at it. Guests see the clock change, but not who
        /// stopped the game or that it is not meant to be stuck.
        /// </summary>
        public static void HostChoseSpeed(int before, int now)
        {
            if (SpeedLock != 0 && now > 0) SetSpeedLock(TS1GameScreen.ClockSpeed(now));
            if ((before == 0) == (now == 0)) return;
            if (now == 0) NotePause(before);
            if (!HasGuests) return;
            Announce(PlayerName(CoopProtocol.HostPlayerID) + ((now == 0) ? " paused the game" : " resumed the game"), CoopProtocol.HostPlayerID);
        }

        private static void NotePause(int multiplier)
        {
            SpeedBeforePause = TS1GameScreen.ClockSpeed(multiplier);
        }

        private static uint AwaitedGuest; //the guest the game was stopped for when their connection dropped, while it is stopped
        private static string AwaitedName;

        /// <summary>On the host: says that the game stands still until a guest is back, or null if it does not.</summary>
        public static string AwaitedStatus
        {
            get { return (AwaitedGuest == 0) ? null : "Paused until " + AwaitedName + " is back, or you press play"; }
        }

        /// <summary>A guest's connection dropped. Stops the game, so that they miss nothing while they get back in.</summary>
        private static void AwaitGuest(uint guestID, string name)
        {
            var vm = Game?.vm;
            if (vm == null || vm.SpeedMultiplier <= 0 || vm.GlobalBlockingDialog != null) return;
            NotePause(vm.SpeedMultiplier);
            Game.ChangeSpeedTo(0);
            AwaitedGuest = guestID;
            AwaitedName = (name == "") ? "your friend" : name;
        }

        private static void AwaitedGuestBack()
        {
            AwaitedGuest = 0;
            if (Game?.vm?.SpeedMultiplier == 0) Game.ChangeSpeedTo(SpeedBeforePause);
        }

        private static void UpdateAwaited()
        {
            if (AwaitedGuest != 0 && (Host == null || Game?.vm?.SpeedMultiplier != 0)) AwaitedGuest = 0; //the host went on
        }

        private static void GuestSpeedRequest(uint guestID, int speed)
        {
            var game = Game;
            var vm = game?.vm;
            if (vm == null || vm.SpeedMultiplier < 0 || vm.GlobalBlockingDialog != null) return; //stopped for a question, or in a menu
            var before = vm.SpeedMultiplier;
            if (speed < 0 || speed > 3 || TS1GameScreen.ClockSpeed(before) == speed) return;
            if (SpeedLock != 0)
            {
                Tell(guestID, "The host has locked the speed");
                return;
            }
            var name = PlayerName(guestID);
            if (speed == 0)
            {
                NotePause(before);
                game.ChangeSpeedTo(0);
                Announce(name + " paused the game", guestID);
                return;
            }
            if (before == 0)
            {
                game.ChangeSpeedTo(speed);
                Announce(name + " resumed the game", guestID);
                return;
            }
            game.ChangeSpeedTo(speed);
            if (vm.SpeedMultiplier != before) Announce(name + " set the speed to " + SpeedName(speed), guestID);
        }

        #endregion

        #region Hosting

        //where the host is, as last told by its screens. Tracked even when not hosting.
        private static CoopScene Scene = CoopScene.None;
        private static ushort SceneArea = 4;
        private static int SceneHouse;
        private static int SceneMoveIn = -1;

        /// <summary>
        /// Opens this game to guests. They can join wherever the host is, and follow it from then on.
        /// </summary>
        public static bool StartHosting(int port)
        {
            if (Host != null || Guest != null) return false;
            var session = new CoopHost();
            CoopServerDriver.ForgetSims();
            CoopTrip.Reset();
            try
            {
                session.Start(port);
            }
            catch (Exception e)
            {
                Console.WriteLine("COOP could not host on port " + port + ": " + e.Message);
                return false;
            }
            //what guests compare their own objects with, and fetch what they lack from
            session.Content = CoopContentScanner.BuildLocalAsync();
            session.ReadHouse = CoopWorld.ReadHouse;
            session.HostName = MyName;
            session.Password = HostPassword;
            Chat.Clear();
            session.Greeting = Greet;
            session.OnModsDiffer += HostModsDiffer;
            session.OnModsDropped += HostModsDropped;
            session.OnContentRequest += (name, files, bytes) =>
            {
                Console.WriteLine("COOP sending " + files + " files (" + FormatSize(bytes) + ") to " + (name == "" ? "a guest" : name));
            };
            session.OnSpeedRequest += GuestSpeedRequest;
            session.OnGuestChange += (guestID, name, change) =>
            {
                var joined = change == CoopGuestChange.Joined || change == CoopGuestChange.Returned;
                Announce((name == "" ? "Your friend" : name) + ((change == CoopGuestChange.Joined) ? " joined the game" :
                    (change == CoopGuestChange.Returned) ? " is back" : (change == CoopGuestChange.Left) ? " left the game" : " lost the connection"), guestID);
                Console.WriteLine("COOP " + (name == "" ? "a guest" : name) + (joined ? " joined" : " left") + " (" + session.GuestCount + " connected)");
                if (change == CoopGuestChange.Lost) AwaitGuest(guestID, name);
                else if (joined && guestID == AwaitedGuest) AwaitedGuestBack();
                if (!joined && CasHolder != CoopProtocol.HostPlayerID && session.GuestName(CasHolder) == null)
                {
                    SetCasHolder(CoopProtocol.HostPlayerID); //they left holding control of Create-a-Family
                }
                if (!joined) DropPointers(session);
                if (!joined) SetHold(guestID, 0);
            };
            session.OnPointer += HostPointer;
            session.OnTripAnswer += CoopTrip.Answer;
            session.OnSay += GuestSays;
            session.OnHold += SetHold;
            session.OnCasEdit += HostCasEdit;
            session.OnCasRelease += (guestID) =>
            {
                if (guestID == CasHolder) SetCasHolder(CoopProtocol.HostPlayerID);
            };
            Host = session;
            Console.WriteLine("COOP hosting on port " + port);
            return true;
        }

        /// <summary>A line for the host's neighbourhood screen saying it is hosting and who is there, or null if it is not.</summary>
        public static string HostStatus
        {
            get
            {
                if (Host == null) return null;
                var guests = Host.GuestIDs();
                if (guests.Count == 0) return "Hosting co-op: waiting for a friend to join";
                if (guests.Count > 1) return "Hosting co-op: " + guests.Count + " guests are here";
                var name = Host.GuestName(guests[0]);
                return "Hosting co-op: " + (string.IsNullOrEmpty(name) ? "a guest" : name) + " is here";
            }
        }

        public static void StopHosting()
        {
            if (Host == null) return;
            foreach (var dialog in new List<UIMobileAlert>(ModDialogs.Values)) dialog.Close();
            ModDialogs.Clear();
            Host.Shutdown();
            Host = null;
            SpeedLock = 0;
            ClearHolds();
            Pointers.Clear();
            Console.WriteLine("COOP stopped hosting");
        }

        /// <summary>
        /// What a guest is told the moment it is ready: where the host is, and its neighbourhood if it is looking at it.
        /// </summary>
        private static List<KeyValuePair<CoopFrameKind, byte[]>> Greet()
        {
            var frames = new List<KeyValuePair<CoopFrameKind, byte[]>>();
            if (Scene == CoopScene.Neighbourhood || Scene == CoopScene.CreateFamily)
            {
                var lobby = CaptureLobby();
                if (lobby != null) frames.Add(new KeyValuePair<CoopFrameKind, byte[]>(CoopFrameKind.Lobby, lobby));
            }
            frames.Add(new KeyValuePair<CoopFrameKind, byte[]>(CoopFrameKind.Scene, PackScene()));
            frames.Add(new KeyValuePair<CoopFrameKind, byte[]>(CoopFrameKind.Holds, PackHolds()));
            frames.Add(new KeyValuePair<CoopFrameKind, byte[]>(CoopFrameKind.Weather, BitConverter.GetBytes(HostWeather)));
            frames.Add(new KeyValuePair<CoopFrameKind, byte[]>(CoopFrameKind.SpeedLock, new byte[] { (byte)SpeedLock }));
            if (Scene == CoopScene.CreateFamily) frames.Add(new KeyValuePair<CoopFrameKind, byte[]>(CoopFrameKind.Cas, PackCas()));
            return frames;
        }

        #region Objects being moved. The host keeps the list

        private static readonly Dictionary<uint, short> Holds = new Dictionary<uint, short>(); //by player, the object they have picked up in buy mode
        private static short MyHold;

        /// <summary>This player has picked up an object to move, or let go of it (0).</summary>
        public static void ReportHold(short objectID)
        {
            if (objectID == MyHold) return;
            MyHold = objectID;
            if (Guest != null) Guest.SendHold(objectID);
            else if (Host != null) SetHold(CoopProtocol.HostPlayerID, objectID);
        }

        /// <summary>The player other than this one that is moving this object right now, or 0. The ID is of the base object of its group.</summary>
        public static uint HeldByOther(short objectID, uint player)
        {
            foreach (var hold in Holds)
            {
                if (hold.Value == objectID && hold.Key != player) return hold.Key;
            }
            return 0;
        }

        public static bool AnyHolds { get { return Holds.Count > 0; } }

        private static void SetHold(uint player, short objectID)
        {
            //somebody else was first: they find that out from the list, which goes out either way
            if (objectID != 0 && HeldByOther(objectID, player) == 0) Holds[player] = objectID;
            else if (!Holds.Remove(player) && objectID == 0) return;
            Host?.SendToGuests(CoopFrameKind.Holds, PackHolds());
        }

        private static void ClearHolds()
        {
            MyHold = 0;
            if (Holds.Count == 0) return;
            Holds.Clear();
            Host?.SendToGuests(CoopFrameKind.Holds, PackHolds());
        }

        private static byte[] PackHolds()
        {
            var data = new byte[4 + Holds.Count * 6];
            BitConverter.TryWriteBytes(new Span<byte>(data, 0, 4), Holds.Count);
            var at = 4;
            foreach (var hold in Holds)
            {
                BitConverter.TryWriteBytes(new Span<byte>(data, at, 4), hold.Key);
                BitConverter.TryWriteBytes(new Span<byte>(data, at + 4, 2), hold.Value);
                at += 6;
            }
            return data;
        }

        /// <summary>On a guest: the host says who is moving what.</summary>
        public static void GuestHolds(byte[] data)
        {
            if (data.Length < 4 || (data.Length - 4) % 6 != 0) return;
            Holds.Clear();
            for (int at = 4; at < data.Length; at += 6) Holds[BitConverter.ToUInt32(data, at)] = BitConverter.ToInt16(data, at + 4);
        }

        #endregion

        /// <summary>The weather on the host's lot, as it is set there (see WeatherController). For guests.</summary>
        public static short HostWeather { get; private set; }

        /// <summary>The host's lot has this weather set, for everyone.</summary>
        public static void SetWeather(short weather)
        {
            if (HostWeather == weather) return;
            HostWeather = weather;
            if (HasGuests) Host.SendToGuests(CoopFrameKind.Weather, BitConverter.GetBytes(weather));
        }

        /// <summary>On a guest: the host says what the weather is.</summary>
        public static void GuestWeather(byte[] data)
        {
            if (data.Length == 2) HostWeather = BitConverter.ToInt16(data, 0);
        }

        private static byte[] CaptureLobby()
        {
            try
            {
                return CoopWorld.Capture().Pack();
            }
            catch (Exception e)
            {
                Console.WriteLine("COOP could not capture the neighbourhood for guests: " + e.Message);
                return null;
            }
        }

        private static byte[] PackScene()
        {
            var data = new byte[11];
            data[0] = (byte)Scene;
            BitConverter.TryWriteBytes(new Span<byte>(data, 1, 2), SceneArea);
            BitConverter.TryWriteBytes(new Span<byte>(data, 3, 4), SceneHouse);
            BitConverter.TryWriteBytes(new Span<byte>(data, 7, 4), SceneMoveIn);
            return data;
        }

        private static void SendScene()
        {
            if (HasGuests) Host.SendToGuests(CoopFrameKind.Scene, PackScene());
        }

        private static void SendLobby()
        {
            if (!HasGuests) return;
            var lobby = CaptureLobby();
            if (lobby != null) Host.SendToGuests(CoopFrameKind.Lobby, lobby);
        }

        /// <summary>
        /// The host's screen now shows the neighbourhood, as it is in memory right now.
        /// </summary>
        public static void ShowNeighbourhood(ushort area, int? moveInFamily)
        {
            Scene = CoopScene.Neighbourhood;
            SceneArea = area;
            SceneHouse = 0;
            SceneMoveIn = moveInFamily ?? -1;
            SendLobby();
            SendScene();
        }

        /// <summary>The host switched between the neighbourhood, downtown, vacation island and so on.</summary>
        public static void ShowArea(ushort area)
        {
            if (Scene != CoopScene.Neighbourhood) return;
            SceneArea = area;
            SceneHouse = 0;
            SendScene();
        }

        /// <summary>The host opened a house's details (its number), or closed them (0).</summary>
        public static void ViewHouse(int house)
        {
            if (Scene != CoopScene.Neighbourhood || SceneHouse == house) return;
            SceneHouse = house;
            SendScene();
        }

        /// <summary>The host is choosing a house for this family (null: just browsing).</summary>
        public static void SetMoveIn(int? family)
        {
            SceneMoveIn = family ?? -1;
            if (Scene == CoopScene.Neighbourhood) SendScene();
        }

        /// <summary>The host changed the neighbourhood while looking at it (evicted a family, say).</summary>
        public static void NeighbourhoodChanged()
        {
            if (Scene != CoopScene.Neighbourhood) return;
            SendLobby();
            SendScene();
        }

        /// <summary>
        /// The host is loading a lot, which this driver will run. Guests are told, then given the lot.
        /// </summary>
        public static void EnterLot(CoopServerDriver driver)
        {
            Scene = CoopScene.Lot;
            SceneHouse = 0;
            ClearHolds();
            SetSpeedLock(0);
            ReportPointer(0, 0, false);
            if (Host == null) return;
            SendScene();
            Host.Attach(driver);
        }

        /// <summary>This player's answer to whether their Sim comes along on a trip.</summary>
        public static void AnswerTrip(bool comes)
        {
            if (Guest != null) Guest.AnswerTrip(comes);
            else CoopTrip.Answer(CoopProtocol.HostPlayerID, comes);
        }

        /// <summary>The host's lot is closing. Where it goes next is told when it gets there.</summary>
        public static void LeaveLot()
        {
            Host?.Attach(null);
        }

        public static void EnterCreateFamily()
        {
            if (Guest != null) return; //a guest's own Create-a-Family screen, following the host's
            Scene = CoopScene.CreateFamily;
            SceneHouse = 0;
            ReportPointer(0, 0, false);
            //a new family is started, with the host in control
            CasHolder = CoopProtocol.HostPlayerID;
            CasFamily = new CoopCasState().Pack();
            CasVersion++;
            SendScene();
            if (HasGuests) Host.SendToGuests(CoopFrameKind.Cas, PackCas());
        }

        #endregion

        #region Pointers on the neighbourhood

        /// <summary>
        /// Another player's mouse pointer on the neighbourhood screen. Its position is in the coordinates of the
        /// neighbourhood picture itself, so it is over the same house on every screen whatever its size or zoom.
        /// </summary>
        public class Pointer
        {
            public uint Player;
            public string Name;
            public float X;
            public float Y;
        }

        /// <summary>The other players' pointers that are on the neighbourhood right now, by player ID.</summary>
        public static readonly Dictionary<uint, Pointer> Pointers = new Dictionary<uint, Pointer>();

        private static float PointerX, PointerY;
        private static bool PointerShown;
        private static int PointerWait;

        /// <summary>
        /// Called every frame by the neighbourhood screen with where this player's mouse is on the picture, or
        /// that it is not on it (another screen is showing). The others are told when it moves, about thirty
        /// times a second at most.
        /// </summary>
        public static void ReportPointer(float x, float y, bool shown)
        {
            if (!InSession || (Guest != null && Guest.PlayerID == 0))
            {
                PointerShown = false;
                return;
            }
            if (shown == PointerShown && (!shown || (Math.Abs(x - PointerX) < 0.5f && Math.Abs(y - PointerY) < 0.5f))) return;
            if (shown && PointerShown && ++PointerWait < 2) return;
            PointerWait = 0;
            PointerX = x;
            PointerY = y;
            PointerShown = shown;
            if (Host != null)
            {
                if (HasGuests) Host.SendToGuests(CoopFrameKind.Pointers, PackPointer(CoopProtocol.HostPlayerID, x, y, shown));
            }
            else Guest.SendPointer(x, y, shown);
        }

        private static byte[] PackPointer(uint player, float x, float y, bool shown)
        {
            var data = new byte[13];
            BitConverter.TryWriteBytes(new Span<byte>(data, 0, 4), player);
            BitConverter.TryWriteBytes(new Span<byte>(data, 4, 4), x);
            BitConverter.TryWriteBytes(new Span<byte>(data, 8, 4), y);
            data[12] = (byte)(shown ? 1 : 0);
            return data;
        }

        private static void SetPointer(uint player, string name, float x, float y, bool shown)
        {
            //the picture is 800 by 600; anything far outside it is not a place on it
            if (!shown || !float.IsFinite(x) || !float.IsFinite(y) || Math.Abs(x) > 8000 || Math.Abs(y) > 8000)
            {
                Pointers.Remove(player);
                return;
            }
            if (!Pointers.TryGetValue(player, out var pointer))
            {
                pointer = new Pointer() { Player = player };
                Pointers[player] = pointer;
            }
            pointer.Name = name;
            pointer.X = x;
            pointer.Y = y;
        }

        /// <summary>A guest's pointer moved: show it here, and pass it on to the other guests.</summary>
        private static void HostPointer(uint guestID, float x, float y, bool shown)
        {
            var name = Host?.GuestName(guestID);
            SetPointer(guestID, string.IsNullOrEmpty(name) ? "Guest" : name, x, y, shown);
            Host?.SendToGuests(CoopFrameKind.Pointers, PackPointer(guestID, x, y, shown && Pointers.ContainsKey(guestID)), guestID);
        }

        /// <summary>Forgets the pointers of guests that have left, here and on the other guests' screens.</summary>
        private static void DropPointers(CoopHost session)
        {
            foreach (var player in new List<uint>(Pointers.Keys))
            {
                if (session.GuestName(player) != null) continue;
                Pointers.Remove(player);
                session.SendToGuests(CoopFrameKind.Pointers, PackPointer(player, 0, 0, false));
            }
        }

        #endregion

        #region Create-a-Family, shared

        /// <summary>The player who may edit the family being created. Everyone else watches.</summary>
        public static uint CasHolder { get; private set; } = CoopProtocol.HostPlayerID;

        /// <summary>The family as it stands (a packed CoopCasState).</summary>
        public static byte[] CasFamily { get; private set; } = new CoopCasState().Pack();

        /// <summary>Goes up whenever the family or its holder was changed by someone other than this game's own screen.</summary>
        public static int CasVersion { get; private set; }

        /// <summary>True if this player is the one who may edit the family. Always true outside a session.</summary>
        public static bool CasMine { get { return !InSession || CasHolder == MyID; } }

        /// <summary>What to call the player holding control, for the status line.</summary>
        public static string CasHolderName
        {
            get
            {
                if (CasHolder == CoopProtocol.HostPlayerID) return "The host";
                var name = Host?.GuestName(CasHolder);
                return string.IsNullOrEmpty(name) ? "Another player" : name;
            }
        }

        private static byte[] PackCas()
        {
            var data = new byte[4 + CasFamily.Length];
            BitConverter.TryWriteBytes(new Span<byte>(data, 0, 4), CasHolder);
            Buffer.BlockCopy(CasFamily, 0, data, 4, CasFamily.Length);
            return data;
        }

        /// <summary>
        /// This player, holding control, changed the family on its Create-a-Family screen.
        /// </summary>
        public static void CasEdited(byte[] family)
        {
            if (!CasMine) return;
            CasFamily = family;
            if (Host != null)
            {
                if (HasGuests) Host.SendToGuests(CoopFrameKind.Cas, PackCas());
            }
            else Guest?.SendCasEdit(family);
        }

        /// <summary>
        /// The host hands control of the family to a guest: the next one after whoever has it now.
        /// With one guest, that is simply the guest.
        /// </summary>
        public static void CasGive()
        {
            if (Host == null) return;
            var guests = Host.GuestIDs();
            if (guests.Count == 0) return;
            var next = guests.IndexOf(CasHolder) + 1;
            if (next >= guests.Count) return;
            SetCasHolder(guests[next]);
        }

        /// <summary>
        /// The host takes control back, or the guest holding it gives it back.
        /// </summary>
        public static void CasTake()
        {
            if (Host != null) SetCasHolder(CoopProtocol.HostPlayerID);
            else if (Guest != null && CasMine) Guest.SendCasRelease(); //the host answers with the new holder
        }

        /// <summary>The name of the guest the host's "give control" would go to, or null if there is nobody to give it to.</summary>
        public static string CasNextName
        {
            get
            {
                if (Host == null) return null;
                var guests = Host.GuestIDs();
                var next = guests.IndexOf(CasHolder) + 1;
                if (next >= guests.Count) return null;
                var name = Host.GuestName(guests[next]);
                return string.IsNullOrEmpty(name) ? "the guest" : name;
            }
        }

        private static void SetCasHolder(uint holder)
        {
            if (Host == null || CasHolder == holder) return;
            CasHolder = holder;
            CasVersion++;
            if (Scene == CoopScene.CreateFamily && HasGuests) Host.SendToGuests(CoopFrameKind.Cas, PackCas());
        }

        /// <summary>
        /// A guest sent its version of the family. It counts only from the guest that holds control, and only
        /// if every Sim in it is one this game can build: the family is created in the host's game.
        /// </summary>
        private static void HostCasEdit(uint guestID, byte[] data)
        {
            if (guestID != CasHolder || Scene != CoopScene.CreateFamily) return;
            string problem = null;
            try
            {
                var family = CoopCasState.Unpack(data);
                if (family.Mode == CoopCasState.ModeFamilies)
                {
                    //the list of families is the host's alone
                    family.Mode = CoopCasState.ModeFamily;
                    data = family.Pack();
                }
                //only the Sims in the family are checked. One still being made is just shown, and its maker may
                //yet be flicking past heads this game lacks.
                foreach (var member in family.Members)
                {
                    if (!TS1CASScreen.LookAvailable(member))
                    {
                        problem = "The host's game does not have the head or body chosen for " +
                            (string.IsNullOrEmpty(member.Name) ? "that Sim" : member.Name) + ", so it was not added. Please pick another.";
                        break;
                    }
                }
            }
            catch (Exception)
            {
                problem = "The host could not read the family that was sent, so it was not changed.";
            }

            if (problem != null)
            {
                //put the guest's screen back to the family as the host has it, and say why
                Host.SendTo(guestID, CoopFrameKind.Cas, PackCas());
                using (var stream = new System.IO.MemoryStream())
                {
                    using (var writer = new System.IO.BinaryWriter(stream)) writer.Write(problem);
                    Host.SendTo(guestID, CoopFrameKind.Notice, stream.ToArray());
                }
                return;
            }
            CasFamily = data;
            CasVersion++;
            Host.SendToGuests(CoopFrameKind.Cas, PackCas(), guestID);
        }

        private static void ShowNotice(string text)
        {
            UIMobileAlert alert = null;
            alert = new UIMobileAlert(new UIAlertOptions()
            {
                Title = "Co-op",
                Message = text,
                Buttons = UIAlertButton.Ok((b) => alert.Close())
            });
            UIScreen.GlobalShowDialog(alert, true);
        }

        #endregion

        #region Guest

        private static CoopScene HostScene;
        private static ushort HostArea = 4;
        private static int HostHouse;
        private static int HostMoveIn = -1;
        private static CoopWorld WorldSeen;       //the host's neighbourhood we last asked for houses for
        private static bool NeighbourhoodStale;   //the neighbourhood view has to be rebuilt from new data
        private static HashSet<string> HousesAwaited = new HashSet<string>();

        /// <summary>
        /// Joins another player's game as a guest, from the neighbourhood screen. From here on that screen
        /// shows whatever the host is doing.
        /// </summary>
        public static void Join(string address, TS1GameScreen screen)
        {
            Join(address, screen, false);
        }

        private static void Join(string address, TS1GameScreen screen, bool again)
        {
            if (Guest != null || Host != null) return;
            StopRejoining();
            var guest = new CoopClient();
            if (LastAddress == address) guest.Ticket = LastTicket;
            else LastMods = null;
            if (!again) Chat.Clear();
            //the host's files are compared with ours, and the ones we lack are fetched into the cache if both players agree
            guest.LocalContent = CoopContentScanner.BuildLocalAsync();
            guest.CacheDir = CoopContentScanner.ObjectCacheDir;
            guest.ApplyContent = CoopContentScanner.Apply;
            guest.OnPasswordWanted += (wrong) => PasswordWanted(guest, address, wrong);
            guest.OnModsDiffer += (report) => GuestModsDiffer(guest, report);
            var lastPercent = -1;
            guest.OnContentProgress += (done, total, filesLeft) =>
            {
                var percent = (total == 0) ? 100 : (int)(done * 100 / total);
                if (done == 0) Console.WriteLine("COOP fetching " + filesLeft + " files from the host (" + FormatSize(total) + ")");
                else if (percent / 10 != lastPercent / 10) Console.WriteLine("COOP fetched " + percent + "%");
                lastPercent = percent;
                Status = "Fetching the host's mods: " + FormatSize(done) + " of " + FormatSize(total) + " (" + filesLeft + " files to go)";
            };
            guest.OnWelcome += () =>
            {
                Console.WriteLine("COOP joined as player " + guest.PlayerID +
                    ((guest.ContentFilesFetched > 0) ? " after fetching " + guest.ContentFilesFetched + " files" : ""));
                Status = "Waiting for the host...";
                LastAddress = address;
                LastTicket = guest.Ticket;
                JoinedAt = DateTime.UtcNow;
            };
            guest.OnDirect += (data) =>
            {
                var game = Game;
                if (game?.vm != null) guest.Driver.HandleDirect(game.vm, data);
            };
            guest.OnLobby += GuestLobby;
            guest.OnScene += (scene, area, house, moveIn) =>
            {
                if (scene != HostScene) Console.WriteLine("COOP the host is at: " + scene);
                //the host went straight from one lot to another (downtown, or back home). Nothing of the old one fits
                //the new: it can be another size, for one. So close it, and start on the new one from scratch.
                if (scene == CoopScene.Lot && HostScene == CoopScene.Lot && Game?.InLot == true) Game.GuestLeaveLot();
                HostScene = scene;
                HostArea = area;
                HostHouse = house;
                HostMoveIn = moveIn;
                ApplyGuestScene();
            };
            guest.OnHouseFile += GuestHouseFile;
            guest.OnCas += (holder, family) =>
            {
                CasHolder = holder;
                CasFamily = family;
                CasVersion++;
            };
            guest.OnNotice += ShowNotice;
            guest.OnTripQuestion += CoopTrip.GuestQuestion;
            guest.OnPointer += (player, x, y, shown) =>
            {
                if (player != MyID) SetPointer(player, PlayerName(player), x, y, shown);
            };
            guest.OnClosed += (reason, ending) =>
            {
                CoopTrip.CloseDialog();
                Console.WriteLine("COOP session ended: " + reason);
                EndGuest();
                AfterSession = () => SessionEnded(address, reason, ending, again);
            };

            HostScene = CoopScene.None;
            HostArea = 4;
            HostHouse = 0;
            HostMoveIn = -1;
            WorldSeen = null;
            NeighbourhoodStale = false;
            HousesAwaited.Clear();
            Pointers.Clear();
            PointerShown = false;
            CasHolder = CoopProtocol.HostPlayerID;
            CasFamily = new CoopCasState().Pack();
            CasVersion++;
            Guest = guest;
            Status = (again ? "Rejoining " : "Joining ") + address + "...";
            screen.GuestHideNeighbourhood(); //our own neighbourhood: the host's replaces it
            Console.WriteLine("COOP joining " + address);
            guest.Connect(address, MyName);
        }

        #region Rejoining

        private const double RejoinTime = 60;    //seconds to go on trying by itself
        private const double RejoinInterval = 3; //seconds
        private const double MinPlayTime = 10;   //seconds. If the connection does not even last that long, trying by itself could go on forever

        //the last session this game was let into, to be known there again
        private static string LastAddress, LastTicket, LastMods;
        private static DateTime JoinedAt;

        private static string RejoinAddress; //being tried now, or null
        private static DateTime RejoinUntil, RejoinNext;
        private static System.Threading.Tasks.Task<bool> RejoinProbe;
        private static UIMobileAlert RejoinDialog;

        private static Action AfterSession; //what to tell the player once they are back at their own neighbourhood

        private static void SessionEnded(string address, string reason, CoopEnding ending, bool again)
        {
            if (ending == CoopEnding.Lost && DateTime.UtcNow - JoinedAt > TimeSpan.FromSeconds(MinPlayTime)) StartRejoining(address);
            else if (ending == CoopEnding.NoConnection && again && DateTime.UtcNow < RejoinUntil) KeepRejoining(address);
            else if (ending == CoopEnding.Lost || ending == CoopEnding.Trouble || (ending == CoopEnding.NoConnection && again)) OfferRejoin(address, reason);
            else ShowNotice(reason);
        }

        private static void StartRejoining(string address)
        {
            RejoinUntil = DateTime.UtcNow.AddSeconds(RejoinTime);
            KeepRejoining(address);
        }

        private static void KeepRejoining(string address)
        {
            RejoinAddress = address;
            RejoinNext = DateTime.UtcNow.AddSeconds(1);
            RejoinProbe = null;
            ShowRejoinDialog("The connection to the host was lost. Trying to get back in...\n\n" +
                "If the host's game is still running, you carry on where you were.",
                new UIAlertButton(UIAlertButtonType.Cancel, (b) => StopRejoining(), "Stop Trying"));
        }

        private static void StopRejoining()
        {
            RejoinAddress = null;
            RejoinProbe = null;
            RejoinDialog?.Close();
            RejoinDialog = null;
        }

        private static void OfferRejoin(string address, string reason)
        {
            StopRejoining();
            ShowRejoinDialog(reason,
                new UIAlertButton(UIAlertButtonType.Yes, (b) =>
                {
                    StopRejoining();
                    if (Game != null && !Game.InLot) Join(address, Game, true);
                }, "Rejoin"),
                new UIAlertButton(UIAlertButtonType.Cancel, (b) => StopRejoining(), "Close"));
        }

        private static void ShowRejoinDialog(string message, params UIAlertButton[] buttons)
        {
            RejoinDialog?.Close();
            RejoinDialog = new UIMobileAlert(new UIAlertOptions() { Title = "Co-op", Message = message, Buttons = buttons });
            UIScreen.GlobalShowDialog(RejoinDialog, true);
        }

        /// <summary>
        /// Looks every few seconds whether the host can be reached, and joins again once it can. Our own neighbourhood
        /// stays up until then: a real attempt puts it away.
        /// </summary>
        private static void UpdateRejoin()
        {
            if (RejoinAddress == null) return;
            if (RejoinProbe != null)
            {
                if (!RejoinProbe.IsCompleted) return;
                var found = RejoinProbe.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && RejoinProbe.Result;
                if (found && (Game == null || Game.InLot)) return; //on the way back from another screen
                RejoinProbe = null;
                if (found)
                {
                    Join(RejoinAddress, Game, true);
                    return;
                }
                RejoinNext = DateTime.UtcNow.AddSeconds(RejoinInterval);
            }
            if (DateTime.UtcNow > RejoinUntil)
            {
                OfferRejoin(RejoinAddress, "The connection to the host was lost, and the host cannot be reached.\n\n" +
                    "Their game may have been closed, or one of you may be offline.");
                return;
            }
            if (DateTime.UtcNow >= RejoinNext) RejoinProbe = CoopClient.CanReach(RejoinAddress);
        }

        #endregion

        #region Different mods

        private const string FullListName = "mod-differences.txt";

        private static readonly Dictionary<uint, UIMobileAlert> ModDialogs = new Dictionary<uint, UIMobileAlert>(); //on the host, by guest
        private static UIMobileAlert GuestModDialog;

        /// <summary>The host's part: says how a guest's mods differ, and asks whether to play all the same.</summary>
        private static void HostModsDiffer(uint guestID, string name, CoopModReport report)
        {
            var who = string.IsNullOrWhiteSpace(name) ? "A friend" : name;
            var names = DescribeMods(report, true, name);
            if (!report.CanSync)
            {
                ShowNotice(who + " tried to join, but cannot: their game lacks something yours has, and it cannot be sent. Both players need to have it installed.\n\n" + names);
                return;
            }
            var session = Host;
            ModDialogs[guestID] = AskAboutMods(who + " wants to join, but your mods are not the same.\n\n" + names + "\n\n" +
                "If you both choose Sync, " + who + " plays with your mods until they leave" +
                ((report.FetchSize > 0) ? ". The files they need (" + FormatSize(report.FetchSize) + ") are downloaded once and kept for next time" : ". There is nothing to download") +
                ". Their own mods are not changed. If not, the connection is cancelled.", (agree) =>
            {
                ModDialogs.Remove(guestID);
                Console.WriteLine("COOP the host " + (agree ? "agreed to sync mods" : "declined to sync mods"));
                session?.AnswerMods(guestID, agree);
            });
        }

        private static void HostModsDropped(uint guestID, string name, CoopModReport report, bool declined)
        {
            if (ModDialogs.Remove(guestID, out var dialog)) dialog.Close();
            var who = string.IsNullOrWhiteSpace(name) ? "The friend who was joining" : name;
            ShowNotice(who + (declined ? " chose not to sync mods, so the connection was cancelled." : " left before you both agreed to sync mods.") +
                "\n\n" + DescribeMods(report, true, name));
        }

        private static void GuestModsDiffer(CoopClient guest, CoopModReport report)
        {
            if (LastMods == report.Fingerprint)
            {
                guest.AnswerMods(true); //the same as when we were here before
                return;
            }
            Status = "Your mods and the host's are not the same (Esc to leave)";
            GuestModDialog = AskAboutMods("Your mods and the host's are not the same.\n\n" + DescribeMods(report, false, null) + "\n\n" +
                "If you both choose Sync, you play with the host's mods until you leave" +
                ((report.FetchSize > 0) ? ". The files you need (" + FormatSize(report.FetchSize) + ") are downloaded once and kept for next time" : ". There is nothing to download") +
                ". Your own mods are not changed. If not, the connection is cancelled.", (agree) =>
            {
                GuestModDialog = null;
                Console.WriteLine("COOP this player " + (agree ? "agreed to sync mods" : "declined to sync mods"));
                if (Guest != guest) return;
                Status = agree ? "Waiting for the host to agree to sync mods... (Esc to leave)" : "Leaving...";
                LastMods = agree ? report.Fingerprint : null;
                guest.AnswerMods(agree);
            });
        }

        private static UIMobileAlert AskAboutMods(string message, Action<bool> answer)
        {
            UIMobileAlert alert = null;
            alert = new UIMobileAlert(new UIAlertOptions()
            {
                Title = "Different Mods",
                Message = message,
                Width = Math.Max(500, 325 + (int)(message.Length / 3.5f)),
                Buttons = new UIAlertButton[]
                {
                    new UIAlertButton(UIAlertButtonType.Yes, (btn) => { alert.Close(); answer(true); }, "Sync"),
                    new UIAlertButton(UIAlertButtonType.Cancel, (btn) => { alert.Close(); answer(false); }, "Cancel")
                }
            });
            UIScreen.GlobalShowDialog(alert, true);
            return alert;
        }

        /// <summary>Who is missing what. If that is too much for a dialog, the rest goes in a file it points to.</summary>
        private static string DescribeMods(CoopModReport report, bool toHost, string guestName)
        {
            var text = report.Describe(toHost, guestName);
            Console.WriteLine("COOP mods differ. " + text.Replace("\n", " "));
            if (!report.TooLongToShow) return text;
            try
            {
                var path = System.IO.Path.Combine(CoopContentScanner.CacheRoot, FullListName);
                System.IO.Directory.CreateDirectory(CoopContentScanner.CacheRoot);
                System.IO.File.WriteAllText(path, report.Describe(toHost, guestName, true).Replace(": ", ":\n  ").Replace(", ", "\n  "));
                return text + "\nThe full list is in " + path;
            }
            catch (Exception)
            {
                return text;
            }
        }

        #endregion

        /// <summary>The game is being closed. Says so to the others, who would take it for a lost connection.</summary>
        public static void Quitting()
        {
            if (Host == null && Guest == null) return;
            Guest?.Disconnect();
            Host?.Shutdown();
            System.Threading.Thread.Sleep(200); //for that to go out
        }

        /// <summary>
        /// Leaves the session this game joined, and goes back to its own neighbourhood.
        /// </summary>
        public static void Leave()
        {
            if (Guest == null) return;
            Guest.Disconnect();
            Console.WriteLine("COOP left the session");
            EndGuest();
        }

        private static void EndGuest()
        {
            Guest = null;
            GuestModDialog?.Close();
            GuestModDialog = null;
            ClosePasswordDialog();
            Status = null;
            SpeedLock = 0;
            FSO.SimAntics.VM.FreeWillEnabled = FSO.Client.GlobalSettings.Default.TS1FreeWill; //it was the host's
            CoopReactions.Active = false;
            ClearHolds();
            HousesAwaited.Clear();
            Pointers.Clear();
            PointerShown = false;
            WorldSeen = null;
            ScreenSeen = null;
            CasHolder = CoopProtocol.HostPlayerID;
            CasVersion++;
            var screen = GameFacade.Screens?.CurrentUIScreen;
            if (screen is TS1GameScreen) ((TS1GameScreen)screen).CoopEnded();
            else
            {
                //no game screen to tidy up, but our own neighbourhood and objects still have to come back
                CoopWorld.Restore();
                CoopContentScanner.Restore();
                //from Create-a-Family, go back to the neighbourhood: ours again now
                (screen as TS1CASScreen)?.CoopLeave();
            }
        }

        /// <summary>The lot has appeared on the guest's screen, so there is nothing left to wait for.</summary>
        public static void GuestLotShown()
        {
            if (Guest != null && HostScene == CoopScene.Lot) Status = null;
        }

        private static void GuestLobby(byte[] data)
        {
            try
            {
                CoopWorld.Unpack(data).Apply();
            }
            catch (Exception e)
            {
                Guest?.Fail("The host's neighbourhood could not be loaded.\n\n" + e.Message);
                return;
            }
            CheckGuestWorld();
            ApplyGuestScene();
        }

        /// <summary>
        /// When a new copy of the host's neighbourhood has been loaded (for the neighbourhood screen, or along
        /// with a lot), asks the host for the house files that go with it and that we do not have yet.
        /// </summary>
        private static void CheckGuestWorld()
        {
            var world = CoopWorld.AppliedWorld;
            if (world == null || world == WorldSeen) return;
            WorldSeen = world;
            NeighbourhoodStale = true;
            List<string> missing;
            try
            {
                missing = world.MissingHouses();
            }
            catch (Exception)
            {
                return;
            }
            HousesAwaited = new HashSet<string>(missing);
            if (missing.Count > 0) Guest.RequestHouses(missing);
        }

        private static void GuestHouseFile(string name, byte[] data, int start, int count)
        {
            if (count > 0)
            {
                try
                {
                    CoopWorld.SaveHouse(name, data, start, count);
                }
                catch (Exception e)
                {
                    Console.WriteLine("COOP could not save " + name + ": " + e.Message);
                }
            }
            if (!HousesAwaited.Remove(name)) return;
            if (HousesAwaited.Count == 0)
            {
                NeighbourhoodStale = true;
                ApplyGuestScene();
            }
            else if (HostScene == CoopScene.Neighbourhood)
            {
                Status = "Loading the host's neighbourhood (" + HousesAwaited.Count + " houses to go)...";
            }
        }

        /// <summary>
        /// Makes the guest's screen show what the host's does.
        /// </summary>
        private static void ApplyGuestScene()
        {
            if (Guest == null) return;
            var screen = GameFacade.Screens?.CurrentUIScreen;
            ScreenSeen = screen;
            if (Guest.PlayerID == 0) return; //still joining: nothing to follow yet, and the status line says how far along
            var game = screen as TS1GameScreen;
            var cas = screen as TS1CASScreen;

            if (HostScene == CoopScene.CreateFamily)
            {
                if (cas != null)
                {
                    Status = null; //the Create-a-Family screen says who is in control itself
                    return;
                }
                if (game == null) return;
                if (game.InLot) game.GuestLeaveLot();
                game.GuestHideNeighbourhood();
                if (!CoopWorld.Applied)
                {
                    //the host's neighbourhood comes first: its families and Sims are what the screen lists
                    Status = "The host is creating a family... (Esc to leave)";
                    return;
                }
                Status = null;
                ReportPointer(0, 0, false); //the neighbourhood screen goes away, and its pointer with it
                GameController.EnterCAS(); //our own Create-a-Family screen, which follows the host's family
                return;
            }
            if (cas != null)
            {
                cas.CoopLeave(); //back to the game screen, which is set up when it appears (see Update)
                return;
            }
            if (game == null) return;
            switch (HostScene)
            {
                case CoopScene.Lot:
                    if (!game.InLot)
                    {
                        Status = "Loading the host's lot... (Esc to leave)";
                        game.GuestEnterLot();
                    }
                    break;
                case CoopScene.Neighbourhood:
                    if (game.InLot) game.GuestLeaveLot();
                    if (!CoopWorld.Applied || HousesAwaited.Count > 0)
                    {
                        //the pictures of the houses are still on their way
                        game.GuestHideNeighbourhood();
                        Status = "Loading the host's neighbourhood" + ((HousesAwaited.Count > 0) ? " (" + HousesAwaited.Count + " houses to go)" : "") + "...";
                        break;
                    }
                    Status = "The host is choosing a house (Esc to leave)";
                    game.GuestShowNeighbourhood(HostArea, HostHouse, HostMoveIn, NeighbourhoodStale);
                    NeighbourhoodStale = false;
                    break;
                default:
                    if (game.InLot) game.GuestLeaveLot();
                    game.GuestHideNeighbourhood();
                    Status = "Waiting for the host... (Esc to leave)";
                    break;
            }
        }

        #endregion
    }
}
