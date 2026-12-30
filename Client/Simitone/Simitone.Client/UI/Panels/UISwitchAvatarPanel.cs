using FSO.Client.UI.Framework;
using FSO.SimAntics;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Xna.Framework.Graphics;
using FSO.Content;
using Simitone.Client.UI.Model;
using FSO.Client;
using Microsoft.Xna.Framework;
using FSO.SimAntics.NetPlay.Model.Commands;
using FSO.Common.Utils;
using FSO.Common.Rendering.Framework.Model;

using Simitone.Client.Network.Coop;

namespace Simitone.Client.UI.Panels
{
    public class UISwitchAvatarPanel : UIContainer
    {
        private TS1GameScreen Game;
        private Texture2D Bg;
        public event Action OnEnd;
        private readonly Dictionary<short, UIAvatarSelectButton> Buttons = new Dictionary<short, UIAvatarSelectButton>(); //co-op, by object ID
        public UISwitchAvatarPanel(TS1GameScreen screen)
        {
            Game = screen;
            Bg = Content.Get().CustomUI.Get("pswitch_bg.png").Get(GameFacade.GraphicsDevice);
            
            var familyMembers = Game.vm.Context.ObjectQueries.Avatars.Where(x => Game.IsPlayable(x));
            var coop = Game.IsCoopGuest || Game.HasCoopGuests;
            int i = 0;
            foreach (var fam in familyMembers)
            {
                var btn = new UIAvatarSelectButton(UIIconCache.GetObject(fam));
                btn.Name = fam.Name;
                if (coop) Buttons[fam.ObjectID] = btn;
                else if (fam.PersistID > 0) btn.Outlined = true;
                btn.Opacity = 0f;
                var id = fam.ObjectID;
                btn.OnButtonClick += (b) => { Select(id); };
                btn.Y = 54;
                GameFacade.Screens.Tween.To(btn, 0.3f, new Dictionary<string, float>() { { "X", 185 + (i++) * 100 }, { "Opacity", 1f } }, TweenQuad.EaseOut);
                Add(btn);
            }
        }

        /// <summary>
        /// Co-op: says who is playing whom, which can change while this is open. Another player's Sim is shown, but
        /// cannot be taken.
        /// </summary>
        private void ShowPlayers()
        {
            foreach (var pair in Buttons)
            {
                var sim = Game.vm?.GetObjectById(pair.Key);
                if (sim == null) continue;
                var btn = pair.Value;
                var player = Game.CoopPlayerOf(sim);
                btn.Outlined = player != 0;
                btn.OutlineColor = UICoopPointers.ColourFor(player);
                btn.Player = (player == 0) ? null : (player == Game.vm.MyUID) ? "You" : CoopManager.PlayerName(player);
                btn.Disabled = !Game.CanControl(sim);
            }
        }

        public override void Update(UpdateState state)
        {
            ShowPlayers();
            base.Update(state);
        }

        private void Select(short selected)
        {
            Game.vm.SendCommand(new VMNetChangeControlCmd() { TargetID = selected });
            Kill();
        }

        public void Kill()
        {
            foreach (var child in Children)
            {
                GameFacade.Screens.Tween.To(child, 0.3f, new Dictionary<string, float>() { { "Opacity", 0f } }, TweenQuad.EaseOut);
            }
            GameFacade.Screens.Tween.To(this, 0.3f, new Dictionary<string, float>() { { "Opacity", 0f } }, TweenQuad.EaseOut);
            OnEnd?.Invoke();
            GameThread.SetTimeout(() => Parent.Remove(this), 300);
        }

        public override void Draw(UISpriteBatch batch)
        {
            DrawLocalTexture(batch, Bg, new Rectangle(0, 0, Bg.Width / 2, Bg.Height), new Vector2(60, 0));
            DrawLocalTexture(batch, Bg, new Rectangle(Bg.Width / 2, 0, Bg.Width / 2, Bg.Height), new Vector2(60 + Bg.Width / 2, 0), new Vector2(12, 1));
            base.Draw(batch);
        }
    }

    public class UIAvatarSelectButton : UIElasticButton
    {
        public Texture2D Icon;
        public Texture2D Outline;
        public bool Outlined;
        public Color? OutlineColor;
        public string Name;
        public string Player; //co-op: who is playing this Sim
        public TextStyle Style;

        public UIAvatarSelectButton(Texture2D icon) : base(Content.Get().CustomUI.Get("pswitch_icon_bg.png").Get(GameFacade.GraphicsDevice))
        {
            Icon = icon;
            Outline = Content.Get().CustomUI.Get("pswitch_icon_sel.png").Get(GameFacade.GraphicsDevice);
            Style = TextStyle.DefaultLabel.Clone();
            Style.Color = Color.White;
        }

        public override void Draw(UISpriteBatch SBatch)
        {
            DrawLocalTexture(SBatch, Texture, null, new Vector2(Texture.Width, Texture.Height) / -2, Vector2.One, new Color(104, 164, 184, 255));
            if (Icon != null) DrawLocalTexture(SBatch, Icon, null, new Vector2(Icon.Width, Icon.Height) / -2, Vector2.One, Color.White * (Disabled ? 0.45f : 1f));
            if (Outlined) DrawLocalTexture(SBatch, Outline, null, new Vector2(Outline.Width, Outline.Height) / -2, Vector2.One, OutlineColor ?? UIStyle.Current.ActiveSelection);
            if (Name != null)
            {
                Style.Size = 10;
                var size = Style.MeasureString(Name);
                Style.Size = (int)Math.Min(15, Math.Max(8, (100 / size.X) * 10));
                var name2 = Style.TruncateToWidth(Name, 100);
                DrawLocalString(SBatch, name2, new Vector2(0, Texture.Height / 2 + 16), Style, new Rectangle(0, 0, 1, 1), TextAlignment.Center | TextAlignment.Middle);
                if (Player != null)
                {
                    Style.Size = 11;
                    var colour = Style.Color;
                    var player = Style.TruncateToWidth(Player, 96);
                    var above = new Vector2(0, Texture.Height / -2 - 22); //over the edge of the panel, so it needs a shadow
                    Style.Color = Color.Black * 0.75f;
                    DrawLocalString(SBatch, player, above + new Vector2(1, 1), Style, new Rectangle(0, 0, 1, 1), TextAlignment.Center | TextAlignment.Middle);
                    Style.Color = OutlineColor ?? colour;
                    DrawLocalString(SBatch, player, above, Style, new Rectangle(0, 0, 1, 1), TextAlignment.Center | TextAlignment.Middle);
                    Style.Color = colour;
                }
            }
        }
    }
}
