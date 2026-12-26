using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Model;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.Content;
using FSO.HIT;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using FSO.SimAntics.NetPlay.Model.Commands;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using Simitone.Client.UI.Panels;
using Simitone.Client.UI.Panels.LiveSubpanels;
using Simitone.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.UI.DualScreen
{
    /// <summary>
    /// A lot's controls on the second screen, so the main screen only shows the lot. Everything has one place
    /// (<see cref="DualLayout"/>) and nothing moves, opens or closes as it's used:
    /// - along the top, the money and the clock, with the clock's four speed buttons always out;
    /// - down the right, the floor (up, its name, down) and the four wall views, each a button of its own;
    /// - along the bottom, Live, Buy, Build and Options.
    /// In live mode, between those:
    /// - down the left, the controlled Sim's pages by their icons (the main panel's): needs, job, personality,
    ///   relationships and inventory. The pad's LT and RT turn them too. The main screen's panel stays closed;
    /// - the family: tap a Sim to control them (the one you control is ringed). Under each portrait an arc shows
    ///   the Sim's mood, and a mark shows when one of their needs is nearly out, so the whole household can be
    ///   read at a glance;
    /// - the page, under its title: the needs in the game's two columns, or one of the game's own panels laid out
    ///   for this space (see <see cref="UISubpanel.Area"/>);
    /// - the controlled Sim's actions (tap one to cancel it, as on the main screen, which hides its own queue
    ///   unless the controller is using it).
    /// In buy and build mode, the catalog instead (<see cref="UIDualCatalog"/>), left of the floor and walls; in
    /// options mode, Options' buttons and the list of the controller's buttons (<see cref="UIDualOptions"/>).
    /// Tapping the lit mode again goes back to Live. From those, Live goes back to live mode; in live mode it goes
    /// back to the needs.
    /// The main screen hides its own copies of these while the second screen shows them, and its panel stays closed
    /// in every mode (UISimitoneFrontend).
    /// The pad reaches all of this from live mode: Y moves it here (to the actions, or the page's button if there are
    /// none), the d-pad moves between the controls, A presses one, LT and RT still turn the pages, and B or Y goes
    /// back to the lot. In options mode the pad is here throughout, and B goes back to live mode (see
    /// <see cref="PadUpdate"/>, run by UILotControlPadHelper).
    /// </summary>
    public class UIDualDeck : UIContainer, IPadScope
    {
        private readonly TS1GameScreen Game;
        private readonly float W, H;
        public readonly DualLayout Layout;

        private UIClockPanel Clock;
        private UIStencilButton FloorUp, FloorDown;
        private UILabel FloorLabel;
        private int LastFloor = -1;
        private readonly UIStencilButton[] WallButtons = new UIStencilButton[4];
        private UIDualBand WallDivider;
        /// <summary>Live mode's part (the pages' buttons, family, page, actions); hidden while the catalog shows.</summary>
        private UIContainer LiveGroup = new UIContainer();
        private UIDualCatalog Catalog;
        /// <summary>Options mode's part, made for each visit to the mode (so it opens on the options).</summary>
        private UIDualOptions Options;
        private UIMoneyPanel Money;

        private readonly List<FamilyEntry> Family = new List<FamilyEntry>();
        private string FamilyKey;
        /// <summary>A need at or under this (of -100 to 100) marks the Sim's portrait: it's nearly out.</summary>
        private const int CriticalNeed = -70;

        private readonly UIMotiveBar[] Motives = new UIMotiveBar[8];
        private readonly UILabel[] MotiveLabels = new UILabel[8];

        /// <summary>The deck on the second screen, while there is one (the pad turns its pages).</summary>
        public static UIDualDeck Current { get; private set; }
        /// <summary>The pages' names (the main panel's), for the pad's prompts.</summary>
        public static string[] PageNames => Current?.Names ?? DualText.DefaultPageNames;
        private readonly string[] Names;
        /// <summary>The Sim's page showing: 0 needs, then job, personality, relationships, inventory.</summary>
        public int Page { get; private set; }
        private UISubpanel PagePanel;
        /// <summary>The last page: the lot's plan (not one of the main panel's; it's the second screen's own).</summary>
        private readonly int PlanPage;
        private UIDualPlan Plan;
        private readonly UICatButton[] PageButtons;
        private UIDualTitle Title;
        private string TitleFor;
        private UIInteractionQueue Queue;
        private QueuePadTarget QueueTarget;
        private static readonly VMMotive[] MotiveOrder =
        {
            VMMotive.Hunger, VMMotive.Comfort, VMMotive.Hygiene, VMMotive.Bladder,
            VMMotive.Energy, VMMotive.Fun, VMMotive.Social, VMMotive.Room
        };

        private static readonly UIMainPanelMode[] TabModes = { UIMainPanelMode.LIVE, UIMainPanelMode.BUY, UIMainPanelMode.BUILD, UIMainPanelMode.OPTIONS };
        private static readonly string[] TabIcons = { "mode_live.png", "mode_buy.png", "mode_build.png", "mode_options.png" };
        private readonly UIContainer[] TabHolders = new UIContainer[4];
        private readonly TabButton[] Tabs = new TabButton[4];
        private static readonly string[] WallIcons = { "cut_stencil_down.png", "cut_stencil_away.png", "cut_stencil_up.png", "cut_stencil_roof.png" };

        public UIDualDeck(TS1GameScreen game, float width, float height)
        {
            Game = game;
            W = width;
            H = height;
            Layout = new DualLayout(width, height);
            var ui = Content.Get().CustomUI;
            var gd = GameFacade.GraphicsDevice;

            // --- the frame: bands in the main panel's colour behind the header, the floor and walls, and the modes
            Add(new UIDualBand(Layout.Header));
            Add(new UIDualBand(Layout.Footer));
            Add(new UIDualBand(Layout.RightRail, 0.8f));
            Add(LiveGroup);

            // --- header: money (left) and the clock with its speeds (right)
            Money = new UIMoneyPanel(game);
            Money.Position = Layout.MoneyPosition;
            //(nothing above it to drift up into: a change shows beside it)
            Money.ChangeFrom = new Vector2(134, 0);
            Money.ChangeTo = new Vector2(134, -16);
            Money.ChangeAlignment = TextAlignment.Left | TextAlignment.Middle;
            Add(Money);

            Clock = new UIClockPanel(game.vm);
            Clock.Pin(DualLayout.SpeedPitch, DualLayout.MinTouch);
            Clock.Position = Layout.ClockPosition;
            for (int i = 0; i < Clock.Btns.Length && i < DualText.Speeds.Length; i++) Clock.Btns[i].Tooltip = DualText.Speeds[i];
            Add(Clock);

            // --- down the right: the floor (as the main screen's panel has it: up, its name, down), then the wall views
            var railScale = Math.Min(1f, Layout.RailButton / (float)DualLayout.MinTouch);
            FloorUp = new UIStencilButton(ui.Get("level_up.png").Get(gd));
            FloorUp.Tooltip = DualText.FloorUp;
            FloorUp.OnButtonClick += (b) => { if (Game.Level < 5) Game.Level++; };
            Place(FloorUp, Layout.FloorUp, 51, 51, railScale);
            Add(FloorUp);
            FloorLabel = new UILabel();
            FloorLabel.CaptionStyle = FloorLabel.CaptionStyle.Clone();
            FloorLabel.CaptionStyle.Size = 15;
            FloorLabel.CaptionStyle.Color = UIStyle.Current.Text;
            FloorLabel.Alignment = TextAlignment.Middle | TextAlignment.Center;
            FloorLabel.Position = new Vector2(Layout.FloorLabel.X, Layout.FloorLabel.Y);
            FloorLabel.Size = new Vector2(Layout.FloorLabel.Width, Layout.FloorLabel.Height);
            Add(FloorLabel);
            FloorDown = new UIStencilButton(ui.Get("level_down.png").Get(gd));
            FloorDown.Tooltip = DualText.FloorDown;
            FloorDown.OnButtonClick += (b) => { if (Game.Level > 1) Game.Level--; };
            Place(FloorDown, Layout.FloorDown, 51, 51, railScale);
            Add(FloorDown);

            var divider = Layout.RailDivider;
            WallDivider = new UIDualBand(divider) { Color = UIStyle.Current.Text * 0.25f };
            Add(WallDivider);
            // (the main screen keeps these behind one button, which opens them over the lot; here each has its place)
            for (int i = 0; i < 4; i++)
            {
                var mode = i;
                var button = new UIStencilButton(ui.Get(WallIcons[i]).Get(gd));
                button.Tooltip = DualText.WallViews[i];
                button.OnButtonClick += (b) => SetWalls(mode);
                Place(button, Layout.Wall(i), 52, 52, railScale);
                Add(button);
                WallButtons[i] = button;
            }

            // --- down the left: the Sim's pages, by the main panel's icons and names
            LiveGroup.Add(new UIDualBand(Layout.LeftRail, 0.8f));
            var pages = game.Frontend?.MainPanel?.LiveCategories;
            var count = Math.Max(1, Math.Min(DualText.DefaultPageNames.Length, pages?.Count ?? DualText.DefaultPageNames.Length));
            PlanPage = count;
            Names = new string[count + 1];
            PageButtons = new UICatButton[count + 1];
            for (int i = 0; i <= count; i++)
            {
                var page = i;
                //(the plan's button is the build catalog's for the house itself)
                Names[i] = (i == PlanPage) ? DualText.PlanPage : (pages?[i].Name ?? DualText.DefaultPageNames[i]);
                var button = new UICatButton(ui.Get((i == PlanPage) ? "cat_build_arch.png" : (pages?[i].IconName ?? DefaultPageIcons[i])).Get(gd));
                button.Tooltip = Names[i];
                button.OnButtonClick += (b) => ShowPage(page);
                Place(button, Layout.PageButton(i, count + 1), 65, 65, DualLayout.PageIconScale);
                LiveGroup.Add(button);
                PageButtons[i] = button;
            }

            // --- the page: a panel with a title bar along its top, as the dialogs have
            var body = Layout.PageBody;
            LiveGroup.Add(new UIDualBand(Rectangle.Union(Layout.PageTitle, body)));
            Title = new UIDualTitle(Layout.PageTitle.Width, Layout.PageTitle.Height);
            Title.Position = new Vector2(Layout.PageTitle.X, Layout.PageTitle.Y);
            LiveGroup.Add(Title);

            // --- needs: two columns of four (hunger, comfort, hygiene, bladder | energy, fun, social, room)
            const int pad = 14, between = 20;
            var colWidth = (body.Width - pad * 2 - between) / 2;
            //(a row is a name, about 16 high, over a 20 high bar: 42 from the name's top to the bar's bottom, with the
            //name's baseline 16 down)
            var rowPitch = Math.Min(46f, body.Height / 4f);
            var rowsTop = body.Y + (body.Height - rowPitch * 4) / 2 + (rowPitch - 42) / 2 + 16;
            for (int i = 0; i < 8; i++)
            {
                var x = body.X + pad + (i / 4) * (colWidth + between);
                var y = rowsTop + (i % 4) * rowPitch;

                var label = new UILabel();
                label.CaptionStyle = label.CaptionStyle.Clone();
                label.CaptionStyle.Size = 15;
                label.CaptionStyle.Color = UIStyle.Current.Text;
                label.Alignment = TextAlignment.Bottom;
                label.Size = new Vector2(1);
                label.Position = new Vector2(x + 2, y);
                label.Caption = GameFacade.Strings.GetString("f102", (i + 1).ToString());
                LiveGroup.Add(label);
                MotiveLabels[i] = label;

                var bar = new UIMotiveBar();
                bar.Width = colWidth;
                bar.Position = new Vector2(x, y + 6);
                LiveGroup.Add(bar);
                Motives[i] = bar;
            }

            // --- the controlled Sim's actions, under the page: the running one large on the left, the ones waiting
            // behind it in a row, each with a place wide enough to tap
            var s = DualLayout.QueueScale;
            Queue = new UIInteractionQueue(game.LotControl?.ActiveEntity, game.vm);
            Queue.ScaleX = Queue.ScaleY = s;
            Queue.Position = Layout.QueueActive; //(its places are measured from the running action's centre)
            Queue.ActivePosition = Vector2.Zero;
            Queue.WaitingPosition = new Vector2((Layout.QueueFirstWaiting.X - Layout.QueueActive.X) / s, 0);
            Queue.WaitingPitch = DualLayout.MinTouch / s;
            Queue.WaitingTouch = (int)(DualLayout.MinTouch / s);
            Queue.MaxWidth = (Layout.Centre.Right - Layout.QueueActive.X) / s;
            LiveGroup.Add(Queue);
            //(for the pad: the actions are one stop, left and right moving along them)
            var row = Layout.QueueRow;
            QueueTarget = new QueuePadTarget(Queue, new Rectangle(0, 0, row.Width, row.Height));
            QueueTarget.Position = new Vector2(row.X, row.Y);
            LiveGroup.Add(QueueTarget);

            // --- modes, along the bottom
            for (int i = 0; i < 4; i++)
            {
                var mode = TabModes[i];
                var holder = new UIContainer();
                holder.ScaleX = holder.ScaleY = DualLayout.ModeScale; //(the button animates its own scale when pressed)
                holder.Position = Layout.Mode(i);
                var btn = new TabButton(ui.Get(TabIcons[i]).Get(gd));
                btn.OnButtonClick += (b) => ModeClicked(mode);
                holder.Add(btn);
                Add(holder);
                TabHolders[i] = holder;
                Tabs[i] = btn;
            }
            Page = -1;
            ShowPage(0);
            Current = this;
        }

        private static readonly string[] DefaultPageIcons =
            { "live_motives.png", "live_job.png", "live_personality.png", "live_relationships.png", "live_inventory.png" };

        /// <summary>
        /// Puts a button's picture (of this size) in the middle of an area, at a scale, and makes the whole area its
        /// touch area: the pictures are smaller than a fingertip, their places aren't.
        /// </summary>
        private static void Place(UIButton button, Rectangle area, float artWidth, float artHeight, float scale)
        {
            button.ScaleX = button.ScaleY = scale;
            button.Position = new Vector2(area.X + (area.Width - artWidth * scale) / 2, area.Y + (area.Height - artHeight * scale) / 2);
            button.InflateHitbox((int)((area.Width / scale - artWidth) / 2), (int)((area.Height / scale - artHeight) / 2));
        }

        // ---- the pad (from the lot: see UILotControlPadHelper)

        /// <summary>Moves the pad between this screen's controls while it's here.</summary>
        public readonly UIFocusNavigator PadNavigator = new UIFocusNavigator();
        private bool PadExit;

        /// <summary>The pad's focus is on the actions (A cancels the one it's on).</summary>
        public bool PadOnQueue => PadNavigator.Focused == QueueTarget && QueueTarget != null;

        /// <summary>
        /// One update of the pad here: the d-pad moves, A presses, B asks to go back. False when the pad should go back
        /// to the lot (B, or nothing to move to). Its outline is drawn here, by the second screen.
        /// </summary>
        public bool PadUpdate(UpdateState state)
        {
            PadExit = false;
            if (!PadNavigator.Update(state, this))
            {
                PadEnd();
                return false;
            }
            //on the actions: the queue's own ring shows which one
            if (PadOnQueue)
            {
                if (!Queue.HasPadFocus) Queue.FocusLastForPad(sound: false);
            }
            else Queue.ClearPadFocus();
            SecondScreen.ElsewhereFocus = PadNavigator;
            SecondScreen.ElsewhereFocusFrame = SecondScreen.Frame;
            return !PadExit;
        }

        /// <summary>The pad went back to the lot.</summary>
        public void PadEnd()
        {
            PadNavigator.Clear();
            Queue.ClearPadFocus();
        }

        /// <summary>
        /// First the actions, if there are any; otherwise the button of the page showing. In options mode, the first
        /// of its buttons.
        /// </summary>
        public UIElement PadDefaultFocus
        {
            get
            {
                if (Options != null) return Options.PadDefaultFocus;
                return (QueueTarget.PadFocusable) ? (UIElement)QueueTarget : PageButtons[Page];
            }
        }

        /// <summary>Options mode shows the list of the controller's buttons (B goes back to the options from it).</summary>
        public bool OptionsOnControls => Options != null && Options.ShowingControls;

        public bool PadCancel()
        {
            HITVM.Get().PlaySoundEvent(UISounds.Click);
            if (Options != null && Options.PadBack()) return true; //(from the list to the options)
            PadExit = true;
            return true;
        }

        // ---- the Sim's pages

        /// <summary>
        /// Shows one of the pages (wrapping round): the Sim's needs, one of the game's live panels, or the lot's plan.
        /// </summary>
        public void ShowPage(int page)
        {
            var count = Names.Length;
            page = ((page % count) + count) % count;
            if (page == Page && (page == 0 || PagePanel != null || Plan != null)) return;
            Page = page;
            PagePanel?.Kill();
            PagePanel = null;
            if (Plan != null)
            {
                LiveGroup.Remove(Plan);
                Plan = null;
            }
            UISubpanel panel = null;
            //the game's panels, laid out for the page's area here (on the main screen they're a strip along the bottom)
            var body = Layout.PageBody;
            var area = new Point(body.Width, body.Height);
            switch (page)
            {
                case 1: panel = new UIJobSubpanel(Game, area); break;
                case 2: panel = new UIPersonalitySubpanel(Game, area); break;
                case 3: panel = new UIRelationshipSubpanel(Game, area); break;
                case 4: panel = new UIInventorySubpanel(Game, area); break;
            }
            if (panel != null)
            {
                panel.Position = new Vector2(body.X, body.Y);
                LiveGroup.Add(panel);
                PagePanel = panel;
            }
            if (page == PlanPage)
            {
                Plan = new UIDualPlan(Game, body.Width, body.Height);
                Plan.Position = new Vector2(body.X, body.Y);
                LiveGroup.Add(Plan);
            }
            for (int i = 0; i < PageButtons.Length; i++) PageButtons[i].Selected = i == page;
            foreach (var label in MotiveLabels) label.Visible = page == 0;
            TitleFor = null;
            UpdateTitle();
            UpdateMotives();
        }

        /// <summary>The next (1) or previous (-1) page: the pad's RT and LT.</summary>
        public void TurnPage(int direction)
        {
            ShowPage(Page + direction);
            HITVM.Get().PlaySoundEvent(UISounds.Click);
        }

        /// <summary>The page's title: whose page it is, and which. The plan's: which floor it's of.</summary>
        private void UpdateTitle()
        {
            if (Page == PlanPage)
            {
                var level = Game.Level;
                var planKey = "plan/" + level;
                if (planKey == TitleFor) return;
                TitleFor = planKey;
                Title.Caption = DualText.PageTitle(Names[Page], FloorName(level));
                return;
            }
            var sim = Game.SelectedAvatar;
            var key = (sim?.ObjectID ?? -1) + "/" + Page;
            if (key == TitleFor) return;
            TitleFor = key;
            Title.Caption = (sim == null) ? DualText.NoSim : DualText.PageTitle(sim.Name, Names[Page]);
        }

        /// <summary>A floor's name, as the main panel has it.</summary>
        private string FloorName(int level)
        {
            var names = Game.Frontend?.MainPanel?.FloorNames;
            return (names != null && level >= 1 && level <= names.Length) ? names[level - 1] : level.ToString();
        }

        public override void Update(UpdateState state)
        {
            UpdateFamily();
            UpdateMotives();
            UpdateTitle();
            var owner = Game.LotControl?.ActiveEntity;
            if (Queue.QueueOwner != owner) Queue.QueueOwner = owner;
            UpdateWalls();
            UpdateFloor();
            UpdateCatalog();
            UpdateTabs();
            base.Update(state);
        }

        // ---- floor

        private void UpdateFloor()
        {
            var level = Game.Level;
            if (level != LastFloor)
            {
                LastFloor = level;
                FloorLabel.Caption = FloorName(level);
                FloorDown.Disabled = level <= 1;
                FloorUp.Disabled = level >= 5;
            }
        }

        // ---- walls: a button for each view, the one in use lit

        private void SetWalls(int mode)
        {
            if (Game.LotControl == null) return;
            var frontend = Game.Frontend;
            if (frontend != null) frontend.SetWallsMode(mode); //(as the main screen's picker does)
            else
            {
                Game.LotControl.World.State.DrawRoofs = mode == 3;
                Game.LotControl.WallsMode = mode;
            }
        }

        private void UpdateWalls()
        {
            var mode = Game.LotControl?.WallsMode ?? 0;
            for (int i = 0; i < WallButtons.Length; i++) WallButtons[i].Selected = i == mode;
        }

        // ---- buy and build: the catalog in place of live mode's part

        private void UpdateCatalog()
        {
            var mode = Game.Frontend?.MainPanel?.Mode ?? UIMainPanelMode.LIVE;
            var catalogMode = mode == UIMainPanelMode.BUY || mode == UIMainPanelMode.BUILD;
            if (Catalog != null && (!catalogMode || Catalog.Mode != mode))
            {
                Catalog.Destroy();
                Catalog = null;
            }
            if (catalogMode && Catalog == null)
            {
                Catalog = new UIDualCatalog(Game, mode, Layout);
                Add(Catalog);
            }
            // options: its buttons in the same place
            var optionsMode = mode == UIMainPanelMode.OPTIONS;
            if (Options != null && !optionsMode)
            {
                Remove(Options);
                Options = null;
            }
            if (optionsMode && Options == null)
            {
                Options = new UIDualOptions(Game, Layout);
                Add(Options);
            }
            LiveGroup.Visible = !catalogMode && !optionsMode;
            //(the catalog's search keyboard covers the mode buttons and the wall views while it shows)
            var typing = Catalog?.KeyboardOpen ?? false;
            foreach (var holder in TabHolders) holder.Visible = !typing;
            foreach (var button in WallButtons) button.Visible = !typing;
            WallDivider.Visible = !typing;
        }

        /// <summary>The second screen leaves the lot: its catalog lets go of what it picked.</summary>
        public override void Removed()
        {
            Catalog?.Destroy();
            Catalog = null;
            if (Current == this) Current = null;
            base.Removed();
        }

        // ---- family

        private class FamilyEntry
        {
            public short ID;
            public VMAvatar Sim;
            public FamilyButton Button;
            public UIContainer Holder;
        }

        private List<VMAvatar> FamilyMembers()
        {
            var family = Game.vm?.TS1State?.CurrentFamily;
            if (family == null) return new List<VMAvatar>();
            return Game.vm.Context.ObjectQueries.Avatars
                .Where(x => family.RuntimeSubset.Contains(x.Object.OBJ.GUID))
                .Cast<VMAvatar>()
                .ToList();
        }

        private void UpdateFamily()
        {
            var members = FamilyMembers();
            var key = string.Join(",", members.Select(x => x.ObjectID));
            if (key != FamilyKey)
            {
                FamilyKey = key;
                foreach (var old in Family) LiveGroup.Remove(old.Holder);
                Family.Clear();
                var pitch = Layout.PortraitPitch(members.Count);
                int i = 0;
                foreach (var sim in members)
                {
                    var id = sim.ObjectID;
                    var btn = new FamilyButton(UIIconCache.GetObject(sim));
                    btn.Name = sim.Name;
                    btn.NameWidth = pitch / DualLayout.PortraitScale - 6;
                    btn.OnButtonClick += (b) => SelectSim(id);
                    //(in a holder: the button animates its own scale)
                    var holder = new UIContainer();
                    holder.ScaleX = holder.ScaleY = DualLayout.PortraitScale;
                    holder.Position = Layout.Portrait(i++, members.Count);
                    holder.Add(btn);
                    LiveGroup.Add(holder);
                    Family.Add(new FamilyEntry { ID = id, Sim = sim, Button = btn, Holder = holder });
                }
            }
            var selected = Game.SelectedAvatar?.ObjectID ?? -1;
            foreach (var entry in Family)
            {
                entry.Button.Outlined = entry.ID == selected;
                // the household at a glance: each Sim's mood, and whether a need is nearly out
                entry.Button.Mood = (entry.Sim.GetMotiveData(VMMotive.Mood) + 100) / 200f;
                var critical = false;
                foreach (var motive in MotiveOrder)
                {
                    if (motive != VMMotive.Room && entry.Sim.GetMotiveData(motive) <= CriticalNeed) critical = true;
                }
                entry.Button.Critical = critical;
            }
        }

        private void SelectSim(short id)
        {
            if (Game.SelectedAvatar?.ObjectID == id) return;
            HITVM.Get().PlaySoundEvent(UISounds.QueueAdd);
            Game.vm.SendCommand(new VMNetChangeControlCmd() { TargetID = id });
        }

        // ---- needs

        private void UpdateMotives()
        {
            var sim = Game.SelectedAvatar;
            for (int i = 0; i < 8; i++)
            {
                Motives[i].Visible = sim != null && Page == 0;
                if (sim != null) Motives[i].MotiveValue = sim.GetMotiveData(MotiveOrder[i]);
            }
        }

        // ---- modes

        private UIMainPanelMode ShownMode()
        {
            var panel = Game.Frontend?.MainPanel;
            if (panel == null) return UIMainPanelMode.LIVE;
            return panel.Mode;
        }

        private void UpdateTabs()
        {
            var mode = ShownMode();
            var buildBuy = Game.vm?.Context?.Architecture?.BuildBuyEnabled ?? false;
            for (int i = 0; i < 4; i++)
            {
                var tabMode = TabModes[i];
                if (tabMode == UIMainPanelMode.BUY || tabMode == UIMainPanelMode.BUILD) Tabs[i].Disabled = !buildBuy;
                // the current mode is lit
                Tabs[i].Brightness = (tabMode == mode) ? 1f : 0.5f;
            }
        }

        private void ModeClicked(UIMainPanelMode mode)
        {
            var frontend = Game.Frontend;
            var panel = frontend?.MainPanel;
            if (panel == null || panel.ShowingSelect) return;
            if ((mode == UIMainPanelMode.BUY || mode == UIMainPanelMode.BUILD) && !Game.vm.Context.Architecture.BuildBuyEnabled) return;

            if (mode == UIMainPanelMode.LIVE && panel.Mode == UIMainPanelMode.LIVE)
            {
                // already live: back to the needs page (the Sim's panels are all here)
                if (panel.PanelActive) panel.Close();
                ShowPage(0);
                return;
            }
            if (panel.PanelActive && panel.Mode == mode)
            {
                // the lit one again: close it, back to Live
                panel.Close();
                if (mode != UIMainPanelMode.LIVE) panel.SetMode(UIMainPanelMode.LIVE);
            }
            else if (mode == UIMainPanelMode.LIVE && panel.Mode != UIMainPanelMode.LIVE)
            {
                // Live from buy, build or options: back to live mode, the main screen showing just the lot
                panel.SetMode(UIMainPanelMode.LIVE);
                if (panel.PanelActive) panel.Close();
            }
            else
            {
                // buy, build and options: what they show is on this screen (the catalog, or Options' buttons), so the
                // main screen's panel stays closed. The lit one again goes back to live mode.
                var back = panel.Mode == mode;
                if (panel.PanelActive) panel.Close();
                panel.SetMode(back ? UIMainPanelMode.LIVE : mode);
            }
            frontend.ModeSwitcher?.EndSwitch(panel.Mode);
        }

        /// <summary>
        /// The actions, as one stop for the pad: left and right move along them (and on past the ends), A cancels the one
        /// the queue's ring is on. The queue shows the focus itself.
        /// </summary>
        private class QueuePadTarget : UIElement, IPadNavigable, IPadOwnFocus
        {
            private readonly UIInteractionQueue Queue;
            private readonly Rectangle Bounds;

            public QueuePadTarget(UIInteractionQueue queue, Rectangle bounds)
            {
                Queue = queue;
                Bounds = bounds;
            }

            public bool PadFocusable => Queue.Visible && Queue.HasPadItems;
            public Rectangle PadBounds => Bounds;
            public bool PadShowsFocus => Queue.HasPadFocus;

            public bool PadMove(PadDirection direction)
            {
                if (direction == PadDirection.Left) return Queue.MovePadFocus(-1);
                if (direction == PadDirection.Right) return Queue.MovePadFocus(1);
                return false;
            }

            public void PadActivate()
            {
                Queue.CancelPadFocused();
            }

            public override void Draw(UISpriteBatch batch) { }
        }

        /// <summary>
        /// A Sim's portrait in the family row (the main screen's Sim picker's, with its ring for the one you control),
        /// and under it the Sim's mood as an arc: a short piece of the same ring, filled from the left and coloured as
        /// the needs' bars are (greener the better, on red). A mark at its corner shows when one of the Sim's needs
        /// is nearly out.
        /// </summary>
        private class FamilyButton : UIAvatarSelectButton
        {
            /// <summary>0 (miserable) to 1.</summary>
            public float Mood = 0.5f;
            public bool Critical;
            /// <summary>The room the name has, in the button's own units.</summary>
            public float NameWidth = 100;

            // the arc: the ring's lowest quarter, drawn larger so it sits outside the ring round the Sim you control
            private const int ArcTop = 70;      //of the ring's 94 rows
            private const int ArcInset = 6;     //where the ring's edge is on that row, from either side
            private const float ArcScale = 1.17f;

            public FamilyButton(Microsoft.Xna.Framework.Graphics.Texture2D icon) : base(icon) { }

            public override void Draw(UISpriteBatch batch)
            {
                if (!Visible) return;
                DrawLocalTexture(batch, Texture, null, new Vector2(Texture.Width, Texture.Height) / -2, Vector2.One, new Color(104, 164, 184, 255));
                if (Icon != null) DrawLocalTexture(batch, Icon, new Vector2(Icon.Width, Icon.Height) / -2);
                if (Outlined) DrawLocalTexture(batch, Outline, null, new Vector2(Outline.Width, Outline.Height) / -2, Vector2.One, UIStyle.Current.ActiveSelection);

                var mood = MathHelper.Clamp(Mood, 0, 1);
                var arcAt = new Vector2(-Outline.Width / 2f, ArcTop - Outline.Height / 2f) * ArcScale;
                var rows = Outline.Height - ArcTop;
                DrawLocalTexture(batch, Outline, new Rectangle(0, ArcTop, Outline.Width, rows), arcAt, new Vector2(ArcScale), UIValueBar.BackColor(mood));
                var filled = (int)Math.Round((Outline.Width - ArcInset * 2) * mood);
                if (filled > 0)
                    DrawLocalTexture(batch, Outline, new Rectangle(0, ArcTop, ArcInset + filled, rows), arcAt, new Vector2(ArcScale), UIValueBar.FillColor(mood));

                if (Name != null)
                {
                    Style.Size = 10;
                    var size = Style.MeasureString(Name);
                    //(larger than the main screen's, which isn't drawn at three quarters)
                    Style.Size = (int)Math.Min(18, Math.Max(12, (NameWidth / Math.Max(1, size.X)) * 10));
                    var shown = Style.TruncateToWidth(Name, (int)NameWidth);
                    DrawLocalString(batch, shown, new Vector2(0, Outline.Height / 2f * ArcScale + 12), Style, new Rectangle(0, 0, 1, 1), TextAlignment.Center | TextAlignment.Middle);
                }

                if (Critical)
                {
                    //(the portrait's own disc, small, in the colour of money going out)
                    const float mark = 0.42f;
                    var at = new Vector2(Texture.Width * 0.36f, Texture.Height * -0.36f);
                    DrawLocalTexture(batch, Texture, null, at - new Vector2(Texture.Width, Texture.Height) * mark / 2, new Vector2(mark), UIStyle.Current.NegMoney);
                    Style.Size = 19;
                    DrawLocalString(batch, "!", at, Style, new Rectangle(0, 0, 1, 1), TextAlignment.Center | TextAlignment.Middle);
                }
            }
        }

        /// <summary>A mode button that's dimmed unless it's the current mode (the UI's opacity doesn't reach these).</summary>
        private class TabButton : UIElasticButton
        {
            public float Brightness = 1f;

            public TabButton(Microsoft.Xna.Framework.Graphics.Texture2D tex) : base(tex) { }

            public override void Draw(UISpriteBatch batch)
            {
                if (!Visible) return;
                DrawLocalTexture(batch, Texture, null, new Vector2(Texture.Width, Texture.Height) / -2, Vector2.One,
                    Color.White * (Disabled ? 0.3f : Brightness));
            }
        }
    }
}
