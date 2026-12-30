using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Model;

namespace Simitone.Client.UI.Controls
{
    /// <summary>A small padlock, over the speed button that the host has locked the game to.</summary>
    public class UISpeedLock : UIElement
    {
        private static readonly Rectangle[] Shape = new Rectangle[]
        {
            new Rectangle(2, 0, 5, 2), //the shackle
            new Rectangle(1, 1, 2, 4),
            new Rectangle(6, 1, 2, 4),
            new Rectangle(0, 5, 9, 7)
        };

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var white = TextureGenerator.GetPxWhite(batch.GraphicsDevice);
            foreach (var part in Shape)
                DrawLocalTexture(batch, white, null, new Vector2(part.X - 1, part.Y - 1), new Vector2(part.Width + 2, part.Height + 2), Color.Black * 0.6f);
            foreach (var part in Shape)
                DrawLocalTexture(batch, white, null, new Vector2(part.X, part.Y), new Vector2(part.Width, part.Height), Color.Gold);
            DrawLocalTexture(batch, white, null, new Vector2(4, 7), new Vector2(1, 3), Color.Black);
        }
    }
}
