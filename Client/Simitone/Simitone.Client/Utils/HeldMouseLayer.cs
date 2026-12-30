using FSO.Common.Rendering.Framework;
using FSO.Common.Rendering.Framework.Model;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using System;
using System.Runtime.InteropServices;

namespace Simitone.Client.Utils
{
    /// <summary>
    /// Keeps the mouse position up to date while a button is held, on Linux. MonoGame asks SDL where the mouse is on
    /// the desktop, and on X11 SDL can go on giving the place where the button went down until it is let go, so
    /// nothing could be dragged: a wall ended where it started. Where the mouse is in the window stays right, so
    /// that is used instead. Draws nothing: it is a layer so that it goes before the ones that use the mouse.
    /// </summary>
    public class HeldMouseLayer : IGraphicsLayer
    {
        [DllImport("libSDL2-2.0.so.0")]
        private static extern uint SDL_GetMouseState(out int x, out int y);

        private bool Unavailable = !OperatingSystem.IsLinux();

        public void Update(UpdateState state)
        {
            var mouse = state.MouseState;
            if (Unavailable || state.TouchMode || (mouse.LeftButton == ButtonState.Released &&
                mouse.MiddleButton == ButtonState.Released && mouse.RightButton == ButtonState.Released)) return;
            int x, y;
            try
            {
                SDL_GetMouseState(out x, out y);
            }
            catch (Exception)
            {
                Unavailable = true; //no SDL under that name: leave the mouse as it is
                return;
            }
            if (x == mouse.X && y == mouse.Y) return;
            state.MouseState = new MouseState(x, y, mouse.ScrollWheelValue, mouse.LeftButton, mouse.MiddleButton,
                mouse.RightButton, mouse.XButton1, mouse.XButton2, mouse.HorizontalScrollWheelValue);
            if (state.MouseStates.Count > 0) state.MouseStates[0].MouseState = state.MouseState;
        }

        public void Initialize(GraphicsDevice device) { }
        public void PreDraw(GraphicsDevice device) { }
        public void Draw(GraphicsDevice device) { }
    }
}
