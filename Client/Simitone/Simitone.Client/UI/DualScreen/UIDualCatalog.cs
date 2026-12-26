using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Model;
using FSO.Client.UI.Panels.LotControls;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using FSO.Content;
using FSO.HIT;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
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
    /// Buy or build mode's catalog on the second screen, for touch:
    /// - the mode's categories along the top (buy: seating, surfaces, ...; build: walls, floors and roofs; outdoors;
    ///   doors, windows and more), the open one lit;
    /// - under them the game's own catalog panel (<see cref="UIBuyBrowsePanel"/>): first the category's subcategories,
    ///   then its items, here in two rows (a little smaller). Picking an item works as from the main screen's catalog:
    ///   the object (or the build tool) is in hand, to place on the lot on the main screen;
    /// - the picked item's name and price, and a button back to the subcategories; under them, while it's in hand,
    ///   its description and what it does for the Sims' needs. (The main screen's info panel, which shows these on
    ///   one screen, sits over the middle of the lot, where the item is placed: with two screens it stays hidden.)
    /// - with an object picked up off the lot: its name, what it sells for, and Sell and Put back (the main screen's
    ///   panel for this stays hidden too). Anything in hand can be put back from here, and turned: the main screen's
    ///   two touch buttons for that are beside Put back, so a thumb here turns it while the other places it.
    /// - with a build tool out: Put away, and the tool's two switches (for walls, floors and wallpaper: a whole room,
    ///   and erase). They're the pad's held X and Y and a keyboard's Shift and Ctrl, but stay on once tapped
    ///   (<see cref="UILotControl.LatchedModifiers"/>), so no button has to be held while the lot is worked on.
    /// - search: the magnifier after the categories searches every item for the mode (the game's own search, which
    ///   shows each result's category). The search box takes the categories' place, and a keyboard on this screen
    ///   (<see cref="UIDualKeyboard"/>) takes the place of the item info and the mode buttons while typing: the
    ///   second screen's window can't take the keyboard focus, so the main screen's keyboards can't type here. The
    ///   results show as you type; picking one closes the keyboard, and Close (or another category) ends the search.
    /// The controller uses it too: LT moves the pad between the lot and this catalog (its focus is outlined here), RT
    /// opens the next category, Y searches, and the highlighted item's name and price show under the items.
    /// </summary>
    public class UIDualCatalog : UIContainer
    {
        public readonly UIMainPanelMode Mode;
        private readonly TS1GameScreen Game;
        private readonly DualLayout Layout;
        private readonly float W;
        private readonly float Top;
        private readonly List<(int id, UICatButton button)> Categories = new List<(int, UICatButton)>();
        private int Category = -1;
        public UIBuyBrowsePanel Browse { get; private set; }
        /// <summary>The catalog on the second screen, while there is one.</summary>
        public static UIDualCatalog Current { get; private set; }
        /// <summary>The controller's focus in this catalog (run by the lot's pad helper, drawn here).</summary>
        public static readonly UIFocusNavigator Navigator = new UIFocusNavigator();
        /// <summary>Whether the pad is the device in use (set with the navigator), so its focus shows.</summary>
        public static bool PadShown;
        private float Time;
        private UILabel ItemLabel;
        private UILabel DescLabel;
        private UILabel AdLabel;
        private string DescFor; //the description DescLabel was laid out for
        private UIBigButton BackButton;
        private UIBigButton PutBackButton;
        private UIBigButton SellButton;
        private UIBigButton PutAwayButton;
        private UITwoStateButton TurnLeftButton, TurnRightButton;
        /// <summary>The build tool's switches: its Shift form (a whole room, for most), then its Ctrl form (erase).</summary>
        private readonly UIDualSwitch[] Switches = new UIDualSwitch[2];
        private static readonly UILotControlModifiers[] SwitchFlags = { UILotControlModifiers.SHIFT, UILotControlModifiers.CTRL };
        private readonly string[] SwitchNames = new string[2];
        private UICustomLotControl LastTool;
        /// <summary>The room the buttons left of Back, Put back and Sell take from the text (turning, or the switches).</summary>
        private float SideWidth;
        /// <summary>How far down the catalog may reach (the mode buttons are below).</summary>
        private readonly float Bottom;
        /// <summary>The whole screen's width: the keyboard has it all (the catalog stops at the floor and walls).</summary>
        private readonly float ScreenW;
        private const int Rows = DualLayout.CatalogRows;
        /// <summary>The buttons beside the item's name (Back, Put back, Sell, Close): the game's big button at this scale.</summary>
        private const float ButtonScale = 0.6f;
        private const int ButtonWidth = DualLayout.CardButtonWidth, ButtonHeight = DualLayout.MinTouch;
        /// <summary>What the buttons beside the text leave it.</summary>
        private float TextWidth => W - 15 - 10 - ButtonWidth - 12 - SideWidth;
        private const float BrowseScale = DualLayout.CatalogItemScale; //the items' size, to leave room for the description
        private const int DescLines = 4;

        // ---- search
        private readonly float ScreenH;
        private UICatButton SearchButton;
        private SearchBox SearchBar;
        private UIBigButton CloseSearchButton;
        private UIDualKeyboard Keyboard;
        private const int MaxSearch = 40;
        /// <summary>The search box shows in place of the categories.</summary>
        public bool Searching { get; private set; }
        /// <summary>The keyboard shows in place of the item info and the mode buttons.</summary>
        public bool KeyboardOpen { get; private set; }
        public string SearchText { get; private set; } = "";
        private float ListOpacityBefore = 1f; //the items' opacity before a search (hidden on the subcategory page)
        private object LastSelection; //what was in hand, to notice something new being picked

        /// <param name="layout">
        /// The second screen's layout: the catalog has everything between the header and the modes, left of the floor
        /// and walls (<see cref="DualLayout.Catalog"/>); its keyboard reaches down over the modes.
        /// </param>
        public UIDualCatalog(TS1GameScreen game, UIMainPanelMode mode, DualLayout layout)
        {
            Game = game;
            Mode = mode;
            Layout = layout;
            W = layout.Catalog.Width;
            Top = layout.MiddleTop;
            Bottom = layout.MiddleBottom - 4;
            ScreenH = layout.H;
            ScreenW = layout.W;
            var panel = game.Frontend.MainPanel;
            var cats = (mode == UIMainPanelMode.BUILD) ? panel.BuildCategories : panel.BuyCategories;

            // a panel behind the picked item's name, description and buttons
            Add(new UIDualBand(layout.ItemCard, 0.8f));

            // categories: one row, spread over the width, with the search button last. Their rings (75 across) are
            // drawn smaller when there are too many to fit at full size; each has its whole share of the row to be
            // tapped in.
            var spacing = W / (cats.Count + 1);
            var catScale = Math.Max(0.5f, Math.Min(1f, (spacing - 2) / 75f));
            for (int i = 0; i <= cats.Count; i++)
            {
                var cat = (i < cats.Count) ? cats[i] : null;
                var button = new UICatButton((cat != null) ? Content.Get().CustomUI.Get(cat.IconName).Get(GameFacade.GraphicsDevice) : MagnifierIcon());
                button.ScaleX = button.ScaleY = catScale;
                button.Position = new Vector2(spacing * (i + 0.5f) - 65 * catScale / 2f, Top + 5 + 5 * catScale);
                var touchHeight = Math.Max(DualLayout.MinTouch, 75 * catScale);
                button.InflateHitbox((int)((spacing / catScale - 65) / 2), (int)((touchHeight / catScale - 65) / 2));
                Add(button);
                if (cat != null)
                {
                    button.Tooltip = cat.Name;
                    var id = cat.ID;
                    button.OnButtonClick += (b) => SelectCategory(id);
                    Categories.Add((id, button));
                }
                else
                {
                    button.Tooltip = DualText.Search;
                    button.OnButtonClick += (b) => OpenSearch();
                    SearchButton = button;
                }
            }

            // the search box, in the categories' place while searching
            SearchBar = new SearchBox(this, W - 15 - 10 - ButtonWidth - 12, 48);
            SearchBar.Position = new Vector2(15, Top + 15);
            SearchBar.Visible = false;
            Add(SearchBar);
            CloseSearchButton = SmallButton(DualText.Close, new Vector2(W - 12 - ButtonWidth, Top + 9));
            CloseSearchButton.OnButtonClick += (b) => ExitSearch();

            ItemLabel = new UILabel();
            ItemLabel.CaptionStyle = ItemLabel.CaptionStyle.Clone();
            ItemLabel.CaptionStyle.Size = 15;
            ItemLabel.CaptionStyle.Color = UIStyle.Current.Text;
            ItemLabel.Alignment = TextAlignment.Left | TextAlignment.Middle;
            ItemLabel.Position = new Vector2(15, RowsBottom + 2);
            ItemLabel.Size = new Vector2(TextWidth, 24);
            Add(ItemLabel);

            DescLabel = new UILabel();
            DescLabel.CaptionStyle = DescLabel.CaptionStyle.Clone();
            DescLabel.CaptionStyle.Size = 12;
            DescLabel.CaptionStyle.Color = UIStyle.Current.Text * 0.85f;
            DescLabel.Alignment = TextAlignment.Left | TextAlignment.Top;
            DescLabel.Wrapped = true;
            DescLabel.MaxLines = DescLines;
            DescLabel.Position = new Vector2(15, RowsBottom + 28);
            DescLabel.Size = new Vector2(TextWidth, DescLines * 16);
            Add(DescLabel);

            AdLabel = new UILabel();
            AdLabel.CaptionStyle = AdLabel.CaptionStyle.Clone();
            AdLabel.CaptionStyle.Size = 12;
            AdLabel.CaptionStyle.Color = UIStyle.Current.SecondaryText;
            AdLabel.Alignment = TextAlignment.Left | TextAlignment.Top;
            AdLabel.Position = new Vector2(15, RowsBottom + 28);
            AdLabel.Size = new Vector2(TextWidth, 16);
            Add(AdLabel);

            var first = new Vector2(layout.CardButton(0).X, layout.CardButton(0).Y);
            var second = new Vector2(layout.CardButton(1).X, layout.CardButton(1).Y);
            BackButton = SmallButton(DualText.Back, first);
            BackButton.OnButtonClick += (b) => Browse?.Reset(); //items -> the category's subcategories

            // what's in hand: put it back (as B does), or sell an object picked up off the lot (as Y does)
            PutBackButton = SmallButton(DualText.PutBack, first);
            PutBackButton.OnButtonClick += (b) => Game.LotControl?.ObjectHolder?.Cancel();
            SellButton = SmallButton(DualText.Sell, second);
            SellButton.OnButtonClick += (b) => Game.LotControl?.ObjectHolder?.SellBack(null);
            // and turn it (as LB and RB do): the main screen's touch buttons for it, here beside Put back
            TurnLeftButton = TurnButton("touch_rotccw.png", layout.CardTurn(0), -2, DualText.TurnLeft);
            TurnRightButton = TurnButton("touch_rotcw.png", layout.CardTurn(1), 2, DualText.TurnRight);

            // a build tool: put it away (as B does), and its two switches (the pad's held X and Y), which stay on
            PutAwayButton = SmallButton(DualText.PutAway, second);
            PutAwayButton.OnButtonClick += (b) => Game.LotControl?.ReleaseCustomControl();
            for (int i = 0; i < Switches.Length; i++)
            {
                var flag = SwitchFlags[i];
                var toggle = new UIDualSwitch("", layout.CardSwitch(i), 18);
                toggle.OnButtonClick += (b) =>
                {
                    var control = Game.LotControl;
                    if (control?.CustomControl != null) control.SetLatchedModifiers(control.LatchedModifiers ^ flag);
                };
                toggle.Visible = false;
                Add(toggle);
                Switches[i] = toggle;
            }

            // the keyboard, over the item info, the mode buttons and the wall views (last, so it draws on top and gets
            // the touches), the whole screen wide so its keys are as wide as they can be
            var keysTop = RowsBottom + 4;
            Keyboard = new UIDualKeyboard(ScreenW, ScreenH - keysTop - 4);
            Keyboard.Position = new Vector2(0, keysTop);
            Keyboard.OnKey = KeyPressed;
            Keyboard.HasText = () => SearchText.Length > 0;
            Keyboard.Visible = false;
            Add(Keyboard);

            if (cats.Count > 0) SelectCategory(cats[0].ID);
            Current = this;
        }

        /// <summary>One of the game's big buttons at the size the second screen has room for: 132 by 60.</summary>
        private UIBigButton SmallButton(string caption, Vector2 position)
        {
            var button = new UIBigButton(false);
            button.Caption = caption;
            button.Width = ButtonWidth / ButtonScale;
            button.ScaleX = button.ScaleY = ButtonScale;
            button.Position = position;
            button.Visible = false;
            Add(button);
            return button;
        }

        /// <summary>One of the main screen's round touch buttons for turning what's in hand, at the size of its place.</summary>
        private UITwoStateButton TurnButton(string image, Rectangle area, int notches, string tooltip)
        {
            var button = new UITwoStateButton(Content.Get().CustomUI.Get(image).Get(GameFacade.GraphicsDevice));
            button.ScaleX = button.ScaleY = area.Height / 75f; //(they're 75 across)
            button.Position = new Vector2(area.X, area.Y);
            button.Tooltip = tooltip;
            button.OnButtonClick += (b) =>
            {
                var holder = Game.LotControl?.ObjectHolder;
                if (holder?.Holding != null) holder.RotateObject(notches);
            };
            button.Visible = false;
            Add(button);
            return button;
        }

        /// <summary>
        /// What a build tool's two switches do, by the tool: its Shift form, then its Ctrl form (null for one it
        /// hasn't got). Floors and wallpaper fill a whole room, and erase; the others have their own. (The pad's
        /// hints on the game's screen name its two held buttons from this too.)
        /// </summary>
        internal static void NameSwitches(UICustomLotControl tool, string[] names)
        {
            names[0] = names[1] = null;
            if (tool == null || tool is UIRoofer) return;
            if (tool is UIWallPlacer)
            {
                names[0] = DualText.Room;
                names[1] = DualText.Erase;
            }
            else if (tool is UITerrainRaiser)
            {
                names[0] = DualText.FineSteps;
                names[1] = DualText.Smooth;
            }
            else if (tool is UITerrainFlatten) names[1] = DualText.Smooth;
            else if (tool is UIFloorPainter floor && !floor.FillsRooms) names[1] = DualText.Erase; //(water and pools)
            else if (tool is UIGrassPaint)
            {
                names[0] = DualText.Gentle;
                names[1] = DualText.BareEarth;
            }
            else
            {
                //(floors and wallpaper; and, as the pad's hints have it, any other tool)
                names[0] = DualText.WholeRoom;
                names[1] = DualText.Erase;
            }
        }

        /// <summary>Opens the category after the open one (the pad's RT), wrapping round.</summary>
        public void NextCategory()
        {
            if (Categories.Count == 0) return;
            var index = Categories.FindIndex(x => x.id == Category);
            SelectCategory(Categories[(index + 1) % Categories.Count].id);
        }

        /// <summary>Whether the pad is moving over this catalog, and its focus is to be shown.</summary>
        private bool PadFocusShown => PadShown && Browse != null && Navigator.Scope == Browse && Navigator.Focused != null;

        private float BrowseTop => Layout.CatalogItemsTop;
        private float RowsBottom => Layout.CatalogItemsBottom;

        public void SelectCategory(int id)
        {
            if (Searching) ExitSearch(); //(a category ends a search)
            if (id == Category && Browse != null) return;
            Category = id;
            foreach (var (catId, button) in Categories) button.Selected = catId == id;
            //(as the main panel does: the old catalog panel lets go of whatever it had picked)
            Browse?.Kill();
            var lotType = (Mode == UIMainPanelMode.BUILD) ? UICatalogMode.Build : Game.Frontend.MainPanel.GetLotType(false);
            Browse = new UIBuyBrowsePanel(Game, (sbyte)id, lotType);
            Browse.Position = new Vector2(0, BrowseTop);
            Browse.ScaleX = Browse.ScaleY = BrowseScale;
            if (Keyboard != null) AddBefore(Browse, Keyboard);
            else Add(Browse);
            Browse.SetHost(W / BrowseScale, Rows);
        }

        // ---- search

        /// <summary>Shows the search box and the keyboard (again, for a search already showing).</summary>
        public void OpenSearch()
        {
            if (Browse == null) return;
            Searching = true;
            KeyboardOpen = true;
            Keyboard.Layout.Reset();
            Keyboard.Shift = false;
        }

        /// <summary>Puts the keyboard away, keeping the results; with nothing typed, that ends the search.</summary>
        public void CloseKeyboard()
        {
            KeyboardOpen = false;
            if (SearchText.Trim().Length == 0) ExitSearch();
        }

        /// <summary>Back to the categories, and the items (or subcategories) showing before the search.</summary>
        public void ExitSearch()
        {
            SetSearchText("");
            Searching = false;
            KeyboardOpen = false;
        }

        /// <summary>The pad's controls on the keyboard, while it shows.</summary>
        public void PadKeyboardUpdate(UpdateState state)
        {
            Keyboard.PadUpdate(state);
        }

        private void KeyPressed(PadKey key)
        {
            switch (key.Action)
            {
                case PadKeyAction.Backspace:
                    if (SearchText.Length > 0) SetSearchText(SearchText.Substring(0, SearchText.Length - 1));
                    break;
                case PadKeyAction.Done:
                    CloseKeyboard();
                    break;
                default:
                    var typed = key.Type(Keyboard.Shift);
                    if (typed != null && SearchText.Length < MaxSearch) SetSearchText(SearchText + typed);
                    break;
            }
        }

        /// <summary>Searches as the text changes: the whole catalog for this mode, by name (the game's own search).</summary>
        private void SetSearchText(string text)
        {
            SearchText = text;
            var browse = Browse;
            if (browse == null) return;
            var term = text.Trim();
            if (term.Length == 0)
            {
                if (browse.Searching)
                {
                    browse.ApplyNameFilter("");
                    browse.CatContainer.Opacity = ListOpacityBefore;
                }
                return;
            }
            //(from the subcategory page the item list is hidden: it shows for the results)
            if (!browse.Searching) ListOpacityBefore = browse.CatContainer.Opacity;
            browse.ApplyNameFilter(term);
            browse.CatContainer.Opacity = 1f;
        }

        /// <summary>A magnifier the size of a category icon, white to be tinted like them.</summary>
        private static Texture2D MagnifierIcon()
        {
            if (Magnifier != null && !Magnifier.IsDisposed) return Magnifier;
            const int size = 65;
            var data = new Color[size * size];
            Func<float, float, float, float, float> dist = (x, y, cx, cy) => (float)Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f, py = y + 0.5f;
                    var lens = Math.Abs(dist(px, py, 28f, 28f) - 12.5f) - 2.6f;
                    //the handle: distance to the segment from (37,37) to (49,49)
                    var t = MathHelper.Clamp(((px - 37f) + (py - 37f)) / 24f, 0, 1);
                    var handle = dist(px, py, 37f + 12f * t, 37f + 12f * t) - 3.6f;
                    var coverage = MathHelper.Clamp(0.5f - Math.Min(lens, handle), 0, 1);
                    data[y * size + x] = Color.White * coverage; //premultiplied
                }
            }
            Magnifier = new Texture2D(GameFacade.GraphicsDevice, size, size);
            Magnifier.SetData(data);
            return Magnifier;
        }
        private static Texture2D Magnifier;

        /// <summary>
        /// The search box: what's been typed (with a caret while the keyboard shows), a magnifier, and a clear mark.
        /// Tapping it brings the keyboard back; tapping the clear mark empties it.
        /// </summary>
        private class SearchBox : UIElement
        {
            private readonly UIDualCatalog Owner;
            private readonly float BoxW, BoxH;
            private float Time;

            public SearchBox(UIDualCatalog owner, float width, float height)
            {
                Owner = owner;
                BoxW = width;
                BoxH = height;
                //(the box is slimmer than a fingertip: its touch area isn't, nor is its clear mark's)
                var extra = Math.Max(0, (DualLayout.MinTouch - (int)height) / 2);
                ListenForMouse(new Rectangle(0, -extra, (int)width, (int)height + extra * 2), (type, state) =>
                {
                    if (type != UIMouseEventType.MouseUp) return;
                    var at = GetMousePosition(state.MouseState);
                    if (at.X > BoxW - DualLayout.MinTouch && Owner.SearchText.Length > 0) Owner.SetSearchText("");
                    if (!Owner.KeyboardOpen) Owner.OpenSearch();
                    HITVM.Get()?.PlaySoundEvent(UISounds.Click);
                });
            }

            public override void Update(UpdateState state)
            {
                base.Update(state);
                Time += (float)state.Time.ElapsedGameTime.TotalSeconds;
            }

            public override void Draw(UISpriteBatch batch)
            {
                if (!Visible) return;
                var gd = GameFacade.GraphicsDevice;
                UISearchArt.Ensure();
                var box = new Rectangle(0, 0, (int)BoxW, (int)BoxH);
                PadDraw.NineSlice(this, batch, PadGraphics.GetRounded(gd), PadGraphics.RoundedCorner, box,
                    Owner.KeyboardOpen ? PadDraw.Accent : new Color(222, 230, 242));
                var inner = box;
                inner.Inflate(-2, -2);
                if (Owner.KeyboardOpen) PadDraw.NineSlice(this, batch, PadGraphics.GetRounded(gd), PadGraphics.RoundedCorner, inner, new Color(222, 230, 242));
                var icon = 1.25f;
                DrawLocalTexture(batch, UISearchArt.Magnifier, null, new Vector2(12, (BoxH - 16 * icon) / 2), new Vector2(icon), PadDraw.Ink * 0.6f);

                var style = TextStyle.DefaultLabel.Clone();
                style.Size = 16;
                var room = BoxW - 44 - 40;
                string shown;
                if (Owner.SearchText.Length == 0)
                {
                    style.Color = PadDraw.Ink * 0.45f;
                    shown = Owner.KeyboardOpen ? "" : DualText.SearchPrompt;
                }
                else
                {
                    style.Color = PadDraw.Ink;
                    shown = Owner.SearchText;
                    //the end of a long search, where the typing is
                    while (shown.Length > 1 && style.MeasureString("\u2026" + shown).X > room) shown = shown.Substring(1);
                    if (shown != Owner.SearchText) shown = "\u2026" + shown;
                }
                if (Owner.KeyboardOpen && ((int)(Time * 2) % 2 == 0)) shown += "_";
                DrawLocalString(batch, shown, Vector2.Zero, style, new Rectangle(44, 0, (int)room, (int)BoxH), TextAlignment.Left | TextAlignment.Middle);
                if (Owner.SearchText.Length > 0)
                    DrawLocalTexture(batch, UISearchArt.Clear, null, new Vector2(BoxW - 30, (BoxH - 16 * icon) / 2), new Vector2(icon), PadDraw.Ink * 0.6f);
            }
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            // the picked item: name and price
            Time += (float)state.Time.ElapsedGameTime.TotalSeconds;
            string text = "";
            var browse = Browse;
            var holding = Game.LotControl?.ObjectHolder?.Holding;
            UpdateSearch(browse, holding);
            //the items show (or a search's results, from the subcategory page too)
            var listShown = browse != null && (!browse.ChoosingSub || browse.Searching);
            //the pad's highlight (it browses without picking), else the picked item
            var index = (browse != null && PadFocusShown && Navigator.Focused == browse.CatContainer)
                ? browse.CatContainer.PadHighlightIndex : -1;
            if (index < 0 && browse != null) index = browse.ItemID;
            if (listShown && index >= 0 && browse.FilterCategory != null)
            {
                var item = browse.FilterCategory.ElementAtOrDefault(index);
                if (item != null) text = item.ToString() + ((item.CalcPrice > 0) ? "   §" + item.CalcPrice.ToString("##,#0") : "");
            }
            else if (browse != null && browse.Searching)
            {
                var found = browse.FilterCategory?.Count() ?? 0;
                text = (found == 0) ? "" : (found == 1) ? DualText.OneFound : DualText.ManyFound(found); //(none: the list says so)
            }
            else if (browse != null && browse.ChoosingSub) text = DualText.ChooseKind;
            string desc = null, ads = null;
            if (holding != null && holding.IsBought)
            {
                // an object picked up off the lot: its name (as the main screen's pickup panel has it) and its value
                var name = Game.LotControl.PickupPanel?.TitleLabel?.Caption;
                text = string.IsNullOrEmpty(name) ? (holding.RealEnt?.ToString() ?? "") : name;
                var value = holding.RealEnt?.MultitileGroup?.Price ?? holding.Group?.Price ?? 0;
                if (!holding.CanDelete) desc = DualText.CantSell;
                else if (value > 0) desc = DualText.SellFor("§" + value.ToString("##,#0"));
                else desc = DualText.ThrowAway;
                ads = "";
            }
            //(the keyboard covers these while it shows)
            var info = !KeyboardOpen;
            // a build tool: its switches, named for it and off to start with (and off again once it's put away)
            var control = Game.LotControl;
            var tool = (holding == null) ? control?.CustomControl : null;
            if (tool != LastTool)
            {
                LastTool = tool;
                control?.SetLatchedModifiers(0);
                NameSwitches(tool, SwitchNames);
                for (int i = 0; i < Switches.Length; i++) Switches[i].Caption = SwitchNames[i] ?? "";
            }
            var latched = control?.LatchedModifiers ?? 0;
            var switches = false;
            for (int i = 0; i < Switches.Length; i++)
            {
                Switches[i].Visible = info && tool != null && SwitchNames[i] != null;
                Switches[i].On = latched.IsSet(SwitchFlags[i]);
                switches |= SwitchNames[i] != null;
            }
            PutAwayButton.Visible = info && tool != null;
            TurnLeftButton.Visible = TurnRightButton.Visible = info && holding != null;
            // the text gives up the room those take
            var side = (holding != null) ? Layout.CardButton(0).X - Layout.CardTurn(0).X
                : (tool != null && switches) ? Layout.CardButton(0).X - Layout.CardSwitch(0).X : 0;
            if (side != SideWidth)
            {
                SideWidth = side;
                ItemLabel.Size = new Vector2(TextWidth, 24);
                AdLabel.Size = new Vector2(TextWidth, 16);
            }

            if (ItemLabel.Caption != text) ItemLabel.Caption = text;
            ItemLabel.Visible = DescLabel.Visible = AdLabel.Visible = info;
            BackButton.Visible = info && holding == null && browse != null && !browse.ChoosingSub && !Searching;
            PutBackButton.Visible = info && holding != null;
            SellButton.Visible = info && holding != null && holding.IsBought;
            SellButton.Disabled = !(holding?.CanDelete ?? false);
            if (desc != null) ShowDescription(desc, ads);
            else UpdateDescription(listShown && index >= 0 && index == browse.ItemID);
        }

        /// <summary>The search's part of each update: what shows, and the keyboard going once something is picked.</summary>
        private void UpdateSearch(UIBuyBrowsePanel browse, UIObjectSelection holding)
        {
            var selection = (object)holding?.Group ?? Game.LotControl?.CustomControl;
            if (selection != null && selection != LastSelection && KeyboardOpen) KeyboardOpen = false; //picked: place it
            LastSelection = selection;
            if (Searching && browse != null && browse.Searching && browse.CatContainer.Opacity < 1f)
                browse.CatContainer.Opacity = 1f; //(a fade back to the subcategories may still be running)

            foreach (var (_, button) in Categories) button.Visible = !Searching;
            SearchButton.Visible = !Searching;
            SearchBar.Visible = CloseSearchButton.Visible = Searching;
            Keyboard.Visible = KeyboardOpen;
            Keyboard.ShowFocus = KeyboardOpen && PadShown;
        }

        /// <summary>
        /// The description and needs of the item in hand, from the main screen's info panel (which fills them in when
        /// an item is picked), shown while the label names that item.
        /// </summary>
        private void UpdateDescription(bool showingPicked)
        {
            var query = Game.LotControl?.QueryPanel;
            var show = showingPicked && query != null && query.Active && query.Mode == 1;
            ShowDescription(show ? (query.Body.Caption ?? "") : "", show ? (query.Ad.Caption ?? "") : "");
        }

        /// <summary>
        /// The description, with as many lines as fit above the mode buttons (the rest cut short), and the needs line
        /// straight under it.
        /// </summary>
        private void ShowDescription(string desc, string ads)
        {
            var key = desc + "\u0001" + ads + "\u0001" + TextWidth;
            if (key == DescFor) return;
            DescFor = key;
            var lineHeight = System.Math.Max(1, DescLabel.CaptionStyle.LineHeight);
            var descTop = RowsBottom + 28;
            var room = Bottom - descTop - ((ads.Length > 0) ? lineHeight + 2 : 0);
            DescLabel.MaxLines = System.Math.Max(1, System.Math.Min(DescLines, (int)(room / lineHeight)));
            DescLabel.Size = new Vector2(TextWidth, DescLabel.MaxLines * lineHeight);
            DescLabel.Caption = "";
            DescLabel.Caption = desc; //(wrapped again for the new line limit)
            AdLabel.Caption = ads;
            var lines = (desc.Length > 0) ? System.Math.Min(DescLabel.MaxLines, System.Math.Max(1, DescLabel.NumLines)) : 0;
            AdLabel.Y = descTop + lines * lineHeight + 2;
        }

        public override void Draw(UISpriteBatch batch)
        {
            base.Draw(batch);
            if (!Visible || KeyboardOpen || !PadFocusShown || !Navigator.Focused.WillDraw()) return;
            //the pad's focus: Simitone's mint frame, as on the main screen (its scale is this screen's)
            UISecondScreen.DrawPadOutline(batch, UISecondScreen.FocusRect(Navigator.Focused), Time);
        }

        /// <summary>Lets go of the catalog (and whatever it had picked), as leaving buy or build mode does.</summary>
        public void Destroy()
        {
            Browse?.Kill();
            Browse = null;
            Game.LotControl?.SetLatchedModifiers(0);
            if (Current == this) Current = null;
            Navigator.Clear();
            Parent?.Remove(this);
        }
    }
}
