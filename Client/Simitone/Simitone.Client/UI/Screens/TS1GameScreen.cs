
using FSO.Client;
using FSO.Client.Debug;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Model;
using FSO.Common;
using FSO.Common.Rendering.Framework;
using FSO.Common.Utils;
using FSO.Content;
using FSO.Files.Formats.IFF;
using FSO.Files.Formats.IFF.Chunks;
using FSO.Files.RC;
using FSO.HIT;
using FSO.LotView;
using FSO.LotView.Model;
using FSO.SimAntics;
using FSO.SimAntics.Engine.TSOTransaction;
using FSO.SimAntics.Marshals;
using FSO.SimAntics.Model;
using FSO.SimAntics.NetPlay;
using FSO.SimAntics.NetPlay.Drivers;
using FSO.SimAntics.NetPlay.Model;
using FSO.SimAntics.NetPlay.Model.Commands;
using FSO.SimAntics.Primitives;
using FSO.SimAntics.Utils;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Simitone.Client.Network.Coop;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Panels;
using Simitone.Client.UI.Panels.WorldUI;
using Simitone.Client.Utils;
using Simitone.Client.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Simitone.Client.UI.Screens
{
    public class TS1GameScreen : FSO.Client.UI.Framework.GameScreen
    {
        public UIContainer WindowContainer;
        public bool Downtown;
        public bool Desktop = !FSOEnvironment.SoftwareKeyboard;

        public UILotControl LotControl { get; set; }
        public UISimitoneFrontend Frontend { get; set; }
        private FSO.LotView.World World;
        public FSO.SimAntics.VM vm { get; set; }
        public VMNetDriver Driver;
        public UISimitoneBg Bg;

        //co-op play (experimental, see CoopOptions). The session itself lives in CoopManager, because it
        //outlasts this screen. At most one of these is set.
        public CoopHost CoopSession { get { return CoopManager.Host; } } //we are hosting
        public CoopClient CoopGuest { get { return CoopManager.Guest; } } //we are following someone else's game
        public bool IsCoopGuest { get { return CoopManager.IsGuest; } }
        private bool GuestLotShown; //the guest's lot UI is added once the first lot state has arrived
        private readonly List<UILabel> CoopStatusLabels = new List<UILabel>(); //what a player is waiting for, and what just happened
        private string CoopStatusShown;
        private UIMobileAlert CoopLeaveAlert;
        private UICoopReaction CoopReaction; //asks how our Sim reacts to another player's
        private UICoopNames CoopNames; //the other players' names over their Sims, on a lot
        private UICoopPointers CoopPointers; //the other players' mouse pointers, while the neighbourhood is showing
        private UIElasticButton GuestCoopButton; //a guest has none of the neighbourhood's buttons, so it gets the co-op one by itself
        private UINeighbourhoodSwitcher TS1NeighSwitcher;
        private ushort GuestNeighArea; //the area the guest's view of the host's neighbourhood shows
        public uint VisualBudget { get; set; }

        //for TS1 hybrid mode
        public UINeighborhoodSelectionPanel TS1NeighPanel;
        public FAMI ActiveFamily;
        private ushort CurrentNeighborhoodMode = 4; // default to Normal/Old Town

        // Weather effects state tracking
        private float LastSoundIntensity = -1;
        private WeatherType LastWeatherType = WeatherType.Rain;
        private bool LastThunder = false;
        private bool TerrainSnowApplied = false;
        private float ThunderTimer = 0f;
        private Random ThunderRandom = new Random();
        private short? PendingWeatherData = null;
        private WeatherController WeatherSeen; //reloading the lot, as co-op does, makes a new one that knows nothing
        private short WeatherNow;

        public bool InLot
        {
            get
            {
                return (vm != null);
            }
        }

        private int m_ZoomLevel;
        public int ZoomLevel
        {
            get
            {
                return m_ZoomLevel;
            }
            set
            {
                value = Math.Max(1, Math.Min(3, value));

                if (value < 4)
                {
                    if (vm == null)
                    {

                    }
                    else
                    {
                        var targ = (WorldZoom)(4 - value); //near is 3 for some reason... will probably revise
                        //HITVM.Get().PlaySoundEvent(UIMusic.None);
                        LotControl.Visible = true;
                        Bg.Visible = false;
                        World.Visible = true;
                        //ucp.SetMode(UIUCP.UCPMode.LotMode);
                        LotControl.SetTargetZoom(targ);
                        if (m_ZoomLevel != value) vm.Context.World.InitiateSmoothZoom(targ);
                        vm.Context.World.State.Zoom = targ;
                        m_ZoomLevel = value;
                    }
                }
                else //cityrenderer! we'll need to recreate this if it doesn't exist...
                {
                    if (m_ZoomLevel < 4)
                    { //coming from lot view... snap zoom % to 0 or 1
                        if (World != null)
                        {
                            LotControl.Visible = false;
                        }
                    }
                    m_ZoomLevel = value;
                }
            }
        }

        private int _Rotation = 0;
        public int Rotation
        {
            get
            {
                return _Rotation;
            }
            set
            {
                _Rotation = value;
                World.State.CenterTile = World.EstTileAtPosWithScroll(new Vector2(ScreenWidth / 2, ScreenHeight / 2));
                if (World != null)
                {
                    switch (_Rotation)
                    {
                        case 0:
                            World.State.Rotation = WorldRotation.TopLeft; break;
                        case 1:
                            World.State.Rotation = WorldRotation.TopRight; break;
                        case 2:
                            World.State.Rotation = WorldRotation.BottomRight; break;
                        case 3:
                            World.State.Rotation = WorldRotation.BottomLeft; break;
                    }
                }
                World.RestoreTerrainToCenterTile();
            }
        }

        public sbyte Level
        {
            get
            {
                if (World == null) return 1;
                else return World.State.Level;
            }
            set
            {
                if (World != null)
                {
                    World.State.Level = value;
                }
            }
        }

        public sbyte Stories
        {
            get
            {
                if (World == null) return 2;
                return World.Stories;
            }
        }

        public VMAvatar SelectedAvatar
        {
            get
            {
                return vm.GetAvatarByPersist(vm.MyUID);
            }
        }

        private ushort GetNeighborhoodModeFromHouse(short house)
        {
            // House number ranges match the lot types
            if (house >= 21 && house <= 31) return 2;  // Downtown
            else if (house >= 40 && house <= 49) return 3;  // Vacation
            else if (house >= 81 && house <= 90) return 5;  // Studiotown
            else if (house >= 90 && house <= 99) return 7;  // Magictown
            else return 4;  // Normal/Old Town (default)
        }

        private string TravelPlace(int house)
        {
            switch (GetNeighborhoodModeFromHouse((short)house))
            {
                case 2: return "Downtown";
                case 3: return "on vacation";
                case 5: return "to Studio Town";
                case 7: return "to Magic Town";
                default: return "to another lot";
            }
        }

        public TS1GameScreen(NeighSelectionMode mode) : base()
        {
            Bg = new UISimitoneBg();
            Bg.Position = (new Vector2(ScreenWidth, ScreenHeight)) / 2;
            Add(Bg);

            WindowContainer = new UIContainer();
            Add(WindowContainer);

            if (Content.Get().TS1)
            {
                CoopManager.Startup(); //hosting, if asked for, starts here: before any lot can load
                //a guest coming back from Create-a-Family is shown the host's neighbourhood by CoopManager,
                //once this screen is up. Everyone else starts at their own.
                if (!CoopManager.IsGuest) NeighSelection(mode);

                // Check for updates from GitHub releases
                UpdateChecker.CheckForUpdatesAsync();
            }
        }
        public int? MoveInFamily;

        public void StartMoveIn(int familyID)
        {
            MoveInFamily = familyID;
            CoopManager.SetMoveIn(familyID);
        }

        public void NeighSelection(NeighSelectionMode mode)
        {
            var nbd = (ushort)((mode == NeighSelectionMode.MoveInMagic) ? 7 : 4);
            NeighSelection(nbd, mode != NeighSelectionMode.Normal);
        }

        public void NeighSelection(ushort neighborhoodMode, bool moveInMode = false)
        {
            Bg.Visible = true; //hidden while on a lot
            Content.Get().Neighborhood.PreparePersonDataFromObject = PersonGeneratorHelper.PreparePersonDataFromObject;
            Content.Get().Neighborhood.AddMissingNeighbors();
            TS1NeighPanel = new UINeighborhoodSelectionPanel(neighborhoodMode);
            var switcher = new UINeighbourhoodSwitcher(TS1NeighPanel, neighborhoodMode, moveInMode);
            TS1NeighSwitcher = switcher;
            switcher.OnCoop += () => UICoopMenu.Show(this);
            //guests are shown the area and the house the host is looking at
            TS1NeighPanel.OnAreaChange += (area) => CoopManager.ShowArea(area);
            TS1NeighPanel.OnHouseView += (house) => CoopManager.ViewHouse(house);
            TS1NeighPanel.OnHouseSelect += (house) =>
            {
                if (IsCoopGuest) return; //joining someone else's game: the lot comes from them
                if (MoveInFamily != null)
                {
                    //move them in first
                    //confirm it
                    UIMobileAlert confirmDialog = null;
                    confirmDialog = new UIMobileAlert(new UIAlertOptions()
                    {
                        Title = GameFacade.Strings.GetString("132", "0"),
                        Message = GameFacade.Strings.GetString("132", "1"),
                        Buttons = UIAlertButton.YesNo((b) =>
                        {
                            confirmDialog.Close();
                            MoveInAndPlay((short)house, MoveInFamily.Value, switcher);
                        },
                        (b) => confirmDialog.Close())
                    });
                    UIScreen.GlobalShowDialog(confirmDialog, true);
                }
                else
                {
                    PlayHouse((short)house, switcher);
                }
            };
            Add(TS1NeighPanel);
            Add(switcher);
            BringCoopStatusToFront();
            CoopManager.ShowNeighbourhood(neighborhoodMode, MoveInFamily);
            if (TestMode.TakeLot(out var testLot)) PlayHouse(testLot, switcher);
            else if (CoopOptions.TakeJoin(out var coopAddress)) CoopManager.Join(coopAddress, this);
        }

        /// <summary>
        /// While the neighbourhood is showing in a co-op session, every player sees the others' mouse pointers on
        /// it. This tells the others where ours is, and keeps theirs drawn on top.
        /// </summary>
        private void UpdateCoopPointers(FSO.Common.Rendering.Framework.Model.UpdateState state)
        {
            if (TS1NeighPanel == null || vm != null || !CoopManager.InSession)
            {
                if (CoopPointers != null)
                {
                    Remove(CoopPointers);
                    CoopPointers = null;
                }
                CoopManager.ReportPointer(0, 0, false);
                return;
            }

            if (CoopPointers == null)
            {
                CoopPointers = new UICoopPointers();
                Add(CoopPointers);
            }
            else
            {
                //a house's details open over the neighbourhood: keep the pointers above them
                var children = GetChildren();
                if (children.Count > 0 && children[children.Count - 1] != CoopPointers)
                {
                    Remove(CoopPointers);
                    Add(CoopPointers);
                }
            }
            CoopPointers.Panel = TS1NeighPanel;

            //our mouse, in the coordinates of the neighbourhood picture
            var place = TS1NeighPanel.GlobalPoint(state.MouseState.Position.ToVector2());
            CoopManager.ReportPointer(place.X, place.Y, true);
        }

        /// <summary>
        /// Takes the neighbourhood view off the screen, if it is on it.
        /// </summary>
        private void RemoveNeighbourhood(bool closeHouse)
        {
            if (TS1NeighPanel != null)
            {
                if (closeHouse && TS1NeighPanel.LastHS != null)
                {
                    TS1NeighPanel.LastHS.Kill();
                    TS1NeighPanel.LastHS = null;
                }
                Remove(TS1NeighPanel);
                TS1NeighPanel = null;
            }
            if (TS1NeighSwitcher != null)
            {
                Remove(TS1NeighSwitcher);
                TS1NeighSwitcher = null;
            }
        }

        #region Following a host (co-op guest). Driven by CoopManager.

        /// <summary>
        /// Nothing of the host's to show right now: just the background, and the status line saying why.
        /// </summary>
        public void GuestHideNeighbourhood()
        {
            RemoveNeighbourhood(true);
            MoveInFamily = null;
            Bg.Visible = true;
        }

        /// <summary>
        /// Shows the host's neighbourhood (which has been loaded in place of ours) as the host sees it: the same
        /// area, with the same house's details open. It cannot be clicked; the host is the one choosing.
        /// </summary>
        public void GuestShowNeighbourhood(ushort area, int house, int moveInFamily, bool rebuild)
        {
            MoveInFamily = (moveInFamily < 0) ? (int?)null : moveInFamily; //the house details read differently when moving in
            if (TS1NeighPanel == null || rebuild)
            {
                RemoveNeighbourhood(true);
                TS1NeighPanel = new UINeighborhoodSelectionPanel(area) { ViewOnly = true };
                GuestNeighArea = area;
                Add(TS1NeighPanel);
                BringCoopStatusToFront();
            }
            else if (GuestNeighArea != area)
            {
                TS1NeighPanel.ShowHouse(0);
                TS1NeighPanel.PopulateScreen(area);
                GuestNeighArea = area;
            }
            TS1NeighPanel.ShowHouse(house);
        }

        /// <summary>
        /// The host is on a lot: get ready to be sent it. It appears once its state arrives (see VMRefreshed).
        /// </summary>
        public void GuestEnterLot()
        {
            RemoveNeighbourhood(true);
            MoveInFamily = null;
            ActiveFamily = null;
            GuestLotShown = false;
            CoopGuest.ResetDriver();
            InitializeLot();
            vm.MyUID = CoopGuest.PlayerID;
        }

        /// <summary>
        /// The host left its lot for the neighbourhood or Create-a-Family. The session carries on.
        /// </summary>
        public void GuestLeaveLot()
        {
            CleanupLastWorld();
            Downtown = false;
            SavedLot = null;
            Bg.Visible = true;
        }

        /// <summary>
        /// The session we had joined is over: back to our own neighbourhood and our own objects.
        /// </summary>
        public void CoopEnded()
        {
            if (vm != null) CleanupLastWorld();
            RemoveNeighbourhood(true);
            MoveInFamily = null;
            Downtown = false;
            SavedLot = null;
            CoopWorld.Restore();
            CoopContentScanner.Restore();
            NeighSelection(4);
        }

        #endregion

        /// <summary>
        /// Shows a line of text at the top of the screen telling a guest what it is waiting for, or removes it (null).
        /// </summary>
        private void SetCoopStatus(string text)
        {
            if (text == CoopStatusShown) return;
            CoopStatusShown = text;
            foreach (var label in CoopStatusLabels) Remove(label);
            CoopStatusLabels.Clear();
            if (text == null) return;
            var lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                AddCoopStatusLabel(lines[i], new Vector2(2, 26 + i * 30), Color.Black * 0.6f);
                AddCoopStatusLabel(lines[i], new Vector2(0, 24 + i * 30), Color.White);
            }
        }

        private void AddCoopStatusLabel(string text, Vector2 position, Color color)
        {
            var label = new UILabel();
            label.Alignment = TextAlignment.Middle | TextAlignment.Center;
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = 19;
            label.CaptionStyle.Color = color;
            label.Size = new Vector2(ScreenWidth, 48);
            label.Position = position;
            label.Caption = text;
            CoopStatusLabels.Add(label);
            Add(label);
        }

        /// <summary>
        /// What co-op has to tell this player right now: what it is waiting for, and what just happened.
        /// </summary>
        private string CoopStatus()
        {
            var status = CoopManager.Status ?? CoopManager.AwaitedStatus ?? ((TS1NeighPanel != null && vm == null) ? CoopManager.HostStatus : null);
            var question = (vm != null && (IsCoopGuest || HasCoopGuests)) ? LotControl?.QuestionForOthers : null;
            if (status == null && question != null)
            {
                var owner = question.PersistID;
                var asked = LotControl.AskedBeforeArrival ? CoopProtocol.HostPlayerID : (IsCoopGuest ? CoopGuest.Players.Contains(owner) : HasCoopGuests && owner != 0) ? owner : CoopProtocol.HostPlayerID;
                status = "Waiting for " + MidSentence(CoopManager.PlayerName(asked)) + " to answer a question" + ((question is VMAvatar) ? " for " + question.Name : "") + "...";
            }
            if (status == null && vm != null && LotControl?.Voted == true)
            {
                var others = (IsCoopGuest ? CoopGuest.Players : new HashSet<uint>(CoopManager.Host?.GuestIDs() ?? new List<uint>())).Where(x => x != vm.MyUID).ToList();
                status = "Waiting for " + ((others.Count == 1) ? MidSentence(CoopManager.PlayerName(others[0])) : "the others") + " to vote...";
            }
            var reaction = (status == null && vm != null) ? CoopReactions.Find(vm, vm.MyUID, false) : null;
            if (reaction != null) status = "Waiting for " + MidSentence(CoopManager.PlayerName(reaction.To.PersistID)) + " to choose how " + reaction.To.Name + " reacts...";
            var news = CoopManager.RecentNews;
            return (status == null) ? news : (news == null) ? status : status + "\n" + news;
        }

        private static string MidSentence(string player)
        {
            return (player == "The host" || player == "Your friend" || player == "A guest") ? char.ToLowerInvariant(player[0]) + player.Substring(1) : player;
        }

        private void BringCoopStatusToFront()
        {
            if (GuestCoopButton != null)
            {
                Remove(GuestCoopButton);
                Add(GuestCoopButton);
            }
            foreach (var label in CoopStatusLabels)
            {
                Remove(label);
                Add(label);
            }
        }

        /// <summary>
        /// Until the host's lot is on screen a guest is shown the co-op button, top left where the host has it,
        /// as its way to leave the session.
        /// </summary>
        private void UpdateGuestCoopButton()
        {
            var wanted = IsCoopGuest && (vm == null || !GuestLotShown);
            if (wanted && GuestCoopButton == null)
            {
                GuestCoopButton = new UIElasticButton(Content.Get().CustomUI.Get("ngbh_coop.png").Get(GameFacade.GraphicsDevice));
                GuestCoopButton.Position = new Vector2(17 + 48, 14 + 48);
                GuestCoopButton.OnButtonClick += (btn) => UICoopMenu.Show(this);
                Add(GuestCoopButton);
            }
            else if (!wanted && GuestCoopButton != null)
            {
                Remove(GuestCoopButton);
                GuestCoopButton = null;
            }
        }

        /// <summary>
        /// Whether the local player may take control of this Sim. In co-op, only a Sim that another player
        /// in the session is controlling right now is off limits. (Sims keep the ID of whoever had them last,
        /// including players that left and the host's own earlier picks, so a non-zero ID alone means nothing.)
        /// </summary>
        public bool CanControl(VMEntity sim)
        {
            if (sim.PersistID == 0 || sim.PersistID == vm.MyUID) return true;
            if (IsCoopGuest) return !CoopGuest.Players.Contains(sim.PersistID);
            return !((Driver as CoopServerDriver)?.IsConnectedPlayer(sim.PersistID) ?? false);
        }

        /// <summary>The co-op player in the session who is controlling this Sim right now, or 0.</summary>
        public uint CoopPlayerOf(VMEntity sim)
        {
            if (sim.PersistID == 0 || (!IsCoopGuest && !HasCoopGuests)) return 0;
            return (sim.PersistID == vm.MyUID || !CanControl(sim)) ? sim.PersistID : 0;
        }

        private UICounters Counters;

        /// <summary>Shows how fast the game and the co-op connection are, in the top right corner, if the player has that on.</summary>
        private void UpdateCounters()
        {
            var wanted = GlobalSettings.Default.ShowFPS || (GlobalSettings.Default.ShowPing && CoopManager.InSession);
            if (wanted && Counters == null) Counters = new UICounters(this);
            if (Counters == null) return;
            var children = GetChildren();
            if (wanted && children.LastOrDefault() == Counters) return;
            if (Counters.Parent == this) Remove(Counters);
            if (wanted) Add(Counters); //over whatever has been added since
            else Counters = null;
        }

        /// <summary>Asks the player how their Sim takes what another player's Sim is about to do, for as long as that Sim waits.</summary>
        private void UpdateCoopReaction()
        {
            var asked = (vm != null && LotControl?.Parent == this) ? CoopReactions.Find(vm, vm.MyUID, true) : null;
            if (CoopReaction != null && !CoopReaction.IsFor(asked))
            {
                if (CoopReaction.Parent == this) Remove(CoopReaction);
                CoopReaction = null;
            }
            if (asked == null) return;
            if (CoopReaction == null)
            {
                CoopReaction = new UICoopReaction(this, asked);
                Add(CoopReaction);
            }
            CoopReaction.SetTimeLeft(asked.TimeLeft);
        }

        /// <summary>Shows the names of the other players over their Sims, just above the lot and under everything else.</summary>
        private void UpdateCoopNames()
        {
            var wanted = GlobalSettings.Default.CoopNamesOverSims && vm != null && LotControl?.Parent == this && (IsCoopGuest || HasCoopGuests);
            if (CoopNames != null && (!wanted || CoopNames.Parent != this))
            {
                if (CoopNames.Parent == this) Remove(CoopNames);
                CoopNames = null;
            }
            if (!wanted || CoopNames != null) return;
            CoopNames = new UICoopNames(this);
            AddAt(GetChildren().IndexOf(LotControl) + 1, CoopNames);
        }

        /// <summary>
        /// Whether this Sim is one the player's household can control on this lot. Normally that is the family's
        /// active members: everyone at home, but only the Sim who made the trip on a community lot. In co-op it is
        /// any member of the family who is on the lot, so a second player has someone to play when a relative
        /// came along.
        /// </summary>
        public bool IsPlayable(VMEntity sim)
        {
            var family = vm?.TS1State?.CurrentFamily;
            if (family == null || !(sim is VMAvatar)) return false;
            var guid = sim.Object.OBJ.GUID;
            var members = (IsCoopGuest || CoopSession != null) ? family.FamilyGUIDs : family.RuntimeSubset;
            return members != null && members.Contains(guid);
        }

        /// <summary>
        /// Whether this player is shown a question or message. The game waits for everyone while a question is open.
        /// </summary>
        public bool AnswersDialog(VMDialogInfo info)
        {
            var player = DialogPlayer(info);
            return player == 0 || player == vm.MyUID;
        }

        /// <summary>
        /// The player a question or message is for, or 0 if it is for everyone. News of a Sim's job is for whoever plays
        /// them. What only one player can answer (something to type, or pick from a list) is for whoever controls the Sim it is
        /// about, or the host if nobody does. A choice that comes up in something a player had their Sim do is for that player.
        /// Everything else is for everyone.
        /// </summary>
        public uint DialogPlayer(VMDialogInfo info)
        {
            if (!IsCoopGuest && !HasCoopGuests) return vm.MyUID;
            if (info.JobSim != null)
            {
                var sim = vm.GetObjectById(info.JobSim.ObjectID); //a new object, if the lot was reloaded since
                return (sim == null) ? 0 : CoopPlayerOf(sim);
            }
            switch (info.Operand?.Type ?? VMDialogType.Message)
            {
                case VMDialogType.YesNo:
                case VMDialogType.YesNoCancel:
                    //a choice in something a player told their Sim to do, such as a phone call, is that player's. What follows
                    //from it can be at a higher priority, such as getting in the cab they called
                    if (info.Caller?.Thread?.ActiveAction?.Priority >= (short)FSO.SimAntics.Engine.VMQueuePriority.UserDriven) return CoopPlayerOf(info.Caller);
                    return 0;
                case VMDialogType.Message:
                case VMDialogType.Sims1Tutorial:
                    return 0;
            }
            var owner = (info.Caller == null) ? 0 : CoopPlayerOf(info.Caller);
            return (owner == 0) ? CoopProtocol.HostPlayerID : owner;
        }

        /// <summary>The driver of the lot being played, if this game hosts a session.</summary>
        public CoopServerDriver HostDriver { get { return Driver as CoopServerDriver; } }

        /// <summary>
        /// True while we host and at least one guest is playing. Build and buy mode then leave the game running.
        /// </summary>
        public bool HasCoopGuests { get { return CoopManager.HasGuests; } }

        public void PlayHouse(short house, UIElement switcher)
        {
            ActiveFamily = Content.Get().Neighborhood.GetFamilyForHouse((short)house);
            CurrentNeighborhoodMode = GetNeighborhoodModeFromHouse(house);
            InitializeLot(Content.Get().Neighborhood.GetHousePath(house), false);// "UserData/Houses/House21.iff"
            Remove(TS1NeighPanel);
            if (switcher != null) Remove(switcher);
            TS1NeighPanel = null;
            TS1NeighSwitcher = null;
        }

        public void MoveInAndPlay(short house, int family, UIElement switcher)
        {
            MoveInFamily = null;
            var neigh = Content.Get().Neighborhood;
            var fami = neigh.GetFamily((ushort)family);
            neigh.SetFamilyForHouse(house, fami, true);
            PlayHouse(house, switcher);
        }

        public void EvictLot(FAMI family, short houseID)
        {
            family.Budget += family.ValueInArch;
            family.ValueInArch = 0;
            Content.Get().Neighborhood.MoveOut(houseID);
            TS1NeighPanel.SelectHouse(houseID);
            CoopManager.NeighbourhoodChanged();
        }

        public override void GameResized()
        {
            base.GameResized();
            Bg.Position = (new Vector2(ScreenWidth, ScreenHeight)) / 2;
            foreach (var label in CoopStatusLabels) label.Size = new Vector2(ScreenWidth, label.Size.Y); //stays centred
            World?.GameResized();
        }

        public void Initialize(string propertyName, bool external)
        {
            GameFacade.CurrentCityName = propertyName;
            ZoomLevel = 1; //screen always starts at near zoom
            InitializeLot(propertyName, external);
        }

        private int SwitchLot = -1;

        // As in TS1: while none of the household's Sims on the lot is awake (all at work or school, or all asleep),
        // run at ultra speed, then go back to the previous speed when one of them returns or wakes up.
        private bool AutoFastForward;
        private int SpeedBeforeAutoFastForward;
        private bool AutoFastForwardDeclined; // the user changed speed while everyone was away or asleep

        /// <summary>How fast ultra speed is. Speed 3 is 10.</summary>
        public const int UltraMultiplier = 25;

        /// <summary>
        /// Running at ultra speed by itself (auto fast-forward): the speed 3 button flashes, as in TS1. Guests get the
        /// speed from the host, so it flashes for them too.
        /// </summary>
        public bool UltraSpeed => vm?.SpeedMultiplier == UltraMultiplier;

        /// <summary>The speed on the clock (0 pause, 1-3) that a speed multiplier belongs to.</summary>
        public static int ClockSpeed(int multiplier)
        {
            return (multiplier <= 0) ? 0 : (multiplier < 3) ? 1 : (multiplier < 10) ? 2 : 3;
        }

        /// <summary>Whether a flashing button is lit now (twice a second, half the time).</summary>
        public static bool FlashOn => (Environment.TickCount / 500) % 2 == 0;

        /// <summary>
        /// Flashes the speed 3 button between its selected and plain look while ultra is on, and puts it back once when
        /// it goes off. It's left alone otherwise, so the pad's highlight (ForceState 2) can use it. Returns whether
        /// it's flashing.
        /// </summary>
        public static bool FlashSpeed3(UIButton button, bool ultra, bool wasFlashing)
        {
            if (ultra)
            {
                if (button.ForceState != 2) button.ForceState = FlashOn ? 1 : 0;
                return true;
            }
            if (wasFlashing && (button.ForceState == 0 || button.ForceState == 1)) button.ForceState = -1;
            return false;
        }

        private void UpdateAutoFastForward()
        {
            var family = vm?.TS1State?.CurrentFamily;
            if (vm == null || !vm.Ready || family == null) return;
            //household Sims who aren't on the lot (at work or school) are kept as objects out of the world (as
            //VMTS1LotState creates absent members), so only Sims in the world count as home; and a Sim asleep (their
            //sleep state motive is set, as the motive decay reads it) doesn't count as awake
            var present = vm.Context.ObjectQueries.Avatars.Any(x => !x.Dead && family.RuntimeSubset.Contains(x.Object.OBJ.GUID)
                && x.Position != FSO.LotView.Model.LotTilePos.OUT_OF_WORLD
                && (x as VMAvatar)?.GetMotiveData(VMMotive.SleepState) == 0);

            if (present) AutoFastForwardDeclined = false;

            if (!AutoFastForward)
            {
                // only while running: never override pause (0), menus (-1) or speed changes the user made
                var locked = CoopManager.SpeedLock != 0 && CoopManager.SpeedLock != 3;
                if (!present && !AutoFastForwardDeclined && !locked && vm.SpeedMultiplier > 0)
                {
                    SpeedBeforeAutoFastForward = ClockSpeed(vm.SpeedMultiplier);
                    StartUltraSpeed();
                    AutoFastForward = true;
                }
            }
            else if (vm.SpeedMultiplier > 0 && vm.SpeedMultiplier < 10)
            {
                AutoFastForward = false; // the user picked a speed themselves; leave it until someone is home and awake
                AutoFastForwardDeclined = true;
            }
            else if (present && vm.SpeedMultiplier > 0)
            {
                ChangeSpeedTo(SpeedBeforeAutoFastForward);
                AutoFastForward = false;
            }
            else if (vm.SpeedMultiplier == 10) StartUltraSpeed(); // speed 3, picked again or after a pause
        }

        private void StartUltraSpeed()
        {
            ChangeSpeedTo(3); // with its sound, if it was slower
            if (vm.SpeedMultiplier == 10) vm.SpeedMultiplier = UltraMultiplier;
        }

        /// <summary>The player picked a speed (0 pause, 1-3 as on the clock).</summary>
        private void ChooseSpeed(int speed)
        {
            if (vm == null) return;
            var before = vm.SpeedMultiplier;
            ChangeSpeedTo(speed);
            if (!IsCoopGuest) CoopManager.HostChoseSpeed(before, vm.SpeedMultiplier);
        }

        public void ChangeSpeedTo(int speed)
        {
            //0 speed is 0x
            //1 speed is 1x
            //2 speed is 3x
            //3 speed is 10x

            if (vm == null) return;
            if (IsCoopGuest)
            {
                //the host owns the clock. Every tick it sends carries the speed to run it at.
                CoopManager.RequestSpeed(speed);
                return;
            }
            if (vm.SpeedMultiplier == -1) return;

            switch (Math.Min(vm.SpeedMultiplier, 10))
            {
                case 0:
                    switch (speed)
                    {
                        case 1:
                            HITVM.Get().PlaySoundEvent(UISounds.SpeedPTo1); break;
                        case 2:
                            HITVM.Get().PlaySoundEvent(UISounds.SpeedPTo2); break;
                        case 3:
                            HITVM.Get().PlaySoundEvent(UISounds.SpeedPTo3); break;
                    }
                    break;
                case 1:
                    switch (speed)
                    {
                        case 0:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed1ToP); break;
                        case 2:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed1To2); break;
                        case 3:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed1To3); break;
                    }
                    break;
                case 3:
                    switch (speed)
                    {
                        case 0:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed2ToP); break;
                        case 1:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed2To1); break;
                        case 3:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed2To3); break;
                    }
                    break;
                case 10:
                    switch (speed)
                    {
                        case 0:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed3ToP); break;
                        case 1:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed3To1); break;
                        case 2:
                            HITVM.Get().PlaySoundEvent(UISounds.Speed3To2); break;
                    }
                    break;
            }

            switch (speed)
            {
                case 0: vm.SpeedMultiplier = 0; break;
                case 1: vm.SpeedMultiplier = 1; break;
                case 2: vm.SpeedMultiplier = 3; break;
                case 3: vm.SpeedMultiplier = 10; break;
            }
            vm.ResetTickAlign();
        }

        public override void Update(FSO.Common.Rendering.Framework.Model.UpdateState state)
        {
            FSO.SimAntics.Engine.VMTravelLog.Flush();
            //a guest is told what it is waiting for; a host at the neighbourhood, that it is hosting and for whom
            SetCoopStatus(CoopStatus());
            UpdateCoopPointers(state);
            UpdateCoopNames();
            UpdateCoopReaction();
            UpdateGuestCoopButton();
            UpdateCounters();
            //a guest that is not on a lot yet (watching the host's neighbourhood, or waiting) has no buttons of
            //its own, so Escape offers the way out
            if (IsCoopGuest && (vm == null || !GuestLotShown) && CoopLeaveAlert == null && state.NewKeys.Contains(Keys.Escape) && !UICoopChat.HasKeys(state))
            {
                CoopLeaveAlert = new UIMobileAlert(new UIAlertOptions()
                {
                    Title = "Co-op",
                    Message = "Leave the host's game and go back to your own neighbourhood?",
                    Buttons = UIAlertButton.YesNo(
                        (b) => { CoopLeaveAlert.Close(); CoopLeaveAlert = null; CoopManager.Leave(); },
                        (b) => { CoopLeaveAlert.Close(); CoopLeaveAlert = null; })
                });
                GlobalShowDialog(CoopLeaveAlert, true);
            }
            //away from home the family is only activated once the lot is running, after the state we were sent
            if (IsCoopGuest && vm != null) ActiveFamily = vm.TS1State?.CurrentFamily;

            GameFacade.Game.IsFixedTimeStep = (vm == null || vm.Ready);
            
            Visible = World?.Visible != false && World?.State.Cameras.HideUI != true;
            GameFacade.Game.IsMouseVisible = Visible;
            TestMode.Update(this);

            var nofocus = !UITyping.Active(state);
            if (nofocus && state.NewKeys.Contains(Keys.D1)) ChooseSpeed(1);
            if (nofocus && state.NewKeys.Contains(Keys.D2)) ChooseSpeed(2);
            if (nofocus && state.NewKeys.Contains(Keys.D3)) ChooseSpeed(3);
            if (nofocus && state.NewKeys.Contains(Keys.P)) ChooseSpeed(0);
            if (nofocus && !IsCoopGuest && state.NewKeys.Contains(Keys.D0))
            {
                //frame advance
                ChangeSpeedTo(1);
                GameThread.NextUpdate((FSO.Common.Rendering.Framework.Model.UpdateState ustate) => ChangeSpeedTo(0));
            }
            base.Update(state);
            if (!IsCoopGuest) UpdateAutoFastForward();

            // Update weather effects (sounds and terrain)
            UpdateWeatherEffects();

            if (state.NewKeys.Contains(Microsoft.Xna.Framework.Input.Keys.F12) && GraphicsModeControl.Mode != GlobalGraphicsMode.Full2D)
            {
                GraphicsModeControl.ChangeMode((GraphicsModeControl.Mode == GlobalGraphicsMode.Full3D) ? GlobalGraphicsMode.Hybrid2D : GlobalGraphicsMode.Full3D);
            }

            /*
            if (state.NewKeys.Contains(Keys.F12))
            {
                ChangeSpeedTo(1);
                //running 10000 ticks
                var timer = new System.Diagnostics.Stopwatch();
                timer.Start();

                for (int i=0; i<10000; i++)
                {
                    vm.Tick();
                }

                timer.Stop();
                UIScreen.GlobalShowDialog(new UIMobileAlert(new UIAlertOptions() {
                    Title = "Benchmark",
                    Message = "10000 ticks took " + timer.ElapsedMilliseconds + "ms."
                }), true);
            }
            */

            if (World != null)
            {
                //stub smooth zoom?
            }

            var leaving = SwitchLot > 0;
            if (leaving && CoopSession != null && !CoopTrip.ReadyToLeave(vm, !Downtown, SwitchLot == ActiveFamily.HouseNumber,
                TravelPlace(SwitchLot), state.Time.ElapsedGameTime.TotalSeconds))
            {
                leaving = false;
                vm.SpeedMultiplier = 0; //until the other player has said whether they come along
            }
            if (leaving)
            {
                var from = vm.GetGlobalValue(10);
                if (!Downtown) SavedLot = vm.Save();
                if (SwitchLot == ActiveFamily.HouseNumber && SavedLot != null)
                {
                    FSO.SimAntics.Engine.VMTravelLog.Write($"switching lot {from} -> {SwitchLot}: home, from the copy saved when the family left");
                    Downtown = false;
                    InitializeLot(SavedLot);
                    SavedLot = null;
                }
                else
                {
                    FSO.SimAntics.Engine.VMTravelLog.Write($"switching lot {from} -> {SwitchLot}: loading {Content.Get().Neighborhood.GetHousePath(SwitchLot)}" +
                        $" (family home {ActiveFamily.HouseNumber}, {(SavedLot == null ? "no saved home" : "home saved")})");
                    Downtown = true;
                    InitializeLot(Content.Get().Neighborhood.GetHousePath(SwitchLot), false);
                }
                SwitchLot = -1;
                FSO.SimAntics.Engine.VMTravelLog.Write($"arrived at lot {vm?.GetGlobalValue(10)} (neighbourhood mode {CurrentNeighborhoodMode}, " +
                    $"zoning {(Content.Get().Neighborhood.ZoningDictionary.TryGetValue(vm?.GetGlobalValue(10) ?? 0, out var zone) ? zone.ToString() : "not listed")})");
            }
            else if (SwitchLot <= 0 && SwitchLot != -1) //(above 0, the other player is still being asked along)
            {
                FSO.SimAntics.Engine.VMTravelLog.Write($"lot switch to {SwitchLot} ignored: not a lot number");
                SwitchLot = -1;
            }
            //vm.Context.Clock.Hours = 12;
            if (vm != null)
            {
                if (CoopSession == null && !IsCoopGuest) Utils.SimOutfits.Complete(vm); //in co-op, each tick does it
                vm.Update();
            }

            //SaveHouseButton_OnButtonClick(null);
        }

        private void UpdateWeatherEffects()
        {
            // Apply deferred weather state once Blueprint is available
            if (PendingWeatherData.HasValue && vm?.Context?.Blueprint?.Weather != null)
            {
                vm.Context.Blueprint.Weather.SetWeather(PendingWeatherData.Value);
                PendingWeatherData = null;
            }

            if (vm?.Context?.Blueprint?.Weather == null) return;

            var weather = vm.Context.Blueprint.Weather;
            if (IsCoopGuest) weather.SetWeather(CoopManager.HostWeather); //the same weather as the host has
            else if (WeatherSeen != null && weather != WeatherSeen) weather.SetWeather(WeatherNow);
            WeatherSeen = weather;
            WeatherNow = weather.WeatherData;
            if (!IsCoopGuest) CoopManager.SetWeather(WeatherNow);
            var clock = vm.Context.Clock;
            weather.SimSeed = vm.GetGlobalValue(10); //each lot has its own
            weather.SimHour = clock.Hours + clock.Minutes / 60f;
            weather.SimDay = (clock.Year * 12 + clock.Month) * 30 + clock.DayOfMonth;
            var currentType = weather.WeatherType;
            var currentThunder = weather.IsThunder;
            var currentIntensity = weather.WeatherIntensity;

            // Thunder timer runs every frame regardless of state changes
            if (LastThunder && LastWeatherType == WeatherType.Rain && LastSoundIntensity > 0.1f && vm?.SpeedMultiplier > 0)
            {
                ThunderTimer -= 1f / 60f;
                if (ThunderTimer <= 0)
                {
                    WeatherSounds.PlayThunder(LastSoundIntensity * 0.8f);
                    ThunderTimer = 5f + (float)ThunderRandom.NextDouble() * 10f;
                }
            }

            // Pause/resume rain sound to match game speed
            // SpeedMultiplier is 0 when explicitly paused, -1 in build/buy/options mode
            if (vm.SpeedMultiplier <= 0)
                WeatherSounds.PauseRain();
            else
                WeatherSounds.ResumeRain();

            bool stateChanged = currentType != LastWeatherType ||
                              currentThunder != LastThunder ||
                              Math.Abs(currentIntensity - LastSoundIntensity) > 0.05f;

            if (!stateChanged) return;

            if (currentType == WeatherType.Rain && currentIntensity > 0.1f)
                WeatherSounds.PlayRain(currentIntensity);
            else
            {
                WeatherSounds.StopRain();
                ThunderTimer = 0f;
            }

            if (vm?.Context?.Blueprint?.Terrain != null)
            {
                if (currentType == WeatherType.Snow && currentIntensity > 0.1f)
                {
                    // if it's snowing, make the grass snowy
                    if (!TerrainSnowApplied)
                    {
                        var terrain = vm.Context.Blueprint.Terrain;
                        terrain.ForceSnow(0);
                        terrain.UpdateLotType();
                        terrain.TerrainDirty = true;
                        TerrainSnowApplied = true;
                    }
                }
                else
                {   // remove it when it stops #TODO, don't do this on snow vacation lots
                    if (TerrainSnowApplied)
                    {
                        var terrain = vm.Context.Blueprint.Terrain;
                        terrain.ForceSnow(1);
                        terrain.UpdateLotType();
                        terrain.TerrainDirty = true;
                        TerrainSnowApplied = false;
                    }
                }
            }

            LastWeatherType = currentType;
            LastThunder = currentThunder;
            LastSoundIntensity = currentIntensity;
        }

        public override void PreDraw(UISpriteBatch batch)
        {
            base.PreDraw(batch);
            vm?.PreDraw();
        }

        public void CleanupLastWorld()
        {
            if (vm == null) return;
            CoopManager.LeaveLot(); //guests are told where we go next when we get there

            //clear our cache too, if the setting lets us do that
            TimedReferenceController.Clear();
            TimedReferenceController.Clear();

            if (ZoomLevel < 4) ZoomLevel = 5;
            WeatherSounds.StopRain();
            LastSoundIntensity = -1;
            LastWeatherType = WeatherType.Rain;
            LastThunder = false;
            vm.Context.Ambience.Kill();
            foreach (var ent in vm.Entities)
            { //stop object sounds
                var threads = ent.SoundThreads;
                for (int i = 0; i < threads.Count; i++)
                {
                    threads[i].Sound.RemoveOwner(ent.ObjectID);
                }
                threads.Clear();
            }
            vm.CloseNet(VMCloseNetReason.LeaveLot);
            GameFacade.Scenes.Remove(World);
            World.Dispose();
            //LotControl.Dispose();
            LotControl.CloseQuestion();
            this.Remove(LotControl);
            this.Remove(Frontend);
            vm.SuppressBHAVChanges();
            vm = null;
            World = null;
            Driver = null;
            LotControl = null;
        }

        private VMMarshal SavedLot;

        public void InitializeLot()
        {
            CleanupLastWorld();
            World = new FSO.LotView.World(GameFacade.GraphicsDevice);

            World.Opacity = 1;
            GameFacade.Scenes.Add(World);

            var globalLink = new VMTS1GlobalLinkStub();
            if (IsCoopGuest) Driver = CoopGuest.Driver;
            else if (CoopManager.Host != null)
            {
                var coopDriver = new CoopServerDriver(globalLink);
                Driver = coopDriver;
                CoopManager.EnterLot(coopDriver);
            }
            else Driver = new VMServerDriver(globalLink);

            vm = new VM(new VMContext(World), Driver, new UIHeadlineRendererProvider());
            vm.ListenBHAVChanges();
            vm.Init();

            LastSoundIntensity = -1;
            LastWeatherType = WeatherType.Rain;
            LastThunder = false;
            TerrainSnowApplied = false;
            ThunderTimer = 0f;
            PendingWeatherData = null;
            WeatherSeen = null;

            LotControl = new UILotControl(vm, World);
            if (!IsCoopGuest) this.AddAt(0, LotControl); //a guest has no lot to show yet. see VMRefreshed

            if (m_ZoomLevel > 3)
            {
                World.Visible = false;
                LotControl.Visible = false;
            }

            ZoomLevel = Math.Max(ZoomLevel, 4);

            if (IDEHook.IDE != null) IDEHook.IDE.StartIDE(vm);

            vm.OnFullRefresh += VMRefreshed;
            //vm.OnEODMessage += LotControl.EODs.OnEODMessage;
            vm.OnRequestLotSwitch += VMLotSwitch;
            vm.OnGenericVMEvent += Vm_OnGenericVMEvent;
        }

        public void InitializeLot(VMMarshal marshal)
        {
            InitializeLot();
            vm.MyUID = 65537;
            vm.Load(marshal);

            vm.TS1State.ActivateFamily(vm, ActiveFamily);

            var settings = GlobalSettings.Default;
            var myClient = new VMNetClient
            {
                PersistID = 1,
                RemoteIP = "local",
                AvatarState = new VMNetAvatarPersistState()
                {
                    Name = settings.LastUser ?? "",
                    DefaultSuits = new VMAvatarDefaultSuits(settings.DebugGender),
                    BodyOutfit = settings.DebugBody,
                    HeadOutfit = settings.DebugHead,
                    PersistID = 1,
                    SkinTone = (byte)settings.DebugSkin,
                    Gender = (short)(settings.DebugGender ? 1 : 0),
                    Permissions = FSO.SimAntics.Model.TSOPlatform.VMTSOAvatarPermissions.Admin,
                    Budget = 1000000
                }

            };

            var server = (VMServerDriver)Driver;
            server.ConnectClient(myClient);

            GameFacade.Cursor.SetCursor(CursorType.Normal);
            ZoomLevel = 1;

            Frontend = new UISimitoneFrontend(this);
            this.Add(Frontend);
        }

        public void ShowLoadErrors(List<VMLoadError> errors, bool verbose)
        {
            var errorMsg = GameFacade.Strings.GetString("153", "16");

            if (verbose)
            {
                errorMsg += "\n";
                foreach (var error in errors)
                {
                    errorMsg += "\n" + error.ToString();
                }
            }

            //signal thru the VM so we can stop time appropriately
            vm.LastSpeedMultiplier = vm.SpeedMultiplier;
            vm.SpeedMultiplier = 0;
            vm.SignalDialog(new VMDialogInfo
            {
                Block = true,
                Caller = null,
                Yes = "OK",
                DialogID = 0,
                Title = GameFacade.Strings.GetString("153", "17"),
                Message = errorMsg,
            });

            /*
            CloseAlert = new UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
            {
                Title = GameFacade.Strings.GetString("153", "17"), //missing objects!
                Message = errorMsg,
                Buttons = UIAlertButton.Ok(
                        (b) => { CloseAlert.Close(); CloseAlert = null; }
                        )
            });
            */
        }

        public void InitializeLot(string lotName, bool external)
        {
            if (lotName == "" || lotName[0] == '!') return;
            InitializeLot();
            
            if (!external)
            {
                // Old Town/Vacation whole-family trips set LotTransitInfo = 1; a date uses > 1 and
                // must stay caller-only. The lot's script only spawns the caller, so activate the
                // household here and let VerifyFamily add the missing members (and pets).
                var tripInProgress = (Content.Get().Neighborhood?.GameState?.LotTransitInfo ?? 0) == 1;
                if (ActiveFamily != null && (!Downtown || tripInProgress))
                {
                    ActiveFamily.SelectWholeFamily();
                    vm.TS1State.ActivateFamily(vm, ActiveFamily);
                    var tripScreen = this;
                    GameThread.NextUpdate((state) =>
                    {
                        if (tripScreen.vm != null)
                            tripScreen.vm.TS1State.VerifyFamily(tripScreen.vm);
                    });
                }
                BlueprintReset(lotName, null);
                // Read saved weather state now; apply it deferred in UpdateWeatherEffects
                // once Blueprint is available (BlueprintReset queues a command, so Blueprint
                // may still be null when this line runs).
                short pendingWeather = (short)(1 << 8);
                var weatherPath = Path.Combine(FSOEnvironment.UserDir, "LocalHouse/cas.weather");
                if (File.Exists(weatherPath))
                {
                    var bytes = File.ReadAllBytes(weatherPath);
                    if (bytes.Length >= 2) pendingWeather = BitConverter.ToInt16(bytes, 0);
                }
                PendingWeatherData = pendingWeather;

                if (vm.LoadErrors.Count > 0) GameThread.NextUpdate((state) => ShowLoadErrors(vm.LoadErrors, true));

                vm.MyUID = 65537;
                var settings = GlobalSettings.Default;
                var myClient = new VMNetClient
                {
                    PersistID = 1,
                    RemoteIP = "local",
                    AvatarState = new VMNetAvatarPersistState()
                    {
                        Name = settings.LastUser ?? "",
                        DefaultSuits = new VMAvatarDefaultSuits(settings.DebugGender),
                        BodyOutfit = settings.DebugBody,
                        HeadOutfit = settings.DebugHead,
                        PersistID = 1,
                        SkinTone = (byte)settings.DebugSkin,
                        Gender = (short)(settings.DebugGender ? 1 : 0),
                        Permissions = FSO.SimAntics.Model.TSOPlatform.VMTSOAvatarPermissions.Admin,
                        Budget = 1000000
                    }
                };

                if (Downtown)
                {
                    var ngbh = Content.Get().Neighborhood;
                    var crossData = ngbh.GameState;
                    var neigh = ngbh.GetNeighborIDForGUID(crossData.DowntownSimGUID);
                    if (neigh != null) {
                        var inv = ngbh.GetInventoryByNID(neigh.Value);
                        if (inv != null) {
                            var hr = inv.FirstOrDefault(x => x.Type == 2 && x.GUID == 7)?.Count ?? 0;
                            var min = inv.FirstOrDefault(x => x.Type == 2 && x.GUID == 8)?.Count ?? 0;
                            Driver.SendCommand(new VMNetSetTimeCmd()
                            {
                                Hours = hr,
                                Minutes = min,
                            });
                        }
                    }
                }

                var server = (VMServerDriver)Driver;
                server.ConnectClient(myClient);
                LoadSurrounding(short.Parse(lotName.Substring(lotName.Length - 6, 2)));

                GameFacade.Cursor.SetCursor(CursorType.Normal);
                ZoomLevel = 1;
            }

            Frontend = new UISimitoneFrontend(this);
            this.Add(Frontend);
        }

        public void LoadSurrounding(short houseID)
        {
            return;
            var surrounding = new NBHm(new OBJ(File.OpenRead(@"C:\Users\Rhys\Desktop\fso 2018\nb4.obj")));
            NBHmHouse myH = null;
            var myHeight = vm.Context.Blueprint.InterpAltitude(new Vector3(0, 0, 0));
            if (!surrounding.Houses.TryGetValue(houseID, out myH)) return;
            foreach (var house in surrounding.Houses)
            {
                if (house.Key == houseID) continue;
                var h = house.Value;
                //let's make their lot as a surrounding lot
                var gd = World.State.Device;
                var subworld = World.MakeSubWorld(gd);
                subworld.Initialize(gd);
                var tempVM = new VM(new VMContext(subworld), new VMServerDriver(new VMTSOGlobalLinkStub()), new VMNullHeadlineProvider());
                tempVM.Init();
                BlueprintReset(Content.Get().Neighborhood.GetHousePath(house.Key), tempVM);
                subworld.State.Level = 5;
                var subHeight = tempVM.Context.Blueprint.InterpAltitude(new Vector3(0, 0, 0));
                tempVM.Context.Blueprint.BaseAlt = (int)Math.Round(((subHeight - myHeight) + myH.Position.Y - h.Position.Y) / tempVM.Context.Blueprint.TerrainFactor);
                subworld.UseFade = false;
                subworld.GlobalPosition = new Vector2((myH.Position.X - h.Position.X), (myH.Position.Z - h.Position.Z));

                foreach (var obj in tempVM.Entities)
                {
                    obj.Position = obj.Position;
                }

                vm.Context.Blueprint.SubWorlds.Add(subworld);
            }
            vm.Context.World.InitSubWorlds();
        }

        public void BlueprintReset(string path, VM vm)
        {
            string filename = Path.GetFileName(path);
            bool isSurrounding = true;
            if (vm == null)
            {
                isSurrounding = false;
                vm = this.vm;
            }
            try
            {
                using (var file = new BinaryReader(File.OpenRead(Path.Combine(FSOEnvironment.UserDir, "LocalHouse/") + filename.Substring(0, filename.Length - 4) + ".fsov")))
                {
                    var marshal = new FSO.SimAntics.Marshals.VMMarshal();
                    marshal.Deserialize(file);
                    //vm.SendCommand(new VMStateSyncCmd()
                    //{
                    //    State = marshal
                    //});

                    vm.Load(marshal);
                    vm.Reset();
                }
            }
            catch (Exception)
            {
                var floorClip = Rectangle.Empty;
                var offset = new Point();
                var targetSize = 0;

                var isIff = path.EndsWith(".iff");
                short jobLevel = -1;
                if (isIff) jobLevel = short.Parse(path.Substring(path.Length - 6, 2));
                vm.SendCommand(new VMBlueprintRestoreCmd
                {
                    JobLevel = jobLevel,
                    XMLData = File.ReadAllBytes(path),
                    IffData = isIff,

                    FloorClipX = floorClip.X,
                    FloorClipY = floorClip.Y,
                    FloorClipWidth = floorClip.Width,
                    FloorClipHeight = floorClip.Height,
                    OffsetX = offset.X,
                    OffsetY = offset.Y,
                    TargetSize = targetSize
                });
            }

            var isSimless = (ActiveFamily == null && !isSurrounding);
            if (!isSurrounding && Driver is CoopServerDriver coopDriver) coopDriver.LoadingSimless = isSimless;
            vm.SpeedMultiplier = -1;
            vm.Tick();
            vm.SpeedMultiplier = 1;

            if (isSimless)
            {
                vm.SpeedMultiplier = -1;
            }
            vm.SetGlobalValue(32, (short)(isSimless ? 1 : 0));
        }


        private void Vm_OnGenericVMEvent(VMEventType type, object data)
        {
            switch (type)
            {
                case VMEventType.TS1BuildBuyChange:
                    Frontend?.ModeSwitcher?.UpdateBuildBuy();
                    Frontend?.DesktopUCP?.UpdateBuildBuy();
                    break;
            }
        }

        private void VMLotSwitch(uint lotId)
        {
            if (IsCoopGuest) return; //the host switches, then sends us the new lot
            vm.SpeedMultiplier = 0;
            if ((short)lotId == -1)
            {
                lotId = (uint)ActiveFamily.HouseNumber;
            }
            SwitchLot = (int)lotId;
            FSO.SimAntics.Engine.VMTravelLog.Write($"lot switch queued: {SwitchLot} (current lot {vm.GetGlobalValue(10)}, family home {ActiveFamily?.HouseNumber}, away from home {Downtown})");
        }

        private void VMRefreshed()
        {
            if (vm == null) return;
            if (IsCoopGuest)
            {
                //a lot state arrived from the host: on joining, when the host changes lot, or to fix a desync
                ActiveFamily = vm.TS1State.CurrentFamily;
                if (!GuestLotShown)
                {
                    GuestLotShown = true;
                    CoopManager.GuestLotShown();
                    this.AddAt(0, LotControl);
                    GameFacade.Cursor.SetCursor(CursorType.Normal);
                    ZoomLevel = 1;
                    Frontend = new UISimitoneFrontend(this);
                    this.Add(Frontend);
                }
            }
            LotControl.ActiveEntity = null;
            LotControl.RefreshCut();
        }

        private void SaveHouseButton_OnButtonClick(UIElement button)
        {
            if (vm == null) return;

            var exporter = new VMWorldExporter();
            Directory.CreateDirectory(Path.Combine(FSOEnvironment.UserDir, "Blueprints/cas.xml"));
            exporter.SaveHouse(vm, Path.Combine(FSOEnvironment.UserDir, "Blueprints/cas.xml"));
            var marshal = vm.Save();
            Directory.CreateDirectory(Path.Combine(FSOEnvironment.UserDir, "LocalHouse/"));
            using (var output = new FileStream(Path.Combine(FSOEnvironment.UserDir, "LocalHouse/cas.fsov"), FileMode.Create))
            {
                marshal.SerializeInto(new BinaryWriter(output));
            }
            var weatherData = vm.Context.Blueprint?.Weather?.WeatherData ?? (short)(1 << 8);
            File.WriteAllBytes(Path.Combine(FSOEnvironment.UserDir, "LocalHouse/cas.weather"), BitConverter.GetBytes(weatherData));
        }

        private UIMobileAlert CloseAlert;
        public override bool CloseAttempt()
        {
            if (CloseAlert != null) return true;

            GameThread.NextUpdate(x =>
            {
                if (CloseAlert == null)
                {
                    var canSave = vm != null && !IsCoopGuest;
                    CloseAlert = new UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
                    {
                        Title = GameFacade.Strings.GetString("153", "1"), //quit?
                        Message = GameFacade.Strings.GetString("153", canSave?"6":"2"), //are you sure (2), save before quitting (3)
                        Buttons = 
                        canSave?
                        UIAlertButton.YesNoCancel(
                            (b) => { Save(); GameFacade.Game.Exit(); },
                            (b) => { GameFacade.Game.Exit(); },
                            (b) => { CloseAlert.Close(); CloseAlert = null; }
                            )
                        :
                        UIAlertButton.YesNo(
                            (b) => { GameFacade.Game.Exit(); },
                            (b) => { CloseAlert.Close(); CloseAlert = null; }
                            )
                    });
                    GlobalShowDialog(CloseAlert, true);
                }
            });
            return false;
        }

        public void ReturnToNeighbourhood()
        {
            if (IsCoopGuest)
            {
                ExitLot(); //the lot is the host's to save
                return;
            }
            if (CloseAlert == null)
            {
                CloseAlert = new UIMobileAlert(new FSO.Client.UI.Controls.UIAlertOptions
                {
                    Title = GameFacade.Strings.GetString("153", "3"), //save
                    Message = GameFacade.Strings.GetString("153", "4"), //Do you want to save the game?
                    Buttons =
                    UIAlertButton.YesNoCancel(
                        (b) => { Save(); ExitLot(); CloseAlert.Close(); CloseAlert = null; },
                        (b) => { ExitLot(); CloseAlert.Close(); CloseAlert = null; },
                        (b) => { CloseAlert.Close(); CloseAlert = null; }
                        )
                });
                GlobalShowDialog(CloseAlert, true);
            }
        }

        public void Save()
        {
            if (IsCoopGuest) return; //the lot and neighbourhood belong to the host
            //save the house first
            var iff = new IffFile();
            vm.TS1State.UpdateSIMI(vm);
            var marshal = vm.Save();
            var fsov = new FSOV();
            fsov.ChunkLabel = "Simitone Lot Data";
            fsov.ChunkID = 1;
            fsov.ChunkProcessed = true;
            fsov.ChunkType = "FSOV";
            fsov.AddedByPatch = true;

            using (var stream = new MemoryStream())
            {
                marshal.SerializeInto(new BinaryWriter(stream));
                fsov.Data = stream.ToArray();
            }

            iff.AddChunk(fsov);

            var simi = vm.TS1State.SimulationInfo;
            simi.ChunkProcessed = true;
            simi.AddedByPatch = true;
            iff.AddChunk(simi);

            Texture2D roofless = null;
            var thumb = World.GetLotThumb(GameFacade.GraphicsDevice, (tex) => roofless = FSO.Common.Utils.TextureUtils.Decimate(tex, GameFacade.GraphicsDevice, 2, false));
            thumb = FSO.Common.Utils.TextureUtils.Decimate(thumb, GameFacade.GraphicsDevice, 2, false);

            //the neighbourhood map's picture of the lot sometimes comes out with its floors and roof black (see LotPictureGuard)
            PNG keepRoof = null, keepRoofless = null;
            bool Broken(out string stats)
            {
                var withRoof = Utils.LotPictureGuard.LooksBroken(thumb, out var roofStats);
                var without = Utils.LotPictureGuard.LooksBroken(roofless, out var rooflessStats);
                stats = "with roof " + roofStats + ", without " + rooflessStats;
                return withRoof || without;
            }
            try
            {
                if (Broken(out var stats))
                {
                    var why = Utils.LotPictureGuard.Describe(World, vm);
                    roofless = null;
                    thumb = World.GetLotThumb(GameFacade.GraphicsDevice, (tex) => roofless = FSO.Common.Utils.TextureUtils.Decimate(tex, GameFacade.GraphicsDevice, 2, false));
                    thumb = FSO.Common.Utils.TextureUtils.Decimate(thumb, GameFacade.GraphicsDevice, 2, false);
                    var again = Broken(out var stats2);
                    if (again)
                    {
                        //keep the picture the house had, if Simitone saved one; the map needs one, so otherwise this one stays
                        var old = Content.Get().Neighborhood.GetHouse(vm.GetGlobalValue(10));
                        var oldRoof = old?.Get<PNG>(513);
                        var oldRoofless = old?.Get<PNG>(512);
                        if (oldRoof?.data != null && oldRoofless?.data != null)
                        {
                            keepRoof = new PNG() { data = oldRoof.data };
                            keepRoofless = new PNG() { data = oldRoofless.data };
                        }
                    }
                    Utils.LotPictureGuard.Note?.Invoke("The lot's picture came out with black floors and roof (" + stats + "). Rendered again: "
                        + (again ? stats2 + ", still broken; " + ((keepRoof != null) ? "kept the picture it had." : "it had none to keep, so this one is saved.")
                            : "fine.") + " Renderer: " + why);
                }
            }
            catch (Exception)
            {
                //the picture's check must never stop a save
            }

            var tPNG = (keepRoof != null) ? DescribePNG(keepRoof) : GeneratePNG(thumb);
            tPNG.ChunkID = 513;
            iff.AddChunk(tPNG);

            var rPNG = (keepRoofless != null) ? DescribePNG(keepRoofless) : GeneratePNG(roofless);
            rPNG.ChunkID = 512;
            iff.AddChunk(rPNG);

            Content.Get().Neighborhood.SaveHouse(vm.GetGlobalValue(10), iff);
            Content.Get().Neighborhood.SaveNeighbourhood(true);

            // Write weather sidecar alongside the save
            var weatherData = vm.Context.Blueprint?.Weather?.WeatherData ?? (short)(1 << 8);
            Directory.CreateDirectory(Path.Combine(FSOEnvironment.UserDir, "LocalHouse/"));
            File.WriteAllBytes(Path.Combine(FSOEnvironment.UserDir, "LocalHouse/cas.weather"), BitConverter.GetBytes(weatherData));
        }

        public PNG GeneratePNG(Texture2D data)
        {
            var png = new PNG();
            using (var stream = new MemoryStream())
            {
                data.SaveAsPng(stream, data.Width, data.Height);
                png.data = stream.ToArray();
            }

            return DescribePNG(png);
        }

        /// <summary>Labels a lot picture chunk as GeneratePNG does.</summary>
        private PNG DescribePNG(PNG png)
        {
            png.ChunkLabel = "Lot Thumbnail";
            png.ChunkProcessed = true;
            png.ChunkType = "PNG_";
            png.AddedByPatch = true;

            return png;
        }

        public void ExitLot()
        {
            if (!IsCoopGuest) CoopTrip.Reset();
            if (IsCoopGuest)
            {
                CoopManager.Leave(); //ends in CoopEnded, which brings our own neighbourhood back
                return;
            }
            CleanupLastWorld();
            CoopWorld.Restore(); //a guest that had the host's neighbourhood loaded gets its own back
            CoopContentScanner.Restore(); //and its own objects
            NeighSelection(CurrentNeighborhoodMode);
            Downtown = false;
            SavedLot = null;
        }
    }

    public enum NeighSelectionMode
    {
        Normal,
        MoveIn,
        MoveInMagic
    }
}
