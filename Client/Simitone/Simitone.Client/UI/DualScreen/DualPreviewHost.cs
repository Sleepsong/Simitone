using FSO.Client;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;
using System.Collections.Generic;

namespace Simitone.Client.UI.DualScreen
{
    /// <summary>
    /// A second screen without a second screen, for checking its layouts on a desktop: started with
    /// <c>-dualpreview</c>, the game draws the controls it would put on an AYN Thor's bottom screen (1240 x 1080;
    /// <c>-dualpreview=1024x768</c> for another size) over a corner of its own window, and the mouse works them as
    /// a finger would: a press that starts on them is a touch, and the game under them doesn't see it.
    /// F9 makes them large, hides them, and brings them back.
    /// Everything else is as on the device: the same panel (<see cref="UISecondScreen"/>) at the same size and
    /// scale, with the main screen leaving its own controls out. The screens can't be swapped here.
    /// </summary>
    public class DualPreviewHost : ISecondScreenHost
    {
        public const string Flag = "dualpreview";
        /// <summary>The AYN Thor's bottom screen.</summary>
        public const int DefaultWidth = 1240, DefaultHeight = 1080;

        /// <summary>The host the command line asks for, or null: <c>-dualpreview</c> or <c>-dualpreview=1024x768</c>.</summary>
        public static DualPreviewHost FromArgs(string args)
        {
            foreach (var part in (args ?? "").Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!(part.StartsWith("-") || part.StartsWith("/"))) continue;
                var name = part.TrimStart('-', '/').ToLowerInvariant();
                if (name == Flag) return new DualPreviewHost(DefaultWidth, DefaultHeight);
                if (!name.StartsWith(Flag + "=") && !name.StartsWith(Flag + ":")) continue;
                var size = name.Substring(Flag.Length + 1).Split('x');
                if (size.Length == 2 && int.TryParse(size[0], out var width) && int.TryParse(size[1], out var height)
                    && width >= 320 && height >= 320 && width <= 4096 && height <= 4096)
                    return new DualPreviewHost(width, height);
                return new DualPreviewHost(DefaultWidth, DefaultHeight); //(a size it can't read: the Thor's)
            }
            return null;
        }

        /// <summary>How the controls show in the window: in its corner, large in its middle, or not at all.</summary>
        public const int Corner = 0, Large = 1, Hidden = 2;

        /// <summary>
        /// Where the controls go in a window of this size, in its pixels: their own shape, inside the window. In the
        /// corner they're under half the window's height, a little in from its bottom right; large, most of it, in
        /// the middle.
        /// </summary>
        public static Rectangle Place(int windowWidth, int windowHeight, int controlsWidth, int controlsHeight, int mode)
        {
            if (mode == Hidden || windowWidth <= 0 || windowHeight <= 0 || controlsWidth <= 0 || controlsHeight <= 0) return Rectangle.Empty;
            const int margin = 12;
            var most = (mode == Large) ? 0.92f : 0.46f;
            var scale = Math.Min(windowHeight * most / controlsHeight, (windowWidth - margin * 2) * ((mode == Large) ? 1f : 0.5f) / controlsWidth);
            var width = Math.Max(1, (int)(controlsWidth * scale));
            var height = Math.Max(1, (int)(controlsHeight * scale));
            if (mode == Large) return new Rectangle((windowWidth - width) / 2, (windowHeight - height) / 2, width, height);
            return new Rectangle(windowWidth - margin - width, windowHeight - margin - height, width, height);
        }

        /// <summary>A place in the window as a place on the controls, in their pixels (kept on them).</summary>
        public static Point ToControls(Rectangle area, Point window, int controlsWidth, int controlsHeight)
        {
            if (area.Width <= 0 || area.Height <= 0) return Point.Zero;
            var x = (window.X - area.X) * controlsWidth / area.Width;
            var y = (window.Y - area.Y) * controlsHeight / area.Height;
            return new Point(Math.Max(0, Math.Min(controlsWidth - 1, x)), Math.Max(0, Math.Min(controlsHeight - 1, y)));
        }

        private readonly int W, H;
        private bool WantedValue;
        private int Mode = Corner;
        private Texture2D Last;
        private SpriteBatch Batch;

        private readonly Queue<(int x, int y, bool down)> Touches = new Queue<(int x, int y, bool down)>();
        /// <summary>
        /// The mouse is the controls': it's over them with nothing held, or the press under way began on them. (A
        /// press that began on the game is the game's until every button is up, wherever it's dragged.)
        /// </summary>
        private bool Mine;
        private bool WasHeld;
        /// <summary>A touch is down on the controls.</summary>
        private bool Touching;
        private Point LastTouch;
        /// <summary>The wheel's turns while the mouse was the controls': left out of what the game is shown.</summary>
        private int WheelKept, LastWheel;
        private bool WheelKnown;

        public DualPreviewHost(int width, int height)
        {
            W = width;
            H = height;
        }

        // ---- ISecondScreenHost

        /// <summary>Set every update, before the UI's: the mouse is shared out for the update then.</summary>
        public bool Wanted
        {
            set
            {
                WantedValue = value;
                GameThread.NextUpdate(ShareMouse);
            }
        }
        public bool SwapWanted { set { } }
        public bool Swapped => false;
        public bool Ready => WantedValue && GameFacade.GraphicsDevice != null;
        public int Width => W;
        public int Height => H;

        public bool NextTouch(out int x, out int y, out bool down)
        {
            if (Touches.Count > 0)
            {
                var touch = Touches.Dequeue();
                x = touch.x; y = touch.y; down = touch.down;
                return true;
            }
            x = y = 0;
            down = false;
            return false;
        }

        private Rectangle Area()
        {
            var gd = GameFacade.GraphicsDevice;
            if (gd == null || !SecondScreen.Active) return Rectangle.Empty;
            return Place(gd.PresentationParameters.BackBufferWidth, gd.PresentationParameters.BackBufferHeight, W, H, Mode);
        }

        /// <summary>
        /// Game thread, once the update has read the mouse and before the UI sees it. While the mouse is the
        /// controls', its left button is a touch on them, and the game's own screen is shown a mouse that has left
        /// it: off the window (so nothing is under it, and the lot doesn't scroll as it does for a mouse at its
        /// edge), with every button up and the wheel still. (The pad's pointer is the game's alone: it can't reach
        /// another screen.)
        /// </summary>
        private void ShareMouse(UpdateState state)
        {
            if (state.NewKeys.Contains(Keys.F9)) Mode = (Mode + 1) % 3;
            var area = Area();
            var mouse = state.MouseState;
            var left = mouse.LeftButton == ButtonState.Pressed;
            var held = left || mouse.RightButton == ButtonState.Pressed || mouse.MiddleButton == ButtonState.Pressed
                || mouse.XButton1 == ButtonState.Pressed || mouse.XButton2 == ButtonState.Pressed;
            //(a press under way stays with the screen it began on, even if the controls are hidden under it)
            if (!(held && WasHeld))
                Mine = !area.IsEmpty && state.LastInputDevice != InputDevice.GamePad && area.Contains(mouse.Position);
            WasHeld = held;

            if (WheelKnown && Mine) WheelKept += mouse.ScrollWheelValue - LastWheel;
            LastWheel = mouse.ScrollWheelValue;
            WheelKnown = true;

            if (Mine && left && !area.IsEmpty)
            {
                LastTouch = ToControls(area, mouse.Position, W, H);
                Touches.Enqueue((LastTouch.X, LastTouch.Y, true));
                Touching = true;
            }
            else if (Touching)
            {
                Touches.Enqueue((LastTouch.X, LastTouch.Y, false));
                Touching = false;
            }

            if (!Mine && WheelKept == 0) return;
            var wheel = mouse.ScrollWheelValue - WheelKept;
            var shown = Mine
                ? new MouseState(-1, -1, wheel, ButtonState.Released, ButtonState.Released, ButtonState.Released,
                    ButtonState.Released, ButtonState.Released, mouse.HorizontalScrollWheelValue)
                : new MouseState(mouse.X, mouse.Y, wheel, mouse.LeftButton, mouse.MiddleButton, mouse.RightButton,
                    mouse.XButton1, mouse.XButton2, mouse.HorizontalScrollWheelValue);
            state.MouseState = shown;
            if (state.MouseStates.Count > 0) state.MouseStates[0].MouseState = shown;
        }

        /// <summary>Game thread, after the frame is drawn: the controls' image goes over it, in its place in the window.</summary>
        public void Present(Texture2D image)
        {
            if (image != null) Last = image;
            var gd = GameFacade.GraphicsDevice;
            if (gd == null || Last == null || Last.IsDisposed) return;
            var area = Area();
            if (area.IsEmpty) return;
            if (Batch == null || Batch.IsDisposed) Batch = new SpriteBatch(gd);
            gd.Viewport = new Viewport(0, 0, gd.PresentationParameters.BackBufferWidth, gd.PresentationParameters.BackBufferHeight);
            var px = TextureGenerator.GetPxWhite(gd);
            Batch.Begin(SpriteSortMode.Deferred, BlendState.Opaque, SamplerState.LinearClamp, DepthStencilState.None, RasterizerState.CullNone);
            //(a dark edge, as a device has round its screen)
            Batch.Draw(px, new Rectangle(area.X - 3, area.Y - 3, area.Width + 6, area.Height + 6), Color.Black);
            Batch.Draw(Last, area, Color.White);
            Batch.End();
        }
    }
}
