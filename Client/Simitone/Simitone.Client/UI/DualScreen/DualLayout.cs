using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Simitone.Client.UI.DualScreen
{
    /// <summary>
    /// Where a lot's controls sit on the second screen, in its UI units (the screen's short side is about 560 of them:
    /// see <see cref="UISecondScreen"/>). Nothing here moves while the game is played: every control has one place,
    /// so a thumb finds it without a look.
    /// <code>
    /// +----------------------------------------------------+
    /// | money                       clock and the 4 speeds |  Header
    /// +------+--------------------------------------+------+
    /// | page |  the family                          | floor|
    /// | page |  +--------------------------------+  | up   |
    /// | page |  | the page's title               |  | down |
    /// | page |  | the page                       |  | wall |
    /// | page |  +--------------------------------+  | wall |
    /// |      |  the Sim's actions                   | wall |
    /// |      |                                      | wall |
    /// +------+--------------------------------------+------+
    /// |   Live        Buy         Build       Options      |  Footer
    /// +----------------------------------------------------+
    /// </code>
    /// In buy and build mode the catalog takes the left column and the middle; the floor and walls stay. In options
    /// mode one panel takes them: Options' buttons, or the list of the controller's buttons.
    /// Pure geometry, kept free of game state so it can be checked on its own (as <c>PadMath</c> is).
    /// </summary>
    public class DualLayout
    {
        /// <summary>
        /// The smallest side of anything tapped, in UI units: 7 mm on the densest screen this runs on (the AYN Thor's
        /// 3.92 inch, 1240 x 1080 bottom screen: 0.117 mm to the unit), and more on any other.
        /// </summary>
        public const int MinTouch = 60;

        public const int HeaderHeight = 66;
        public const int FooterHeight = 84;
        public const int RailWidth = 64;
        /// <summary>The gap between the columns and what's in the middle.</summary>
        public const int Gutter = 8;

        // the clock (UIClockPanel, with its speed buttons always out)
        public const int ClockHeight = 50;
        public const int SpeedPitch = MinTouch;
        /// <summary>The clock's width with its four speed buttons out at <see cref="SpeedPitch"/>.</summary>
        public const int ClockWidth = 151 + 3 * SpeedPitch + 37 + 8;

        public const int FloorLabelHeight = 24;
        public const float PortraitScale = 0.75f;   //of the 80 unit portrait: 60 across
        public const int TitleHeight = 26;
        public const float QueueScale = 0.8f;       //the running action's ring: 85 across
        public const float ModeScale = 0.56f;       //of the 128 unit mode buttons: 72 across
        public const float PageIconScale = 0.8f;    //of the 75 unit ring round a page's icon: 60 across

        public readonly float W, H;

        public DualLayout(float width, float height)
        {
            W = width;
            H = height;
        }

        // ---- the frame

        public Rectangle Header => R(0, 0, W, HeaderHeight);
        public Rectangle Footer => R(0, H - FooterHeight, W, FooterHeight);
        /// <summary>Between the header and the footer.</summary>
        public float MiddleTop => HeaderHeight;
        public float MiddleBottom => H - FooterHeight;
        public float MiddleHeight => Math.Max(0, MiddleBottom - MiddleTop);
        /// <summary>The Sim's pages, down the left (live mode).</summary>
        public Rectangle LeftRail => R(0, MiddleTop, RailWidth, MiddleHeight);
        /// <summary>The floor and the wall views, down the right (every mode).</summary>
        public Rectangle RightRail => R(W - RailWidth, MiddleTop, RailWidth, MiddleHeight);
        /// <summary>Live mode's middle: between the two columns.</summary>
        public Rectangle Centre => R(RailWidth + Gutter, MiddleTop, W - 2 * (RailWidth + Gutter), MiddleHeight);
        /// <summary>Buy and build mode's catalog: everything left of the floor and walls.</summary>
        public Rectangle Catalog => R(0, MiddleTop, W - RailWidth, MiddleHeight);

        // ---- header

        public Vector2 MoneyPosition => new Vector2(12, (HeaderHeight - 24) / 2);
        public Vector2 ClockPosition => new Vector2(W - ClockWidth - Gutter, (HeaderHeight - ClockHeight) / 2);

        /// <summary>A speed button's touch area (1, 2, 3, pause: 0 to 3).</summary>
        public Rectangle SpeedTouch(int index)
        {
            var clock = ClockPosition;
            var centreX = clock.X + 151 + SpeedPitch * index + 37 / 2f;
            return R(centreX - SpeedPitch / 2f, clock.Y + (ClockHeight - MinTouch) / 2f, SpeedPitch, MinTouch);
        }

        // ---- the right column: floor up, the floor's name, floor down, then the four wall views

        /// <summary>The height of each of the column's six buttons: <see cref="MinTouch"/>, less only on a screen too short for them.</summary>
        public float RailButton => Math.Min(MinTouch, Math.Max(24, (MiddleHeight - FloorLabelHeight - 6) / 6));
        private float RailPad => Math.Max(2, Math.Min(12, (MiddleHeight - FloorLabelHeight - 6 * RailButton) / 3));
        private float FloorTop => MiddleTop + RailPad;
        private float WallsTop => FloorTop + 2 * RailButton + FloorLabelHeight + RailPad;

        public Rectangle FloorUp => R(W - RailWidth, FloorTop, RailWidth, RailButton);
        public Rectangle FloorLabel => R(W - RailWidth, FloorTop + RailButton, RailWidth, FloorLabelHeight);
        public Rectangle FloorDown => R(W - RailWidth, FloorTop + RailButton + FloorLabelHeight, RailWidth, RailButton);
        /// <summary>A wall view's button: walls down, cut away, walls up, roof (0 to 3, the game's order).</summary>
        public Rectangle Wall(int mode) => R(W - RailWidth, WallsTop + RailButton * mode, RailWidth, RailButton);
        /// <summary>The line between the floor and the walls.</summary>
        public Rectangle RailDivider => R(W - RailWidth + 12, WallsTop - RailPad / 2, RailWidth - 24, 1);

        // ---- the left column: the Sim's pages

        /// <summary>A page's button, of <paramref name="count"/>, spread down the column.</summary>
        public Rectangle PageButton(int index, int count)
        {
            var pitch = Math.Max(24, Math.Min(80, MiddleHeight / Math.Max(1, count)));
            var top = MiddleTop + (MiddleHeight - pitch * count) / 2;
            var side = Math.Min(pitch, RailWidth);
            return R(0, top + pitch * index + (pitch - side) / 2, RailWidth, side);
        }

        // ---- the middle, live mode: the family, the page, the actions

        public const int FamilyRowHeight = 100;
        public const int QueueRowHeight = 92;

        /// <summary>The centre of a Sim's portrait, of <paramref name="count"/> in the family, from the left.</summary>
        public Vector2 Portrait(int index, int count)
        {
            var centre = Centre;
            var pitch = PortraitPitch(count);
            var left = centre.X + Math.Min(pitch, 96) / 2;
            return new Vector2(left + pitch * index, MiddleTop + 38);
        }

        /// <summary>The portraits' spacing: 96 apart, closer when there are too many for that.</summary>
        public float PortraitPitch(int count) => Math.Min(96, Centre.Width / (float)Math.Max(1, count));

        /// <summary>A portrait's touch area: its 60 unit circle, or its share of the row if the family is big.</summary>
        public Rectangle PortraitTouch(int index, int count)
        {
            var at = Portrait(index, count);
            var side = 80 * PortraitScale;
            return R(at.X - side / 2, at.Y - side / 2, side, side);
        }

        public Rectangle PageTitle => R(Centre.X, MiddleTop + FamilyRowHeight, Centre.Width, TitleHeight);
        /// <summary>The page itself: between its title and the actions.</summary>
        public Rectangle PageBody
        {
            get
            {
                var top = MiddleTop + FamilyRowHeight + TitleHeight;
                return R(Centre.X, top, Centre.Width, Math.Max(0, MiddleBottom - QueueRowHeight - top));
            }
        }

        public Rectangle QueueRow => R(Centre.X, MiddleBottom - QueueRowHeight, Centre.Width, QueueRowHeight);
        /// <summary>The running action's centre (its ring is 106 across before <see cref="QueueScale"/>).</summary>
        public Vector2 QueueActive => new Vector2(Centre.X + 8 + 53 * QueueScale, MiddleBottom - QueueRowHeight / 2f);
        /// <summary>The centre of the first action waiting behind it; the rest follow at <see cref="MinTouch"/>.</summary>
        public Vector2 QueueFirstWaiting => new Vector2(QueueActive.X + 53 * QueueScale + 8 + MinTouch / 2f, QueueActive.Y);

        /// <summary>The touch area of the action at a place in the queue (0: the running one).</summary>
        public Rectangle QueueTouch(int position)
        {
            if (position == 0)
            {
                var side = 110 * QueueScale;
                return R(QueueActive.X - side / 2, QueueActive.Y - side / 2, side, side);
            }
            var at = QueueFirstWaiting;
            return R(at.X + MinTouch * (position - 1) - MinTouch / 2f, at.Y - MinTouch / 2f, MinTouch, MinTouch);
        }

        // ---- buy and build: the catalog (UIDualCatalog), and the card under its items for what's picked or in hand

        public const int CatalogRows = 2;
        /// <summary>The items' size, of the main screen's: smaller, to leave room for the card.</summary>
        public const float CatalogItemScale = 0.8f;
        /// <summary>Where the catalog's items start, under its categories.</summary>
        public float CatalogItemsTop => MiddleTop + 78;
        public float CatalogItemsBottom => CatalogItemsTop + 128 * CatalogRows * CatalogItemScale;
        /// <summary>The card: the item's name, price and description, with its buttons down its right.</summary>
        public Rectangle ItemCard => R(6, CatalogItemsBottom, Catalog.Width - 12, MiddleBottom - 4 - CatalogItemsBottom);

        public const int CardButtonWidth = 132;
        /// <summary>One of the card's two buttons, one over the other (Back, or Put back over Sell).</summary>
        public Rectangle CardButton(int row)
        {
            var card = ItemCard;
            return R(card.Right - 6 - CardButtonWidth, card.Y + 1 + row * (MinTouch + 2), CardButtonWidth, MinTouch);
        }

        /// <summary>Left of those with an object in hand: turn it left (0), or right (1).</summary>
        public Rectangle CardTurn(int row)
        {
            var button = CardButton(row);
            return R(button.X - Gutter - MinTouch, button.Y, MinTouch, MinTouch);
        }

        /// <summary>Left of those with a build tool out: its two switches (whole room over erase, for most).</summary>
        public Rectangle CardSwitch(int row)
        {
            var button = CardButton(row);
            return R(button.X - Gutter - CardButtonWidth, button.Y, CardButtonWidth, MinTouch);
        }

        // ---- options mode: one panel, left of the floor and walls, with a title bar as the Sim's page has

        public Rectangle OptionsPanel => R(Gutter, MiddleTop + Gutter, W - RailWidth - 2 * Gutter, MiddleHeight - 2 * Gutter);
        public Rectangle OptionsTitle => R(OptionsPanel.X, OptionsPanel.Y, OptionsPanel.Width, TitleHeight);
        public Rectangle OptionsBody => R(OptionsPanel.X, OptionsPanel.Y + TitleHeight, OptionsPanel.Width, Math.Max(0, OptionsPanel.Height - TitleHeight));

        /// <summary>An option: its 75 unit ring over two lines for its name.</summary>
        public const int OptionHeight = 75 + 6 + 36;
        private const int OptionsGap = 28;
        public const int ControlsButtonWidth = 200;
        private float OptionsTop => OptionsBody.Y + Math.Max(0, (OptionsBody.Height - (OptionHeight + OptionsGap + MinTouch)) / 2f);

        /// <summary>An option's place, of <paramref name="count"/> in a row: all of it is tapped.</summary>
        public Rectangle Option(int index, int count)
        {
            var body = OptionsBody;
            var pitch = Math.Min(140f, body.Width / (float)Math.Max(1, count));
            var left = body.X + (body.Width - pitch * count) / 2;
            return R(left + pitch * index, OptionsTop, pitch, OptionHeight);
        }

        /// <summary>Under the options: the way to the list of the controller's buttons.</summary>
        public Rectangle ControlsButton
        {
            get
            {
                var body = OptionsBody;
                return R(body.X + (body.Width - ControlsButtonWidth) / 2f, OptionsTop + OptionHeight + OptionsGap, ControlsButtonWidth, MinTouch);
            }
        }

        // the controller's buttons: the modes they're for along the top, the list, then Back and the hints' switch
        private const int ControlsPad = 12, ControlsGap = 6;

        /// <summary>The button for one part of the list, of <paramref name="count"/> across the top.</summary>
        public Rectangle ControlsTab(int index, int count)
        {
            var body = OptionsBody;
            var width = (body.Width - ControlsPad * 2 - Gutter * (count - 1)) / (float)Math.Max(1, count);
            return R(body.X + ControlsPad + (width + Gutter) * index, body.Y + ControlsGap, width, MinTouch);
        }

        public Rectangle ControlsList
        {
            get
            {
                var body = OptionsBody;
                var top = body.Y + ControlsGap * 2 + MinTouch;
                return R(body.X + ControlsPad, top, body.Width - ControlsPad * 2, Math.Max(0, ControlsBack.Y - ControlsGap - top));
            }
        }

        public Rectangle ControlsBack => R(OptionsBody.X + ControlsPad, OptionsBody.Bottom - ControlsGap - MinTouch, CardButtonWidth, MinTouch);
        /// <summary>The switch for the button hints on the game's screen; its name is on its left.</summary>
        public Rectangle HintsSwitch => R(OptionsBody.Right - ControlsPad - CardButtonWidth, ControlsBack.Y, CardButtonWidth, MinTouch);
        public Rectangle HintsLabel => R(ControlsBack.Right + Gutter, ControlsBack.Y, Math.Max(0, HintsSwitch.X - Gutter * 2 - ControlsBack.Right), MinTouch);

        // ---- the neighbourhood (UIDualNeighbourhood): its name, the map's buttons in a row, its houses in a list

        public const int NeighTop = 12;
        public const int NeighTitleHeight = 40;
        public const int NeighHintHeight = 24;
        /// <summary>A house in the list: its picture, its name and who lives there.</summary>
        public const int NeighRowHeight = 68;
        /// <summary>The map's buttons and their names under them, under the hint.</summary>
        public const int NeighButtonsHeight = 138;
        public const float NeighButtonScale = 0.8f;  //of the 96 unit buttons: 77 across
        public const int NeighListMaxWidth = 720;

        public Rectangle NeighTitle => R(0, NeighTop, W, NeighTitleHeight);
        public Rectangle NeighHint => R(0, NeighTop + NeighTitleHeight, W, NeighHintHeight);
        /// <summary>
        /// The houses: from under the buttons to the bottom, where a thumb scrolls them, in the middle of a wide
        /// screen. (Under the buttons, so the pad, coming down from the map, reaches the buttons first and doesn't
        /// have to go through every house for them.)
        /// </summary>
        public Rectangle NeighList
        {
            get
            {
                var width = Math.Min(NeighListMaxWidth, W - 4 * Gutter);
                var top = NeighHint.Bottom + NeighButtonsHeight;
                return R((W - width) / 2, top, width, Math.Max(0, H - Gutter - top));
            }
        }
        /// <summary>How far apart the map's buttons are, for this many in the row.</summary>
        public float NeighButtonPitch(int count) => Math.Min(130, W / Math.Max(4, count));
        /// <summary>The centre of one of the map's buttons.</summary>
        public Vector2 NeighButton(int index, int count)
        {
            var pitch = NeighButtonPitch(count);
            return new Vector2(W / 2 + pitch * (index - (count - 1) / 2f), NeighHint.Bottom + Gutter + 48 * NeighButtonScale);
        }
        public Rectangle NeighButtonTouch(int index, int count)
        {
            var at = NeighButton(index, count);
            var side = 96 * NeighButtonScale;
            return R(at.X - side / 2, at.Y - side / 2, side, side);
        }
        /// <summary>A button's name, under it (two lines).</summary>
        public Rectangle NeighButtonName(int index, int count)
        {
            var at = NeighButton(index, count);
            var width = NeighButtonPitch(count) - 8;
            return R(at.X - width / 2, at.Y + 48 * NeighButtonScale + 6, width, 40);
        }

        // ---- footer: the modes

        /// <summary>The centre of a mode's button (Live, Buy, Build, Options).</summary>
        public Vector2 Mode(int index, int count = 4) => new Vector2(W * (index + 0.5f) / count, H - FooterHeight / 2f);

        public Rectangle ModeTouch(int index, int count = 4)
        {
            var at = Mode(index, count);
            var side = 128 * ModeScale;
            return R(at.X - side / 2, at.Y - side / 2, side, side);
        }

        // ---- checking

        /// <summary>
        /// Everything tapped in live mode with this many Sims, pages and queued actions, each with a name: for checking
        /// that nothing overlaps, runs off the screen or is too small to tap.
        /// </summary>
        public List<KeyValuePair<string, Rectangle>> LiveTouchAreas(int sims, int pages, int actions)
        {
            var list = new List<KeyValuePair<string, Rectangle>>();
            Action<string, Rectangle> add = (name, rect) => list.Add(new KeyValuePair<string, Rectangle>(name, rect));
            for (int i = 0; i < 4; i++) add("speed " + i, SpeedTouch(i));
            add("floor up", FloorUp);
            add("floor down", FloorDown);
            for (int i = 0; i < 4; i++) add("walls " + i, Wall(i));
            for (int i = 0; i < pages; i++) add("page " + i, PageButton(i, pages));
            for (int i = 0; i < sims; i++) add("sim " + i, PortraitTouch(i, sims));
            for (int i = 0; i < actions; i++) add("action " + i, QueueTouch(i));
            for (int i = 0; i < 4; i++) add("mode " + i, ModeTouch(i));
            return list;
        }

        /// <summary>The same for buy and build mode: the card's buttons, with what stays on screen around the catalog.</summary>
        public List<KeyValuePair<string, Rectangle>> CardTouchAreas(bool tool)
        {
            var list = FrameTouchAreas();
            for (int i = 0; i < 2; i++)
            {
                list.Add(new KeyValuePair<string, Rectangle>("card button " + i, CardButton(i)));
                list.Add(new KeyValuePair<string, Rectangle>((tool ? "switch " : "turn ") + i, tool ? CardSwitch(i) : CardTurn(i)));
            }
            return list;
        }

        /// <summary>The same for options mode: its buttons, or the list of the controller's buttons.</summary>
        public List<KeyValuePair<string, Rectangle>> OptionsTouchAreas(int options, int tabs, bool controls)
        {
            var list = FrameTouchAreas();
            Action<string, Rectangle> add = (name, rect) => list.Add(new KeyValuePair<string, Rectangle>(name, rect));
            if (controls)
            {
                for (int i = 0; i < tabs; i++) add("tab " + i, ControlsTab(i, tabs));
                add("back", ControlsBack);
                add("hints", HintsSwitch);
            }
            else
            {
                for (int i = 0; i < options; i++) add("option " + i, Option(i, options));
                add("controls", ControlsButton);
            }
            return list;
        }

        /// <summary>What's tapped in every mode: the speeds, the floor, the walls and the modes.</summary>
        /// <summary>The neighbourhood's: the map's buttons, and the houses that show whole in the list.</summary>
        public List<KeyValuePair<string, Rectangle>> NeighTouchAreas(int buttons)
        {
            var list = new List<KeyValuePair<string, Rectangle>>();
            for (int i = 0; i < buttons; i++) list.Add(new KeyValuePair<string, Rectangle>("map button " + i, NeighButtonTouch(i, buttons)));
            var houses = NeighList;
            for (int i = 0; (i + 1) * NeighRowHeight <= houses.Height; i++)
                list.Add(new KeyValuePair<string, Rectangle>("house " + i, new Rectangle(houses.X, houses.Y + i * NeighRowHeight, houses.Width, NeighRowHeight)));
            return list;
        }

        private List<KeyValuePair<string, Rectangle>> FrameTouchAreas()
        {
            var list = new List<KeyValuePair<string, Rectangle>>();
            Action<string, Rectangle> add = (name, rect) => list.Add(new KeyValuePair<string, Rectangle>(name, rect));
            for (int i = 0; i < 4; i++) add("speed " + i, SpeedTouch(i));
            add("floor up", FloorUp);
            add("floor down", FloorDown);
            for (int i = 0; i < 4; i++) add("walls " + i, Wall(i));
            for (int i = 0; i < 4; i++) add("mode " + i, ModeTouch(i));
            return list;
        }

        private static Rectangle R(float x, float y, float width, float height)
        {
            var left = (int)Math.Round(x);
            var top = (int)Math.Round(y);
            return new Rectangle(left, top, (int)Math.Round(x + width) - left, (int)Math.Round(y + height) - top);
        }
    }
}
