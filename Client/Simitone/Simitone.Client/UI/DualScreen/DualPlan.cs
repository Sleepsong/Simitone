using System;
using Microsoft.Xna.Framework;

namespace Simitone.Client.UI.DualScreen
{
    /// <summary>
    /// A lot's floor plan, seen as the camera sees the lot: the same turn (one of the four the game has) and the
    /// same two-to-one diamond, so that up, down, left and right on the plan are up, down, left and right on the
    /// lot's screen, and the part of the lot that screen shows is an upright rectangle on the plan.
    /// Pure arithmetic and a picture made in memory, kept free of game state so it can be checked on its own (as
    /// <see cref="DualLayout"/> is).
    /// </summary>
    public class DualPlan
    {
        /// <summary>The camera's turn: 0 to 3, in the order of the game's <c>WorldRotation</c>.</summary>
        public readonly int Rotation;
        /// <summary>The part of the lot shown, in tiles.</summary>
        public readonly Rectangle Tiles;
        /// <summary>The plan's area, in UI units.</summary>
        public readonly float Width, Height;
        /// <summary>Half a tile's width and height on the plan (the width twice the height, as on the lot).</summary>
        public readonly float HalfW, HalfH;
        /// <summary>Where the lot's tile 0, 0 is on the plan.</summary>
        public readonly Vector2 Origin;

        /// <summary>Kept clear round the plan, in UI units.</summary>
        public const float Pad = 6;

        public DualPlan(int rotation, Rectangle tiles, float width, float height)
        {
            Rotation = ((rotation % 4) + 4) % 4;
            Tiles = tiles;
            Width = width;
            Height = height;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                var corner = Turn(Rotation, (i == 1 || i == 2) ? tiles.Right : tiles.Left, (i >= 2) ? tiles.Bottom : tiles.Top);
                minX = Math.Min(minX, corner.X); maxX = Math.Max(maxX, corner.X);
                minY = Math.Min(minY, corner.Y); maxY = Math.Max(maxY, corner.Y);
            }
            var spanX = Math.Max(1f, maxX - minX);
            var spanY = Math.Max(1f, maxY - minY);
            HalfH = Math.Max(0.01f, Math.Min((height - Pad * 2) / spanY, (width - Pad * 2) / (spanX * 2)));
            HalfW = HalfH * 2;
            Origin = new Vector2(width / 2 - (minX + maxX) / 2 * HalfW, height / 2 - (minY + maxY) / 2 * HalfH);
        }

        /// <summary>
        /// A tile position as the camera turns it: across in half tile widths, down in half tile heights (the
        /// game's own arithmetic for its four views, WorldSpace.GetScreenFromTile).
        /// </summary>
        public static Vector2 Turn(int rotation, float x, float y)
        {
            switch (rotation)
            {
                case 1: return new Vector2(-x - y, x - y);
                case 2: return new Vector2(-x + y, -x - y);
                case 3: return new Vector2(x + y, -x + y);
                default: return new Vector2(x - y, x + y);
            }
        }

        /// <summary>The other way: from across and down (as <see cref="Turn"/> gives them) to the tile position.</summary>
        public static Vector2 TurnBack(int rotation, float across, float down)
        {
            switch (rotation)
            {
                case 1: return new Vector2((down - across) / 2, (-across - down) / 2);
                case 2: return new Vector2((-across - down) / 2, (across - down) / 2);
                case 3: return new Vector2((across - down) / 2, (across + down) / 2);
                default: return new Vector2((across + down) / 2, (down - across) / 2);
            }
        }

        /// <summary>Where a tile position is on the plan, in UI units from the plan's top left.</summary>
        public Vector2 ToPlan(float tileX, float tileY)
        {
            var turned = Turn(Rotation, tileX, tileY);
            return new Vector2(Origin.X + turned.X * HalfW, Origin.Y + turned.Y * HalfH);
        }

        /// <summary>The tile position at a point on the plan.</summary>
        public Vector2 ToTile(float x, float y)
        {
            return TurnBack(Rotation, (x - Origin.X) / HalfW, (y - Origin.Y) / HalfH);
        }

        /// <summary>The same, kept to the part of the lot shown: a touch beside the plan goes to its nearest edge.</summary>
        public Vector2 ToTileInside(float x, float y)
        {
            var tile = ToTile(x, y);
            return new Vector2(Math.Max(Tiles.Left, Math.Min(Tiles.Right, tile.X)), Math.Max(Tiles.Top, Math.Min(Tiles.Bottom, tile.Y)));
        }

        // ---- the picture

        /// <summary>The picture's colours (alpha multiplied in, as the game's drawing has them).</summary>
        public struct Look
        {
            /// <summary>The lot's ground, a floor laid on it, and the line round the part of the lot shown.</summary>
            public Color Ground, Floor, Edge;
            /// <summary>The walls of the floor below, fences and the like, and walls.</summary>
            public Color Below, Fence, Wall;
        }

        // a tile's walls, as bits (the game's WallSegments): along its two upper edges, and across it either way
        public const byte TopLeft = 1, TopRight = 2, AcrossDiagonal = 16, DownDiagonal = 32;
        // a tile cut in two by a slanted wall has a floor to each side: which way it's cut, and which halves have one.
        // Cut across (between the corners at x, y + 1 and x + 1, y), the first half is the one with the tile's own
        // corner (x, y); cut down (between x, y and x + 1, y + 1), the one where y within the tile is the greater.
        public const byte Halved = 8, HalvedAcross = 4, FirstHalfFloor = 1, OtherHalfFloor = 2;

        /// <summary>
        /// Draws the plan: the ground and floors, then the walls of the floor below (if given), the fences and the
        /// walls, each a line between the corners of its tile. One entry a tile in each list, rows of
        /// <paramref name="lotWidth"/>; <paramref name="scale"/> is pixels to the UI unit. <paramref name="halves"/>
        /// (if given) has the floors of the tiles a wall cuts in two.
        /// </summary>
        public Color[] Draw(int pixelWidth, int pixelHeight, float scale, int lotWidth, bool[] floors, byte[] halves, byte[] walls, byte[] fences, byte[] below, Look look)
        {
            var data = new Color[pixelWidth * pixelHeight];
            for (int j = 0; j < pixelHeight; j++)
            {
                var down = ((j + 0.5f) / scale - Origin.Y) / HalfH;
                for (int i = 0; i < pixelWidth; i++)
                {
                    var tile = TurnBack(Rotation, ((i + 0.5f) / scale - Origin.X) / HalfW, down);
                    var x = (int)Math.Floor(tile.X);
                    var y = (int)Math.Floor(tile.Y);
                    if (x < Tiles.Left || y < Tiles.Top || x >= Tiles.Right || y >= Tiles.Bottom) continue;
                    var index = x + y * lotWidth;
                    if (index < 0 || index >= floors.Length) continue;
                    var floor = floors[index];
                    if (halves != null && (halves[index] & Halved) != 0)
                    {
                        var half = halves[index];
                        float inX = tile.X - x, inY = tile.Y - y;
                        var first = ((half & HalvedAcross) != 0) ? (inX + inY < 1) : (inX < inY);
                        floor = (half & (first ? FirstHalfFloor : OtherHalfFloor)) != 0;
                    }
                    data[i + j * pixelWidth] = floor ? look.Floor : look.Ground;
                }
            }

            // each kind of line is gathered first, then laid on in one go: where two of a kind meet or cross, a
            // faint line is no stronger for it
            var cover = new byte[data.Length];

            // the edge of the part shown (a tile's length at a time, as the walls are)
            var thin = Math.Max(0.5f, 0.3f * scale);
            for (int x = Tiles.Left; x < Tiles.Right; x++)
            {
                Line(cover, pixelWidth, pixelHeight, scale, x, Tiles.Top, x + 1, Tiles.Top, thin);
                Line(cover, pixelWidth, pixelHeight, scale, x, Tiles.Bottom, x + 1, Tiles.Bottom, thin);
            }
            for (int y = Tiles.Top; y < Tiles.Bottom; y++)
            {
                Line(cover, pixelWidth, pixelHeight, scale, Tiles.Left, y, Tiles.Left, y + 1, thin);
                Line(cover, pixelWidth, pixelHeight, scale, Tiles.Right, y, Tiles.Right, y + 1, thin);
            }
            Lay(data, cover, look.Edge);

            if (below != null)
            {
                Segments(cover, pixelWidth, pixelHeight, scale, lotWidth, below, thin);
                Lay(data, cover, look.Below);
            }
            Segments(cover, pixelWidth, pixelHeight, scale, lotWidth, fences, Math.Max(0.5f, 0.35f * scale));
            Lay(data, cover, look.Fence);
            Segments(cover, pixelWidth, pixelHeight, scale, lotWidth, walls, Math.Max(0.6f, 0.55f * scale));
            Lay(data, cover, look.Wall);
            return data;
        }

        /// <summary>Lays the lines gathered on the picture in a colour (over what's there: alpha is multiplied in), and clears them.</summary>
        private static void Lay(Color[] data, byte[] cover, Color color)
        {
            for (int i = 0; i < cover.Length; i++)
            {
                if (cover[i] == 0) continue;
                var part = cover[i] / 255f;
                cover[i] = 0;
                var under = data[i];
                var keep = 1 - part * color.A / 255f;
                data[i] = new Color(
                    (byte)Math.Min(255, (int)Math.Round(color.R * part + under.R * keep)),
                    (byte)Math.Min(255, (int)Math.Round(color.G * part + under.G * keep)),
                    (byte)Math.Min(255, (int)Math.Round(color.B * part + under.B * keep)),
                    (byte)Math.Min(255, (int)Math.Round(color.A * part + under.A * keep)));
            }
        }

        private void Segments(byte[] data, int pixelWidth, int pixelHeight, float scale, int lotWidth, byte[] segments, float radius)
        {
            if (segments == null) return;
            for (int y = Tiles.Top; y < Tiles.Bottom; y++)
            {
                for (int x = Tiles.Left; x < Tiles.Right; x++)
                {
                    var index = x + y * lotWidth;
                    if (index < 0 || index >= segments.Length) continue;
                    var bits = segments[index];
                    if (bits == 0) continue;
                    if ((bits & TopLeft) != 0) Line(data, pixelWidth, pixelHeight, scale, x, y, x, y + 1, radius);
                    if ((bits & TopRight) != 0) Line(data, pixelWidth, pixelHeight, scale, x, y, x + 1, y, radius);
                    if ((bits & AcrossDiagonal) != 0) Line(data, pixelWidth, pixelHeight, scale, x, y + 1, x + 1, y, radius);
                    if ((bits & DownDiagonal) != 0) Line(data, pixelWidth, pixelHeight, scale, x, y, x + 1, y + 1, radius);
                }
            }
        }

        /// <summary>
        /// Gathers a line between two tile positions, this many pixels to each side, with soft edges: how much of
        /// each pixel it covers (0 to 255), the most of any line gathered.
        /// </summary>
        private void Line(byte[] cover, int pixelWidth, int pixelHeight, float scale, float fromX, float fromY, float toX, float toY, float radius)
        {
            var a = ToPlan(fromX, fromY) * scale;
            var b = ToPlan(toX, toY) * scale;
            var reach = radius + 1;
            var left = Math.Max(0, (int)Math.Floor(Math.Min(a.X, b.X) - reach));
            var right = Math.Min(pixelWidth - 1, (int)Math.Ceiling(Math.Max(a.X, b.X) + reach));
            var top = Math.Max(0, (int)Math.Floor(Math.Min(a.Y, b.Y) - reach));
            var bottom = Math.Min(pixelHeight - 1, (int)Math.Ceiling(Math.Max(a.Y, b.Y) + reach));
            var along = b - a;
            var length = along.LengthSquared();
            for (int j = top; j <= bottom; j++)
            {
                for (int i = left; i <= right; i++)
                {
                    var point = new Vector2(i + 0.5f, j + 0.5f);
                    var t = (length <= 0) ? 0 : Math.Max(0, Math.Min(1, Vector2.Dot(point - a, along) / length));
                    var part = radius + 0.5f - Vector2.Distance(point, a + along * t);
                    if (part <= 0) continue;
                    var amount = (part >= 1) ? (byte)255 : (byte)(part * 255);
                    if (amount > cover[i + j * pixelWidth]) cover[i + j * pixelWidth] = amount;
                }
            }
        }
    }
}
