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
    /// In buy and build mode the catalog takes the left column and the middle; the floor and walls stay.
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

        private static Rectangle R(float x, float y, float width, float height)
        {
            var left = (int)Math.Round(x);
            var top = (int)Math.Round(y);
            return new Rectangle(left, top, (int)Math.Round(x + width) - left, (int)Math.Round(y + height) - top);
        }
    }
}
