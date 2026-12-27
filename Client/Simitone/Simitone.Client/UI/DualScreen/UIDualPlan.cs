using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Model;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.LotView;
using FSO.LotView.Model;
using FSO.SimAntics;
using FSO.SimAntics.Model;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Simitone.Client.UI.Model;
using Simitone.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.UI.DualScreen
{
    /// <summary>
    /// The lot's plan on the second screen: the walls and floors of the floor the game's screen shows, turned as its
    /// camera is (<see cref="DualPlan"/>), with every Sim on it and the part of the lot that screen shows. Touch it,
    /// or slide along it, and the camera goes there.
    /// Drawn in Simitone's colours: the panels' text colour for the plan (walls full, the rest faint), the Sim in
    /// hand in the selection's colour, the family in the colour of the panels' second text, and anyone else in the
    /// text's. The plan is a picture made in memory, made again when the floor, the turn or what's built changes.
    /// </summary>
    public class UIDualPlan : UIElement
    {
        private readonly TS1GameScreen Game;
        private readonly int W, H;
        /// <summary>A Sim on the plan: the disc their portraits have behind them, small.</summary>
        private readonly DualArt Dot = new DualArt("pswitch_icon_bg.png");

        private DualPlan Plan;
        private Texture2D Picture;
        private float PictureScale = 1;
        private int Built;
        private bool HasBuilt;
        private int PlanLevel = -1;
        /// <summary>Updates until what's built is looked at again (the floor and the turn are looked at every time).</summary>
        private int Wait;
        private const int LookEvery = 20;

        private int TouchID = -1;

        private struct Mark
        {
            public Vector2 At;
            public Color Color;
            public float Size;
        }
        private readonly List<Mark> Sims = new List<Mark>();
        /// <summary>The part of the lot the game's screen shows, on the plan (its 2D camera); else just its middle.</summary>
        private Rectangle? View;
        private Vector2? Middle;

        public UIDualPlan(TS1GameScreen game, int width, int height)
        {
            Game = game;
            W = width;
            H = height;
            ListenForMouse(new Rectangle(0, 0, width, height), OnMouse);
        }

        private void OnMouse(UIMouseEventType type, UpdateState state)
        {
            if (type == UIMouseEventType.MouseDown)
            {
                TouchID = state.CurrentMouseID;
                MoveCamera(state.MouseState.Position);
            }
            else if (type == UIMouseEventType.MouseUp) TouchID = -1;
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            if (!WillDraw())
            {
                //(not showing: nothing to keep up; looked at afresh when it shows again)
                TouchID = -1;
                Wait = 0;
                return;
            }
            var vm = Game.vm;
            var world = Game.LotControl?.World;
            var arch = vm?.Context?.Architecture;
            if (world?.State == null || arch == null)
            {
                Sims.Clear();
                View = null;
                Middle = null;
                return;
            }
            var level = Math.Max(1, Math.Min(arch.Stories, (int)world.State.Level));
            var rotation = (int)world.State.Rotation;
            var changed = Plan == null || Picture == null || Picture.IsDisposed || level != PlanLevel || rotation != Plan.Rotation;
            if (changed || --Wait <= 0)
            {
                Wait = LookEvery;
                Refresh(arch, level, rotation, changed);
            }
            if (Plan == null) return;

            if (TouchID != -1)
            {
                var touch = state.MouseStates.FirstOrDefault(x => x.ID == TouchID);
                if (touch == null) TouchID = -1;
                else MoveCamera(touch.MouseState.Position);
            }
            UpdateSims(vm, level);
            UpdateView(world, level);
        }

        // ---- the plan's picture

        /// <summary>The part of the lot worth showing: what can be built on, and a little round it.</summary>
        private static Rectangle TilesOf(VMArchitecture arch)
        {
            var whole = new Rectangle(0, 0, arch.Width, arch.Height);
            var fine = arch.FineBuildableArea;
            if (fine == null || fine.Length < arch.Width * arch.Height) return whole;
            int left = int.MaxValue, top = int.MaxValue, right = -1, bottom = -1;
            for (int y = 0; y < arch.Height; y++)
            {
                for (int x = 0; x < arch.Width; x++)
                {
                    if (!fine[x + y * arch.Width]) continue;
                    if (x < left) left = x;
                    if (x > right) right = x;
                    if (y < top) top = y;
                    if (y > bottom) bottom = y;
                }
            }
            if (right < left || bottom < top) return whole;
            var area = new Rectangle(left - 2, top - 2, right - left + 5, bottom - top + 5);
            return Rectangle.Intersect(area, whole);
        }

        /// <summary>
        /// Makes the picture again if the floor, the turn or anything built on the floor (or the one below, whose
        /// walls show faintly) has changed.
        /// </summary>
        private void Refresh(VMArchitecture arch, int level, int rotation, bool always)
        {
            var count = arch.Width * arch.Height;
            var wallTiles = arch.Walls[level - 1];
            var floorTiles = arch.Floors[level - 1];
            var belowTiles = (level > 1) ? arch.Walls[level - 2] : null;
            if (wallTiles == null || floorTiles == null || wallTiles.Length < count || floorTiles.Length < count) return;

            var floors = new bool[count];
            var halves = new byte[count];
            var walls = new byte[count];
            var fences = new byte[count];
            var below = (belowTiles != null && belowTiles.Length >= count) ? new byte[count] : null;
            const WallSegments shown = WallSegments.TopLeft | WallSegments.TopRight | WallSegments.AnyDiag;
            var built = 17;
            for (int i = 0; i < count; i++)
            {
                floors[i] = floorTiles[i].Pattern != 0;
                var tile = wallTiles[i];
                var segments = tile.Segments & shown;
                if (segments != 0)
                {
                    // (a wall is style 1, as the game's rooms count it; anything else is a fence or the like)
                    byte wall = 0, fence = 0;
                    if ((segments & WallSegments.TopLeft) != 0) { if (tile.TopLeftStyle == 1) wall |= DualPlan.TopLeft; else fence |= DualPlan.TopLeft; }
                    if ((segments & WallSegments.TopRight) != 0) { if (tile.TopRightStyle == 1) wall |= DualPlan.TopRight; else fence |= DualPlan.TopRight; }
                    var diagonal = (byte)(segments & WallSegments.AnyDiag);
                    if (diagonal != 0)
                    {
                        if (tile.TopRightStyle == 1 || tile.TopRightStyle == 255) wall |= diagonal; else fence |= diagonal;
                        // a tile cut in two keeps its two floors with the wall (as the game's rooms read them): one
                        // to the side of the tile's first corner (or under the cut), one to the other
                        halves[i] = (byte)(DualPlan.Halved | (((segments & WallSegments.HorizontalDiag) != 0) ? DualPlan.HalvedAcross : 0)
                            | ((tile.TopLeftStyle != 0) ? DualPlan.FirstHalfFloor : 0) | ((tile.TopLeftPattern != 0) ? DualPlan.OtherHalfFloor : 0));
                    }
                    walls[i] = wall;
                    fences[i] = fence;
                }
                if (below != null) below[i] = (byte)(belowTiles[i].Segments & shown);
                built = unchecked(built * 31 + (floors[i] ? 1 : 0) + walls[i] * 2 + fences[i] * 131 + halves[i] * 524287 + (below != null ? below[i] * 8191 : 0));
            }
            var tiles = TilesOf(arch);
            built = unchecked(built * 31 + tiles.X + tiles.Y * 67 + tiles.Width * 4099 + tiles.Height * 262147);
            if (!always && HasBuilt && built == Built) return;

            var gd = GameFacade.GraphicsDevice;
            if (gd == null) return;
            var scale = Math.Max(1f, Math.Min(3f, SecondScreen.Panel?.UIScale ?? 1f));
            var width = Math.Max(1, (int)Math.Ceiling(W * scale));
            var height = Math.Max(1, (int)Math.Ceiling(H * scale));
            var plan = new DualPlan(rotation, tiles, W, H);
            var text = UIStyle.Current.Text;
            var data = plan.Draw(width, height, scale, arch.Width, floors, halves, walls, fences, below, new DualPlan.Look
            {
                Ground = text * 0.05f,
                Floor = text * 0.2f,
                Edge = text * 0.3f,
                Below = text * 0.22f,
                Fence = text * 0.5f,
                Wall = text,
            });
            if (Picture == null || Picture.IsDisposed || Picture.Width != width || Picture.Height != height)
            {
                Picture?.Dispose();
                Picture = new Texture2D(gd, width, height);
            }
            Picture.SetData(data);
            PictureScale = scale;
            Plan = plan;
            PlanLevel = level;
            Built = built;
            HasBuilt = true;
        }

        // ---- the Sims, and the camera

        private void UpdateSims(VM vm, int level)
        {
            Sims.Clear();
            var family = vm.TS1State?.CurrentFamily;
            var selected = Game.SelectedAvatar;
            Mark? inHand = null;
            foreach (var entity in vm.Context.ObjectQueries.Avatars)
            {
                if (entity.Position == LotTilePos.OUT_OF_WORLD) continue;
                var where = entity.VisualPosition;
                var at = Plan.ToPlan(where.X, where.Y);
                if (at.X < 0 || at.Y < 0 || at.X > W || at.Y > H) continue;
                var mine = family != null && family.RuntimeSubset.Contains(entity.Object.OBJ.GUID);
                var mark = new Mark
                {
                    At = at,
                    Color = (entity == selected) ? UIStyle.Current.ActiveSelection : (mine ? UIStyle.Current.SecondaryText : UIStyle.Current.Text),
                    Size = (entity == selected) ? 10 : (mine ? 8 : 6),
                };
                // (on another floor: still there, fainter)
                if (entity.Position.Level != level) mark.Color *= 0.4f;
                if (entity == selected) inHand = mark;
                else Sims.Add(mark);
            }
            if (inHand != null) Sims.Add(inHand.Value); //(last: over the others)
        }

        /// <summary>
        /// How far, in tiles, the tile seen in the middle of the lot's screen is from the camera's own position
        /// (<c>CenterTile</c>, which is on the ground at no height). Anything with height is drawn further up the
        /// screen (WorldSpace.GetScreenFromTile), so what's seen in the middle on an upper floor, or on raised
        /// ground, is a place further down it: a floor is 2.95 high, and the ground's own height is added, as
        /// World.RestoreTerrainToCenterTile has it. Nothing with the 3D camera, which looks at the place itself.
        /// </summary>
        private Vector2 Rise(WorldState state, Vector2 at, int level)
        {
            if (state.CameraMode != CameraRenderMode._2D) return Vector2.Zero;
            var height = (level - 1) * FloorHeight + (Game.vm?.Context?.Blueprint?.InterpAltitude(new Vector3(at, 0)) ?? 0f);
            return Rise(state.WorldSpace, height);
        }

        /// <summary>A floor's height, in the units the ground's is in (as World.RestoreTerrainToCenterTile has it).</summary>
        public const float FloorHeight = 2.95f;

        /// <summary>
        /// The same, for a height: how far down the screen, in tiles, the place at that height is that's drawn
        /// where the ground under the camera would be.
        /// </summary>
        public static Vector2 Rise(WorldSpace space, float height)
        {
            if (height == 0) return Vector2.Zero;
            return space.GetTileFromScreen(new Vector2(0, height * space.OneUnitDistance * (float)Math.Cos(Math.PI / 6)));
        }

        private void UpdateView(World world, int level)
        {
            var state = world.State;
            View = null;
            //(the ground's height is taken where the camera is, then where that lands: near enough on a slope)
            var middle = state.CenterTile + Rise(state, state.CenterTile, level);
            middle = state.CenterTile + Rise(state, middle, level);
            Middle = Plan.ToPlan(middle.X, middle.Y);
            if (state.CameraMode != CameraRenderMode._2D) return;
            var space = state.WorldSpace;
            var zoom = world.UseBackbuffer ? Math.Max(0.05f, world.BackbufferScale) : 1f;
            var half = space.WorldPx / (2 * zoom);
            if (half.X <= 0 || half.Y <= 0) return;
            //(the screen's corners, from its middle: the same floor, so the same distance in tiles as on the ground)
            var from = middle + space.GetTileFromScreen(-half);
            var to = middle + space.GetTileFromScreen(half);
            var a = Plan.ToPlan(from.X, from.Y);
            var b = Plan.ToPlan(to.X, to.Y);
            var left = Math.Max(0, Math.Min(a.X, b.X));
            var top = Math.Max(0, Math.Min(a.Y, b.Y));
            var right = Math.Min(W, Math.Max(a.X, b.X));
            var bottom = Math.Min(H, Math.Max(a.Y, b.Y));
            if (right - left < 2 || bottom - top < 2) return;
            View = new Rectangle((int)Math.Round(left), (int)Math.Round(top), (int)Math.Round(right - left), (int)Math.Round(bottom - top));
        }

        /// <summary>Puts the middle of the lot's screen on the place touched.</summary>
        private void MoveCamera(Point screen)
        {
            var world = Game.LotControl?.World;
            if (Plan == null || world?.State == null) return;
            var local = GlobalPoint(screen.ToVector2());
            var tile = Plan.ToTileInside(local.X, local.Y);
            var state = world.State;
            state.ScrollAnchor = null; //(the camera lets go of a Sim it was following)
            state.CenterTile = tile - Rise(state, tile, PlanLevel);
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            if (Picture != null && !Picture.IsDisposed)
                DrawLocalTexture(batch, Picture, null, Vector2.Zero, new Vector2(1f / PictureScale));
            if (Plan == null) return;

            var px = TextureGenerator.GetPxWhite(batch.GraphicsDevice);
            var frame = UIStyle.Current.ActiveSelection;
            if (View != null)
            {
                // the part of the lot on the other screen: a frame in the selection's colour
                var v = View.Value;
                DrawLocalTexture(batch, px, null, new Vector2(v.X, v.Y), new Vector2(v.Width, 2), frame);
                DrawLocalTexture(batch, px, null, new Vector2(v.X, v.Bottom - 2), new Vector2(v.Width, 2), frame);
                DrawLocalTexture(batch, px, null, new Vector2(v.X, v.Y + 2), new Vector2(2, v.Height - 4), frame);
                DrawLocalTexture(batch, px, null, new Vector2(v.Right - 2, v.Y + 2), new Vector2(2, v.Height - 4), frame);
            }
            else if (Middle != null)
            {
                // (a camera that isn't the flat one: just where it looks)
                var m = Middle.Value;
                if (m.X >= 0 && m.Y >= 0 && m.X <= W && m.Y <= H)
                {
                    DrawLocalTexture(batch, px, null, new Vector2(m.X - 7, m.Y - 1), new Vector2(14, 2), frame);
                    DrawLocalTexture(batch, px, null, new Vector2(m.X - 1, m.Y - 7), new Vector2(2, 14), frame);
                }
            }

            var dot = Dot.Get();
            if (dot == null) return;
            foreach (var sim in Sims)
            {
                var scale = sim.Size / dot.Width;
                //(a dark rim, so a Sim shows against a wall)
                var rim = (sim.Size + 3) / dot.Width;
                DrawLocalTexture(batch, dot, null, sim.At - new Vector2(dot.Width, dot.Height) * rim / 2, new Vector2(rim), Color.Black * (sim.Color.A / 255f) * 0.8f);
                DrawLocalTexture(batch, dot, null, sim.At - new Vector2(dot.Width, dot.Height) * scale / 2, new Vector2(scale), sim.Color);
            }
        }

        public override void Removed()
        {
            Picture?.Dispose();
            Picture = null;
            base.Removed();
        }
    }
}
