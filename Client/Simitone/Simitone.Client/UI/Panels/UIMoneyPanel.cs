using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using Simitone.Client.UI.Model;
using Simitone.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using FSO.Common.Rendering.Framework.Model;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework;
using FSO.Content;

namespace Simitone.Client.UI.Panels
{
    public class UIMoneyPanel : UIContainer
    {
        public int LastMoney = 0;
        /// <summary>
        /// Where a change in the money shows, and where it drifts to as it fades: up from the panel by default. (At the
        /// top of the second screen there's nothing above to drift into, so there it shows beside the money.)
        /// </summary>
        public Vector2 ChangeFrom = new Vector2(0, -20);
        public Vector2 ChangeTo = new Vector2(0, -50);
        public FSO.Client.UI.Framework.TextAlignment ChangeAlignment = FSO.Client.UI.Framework.TextAlignment.Right | FSO.Client.UI.Framework.TextAlignment.Middle;
        private TS1GameScreen Game;
        private UILabel MoneyLabel;
        private Texture2D Bg;

        public UIMoneyPanel(TS1GameScreen game) : base()
        {
            Game = game;
            LastMoney = GetMoney();

            MoneyLabel = new UILabel();
            MoneyLabel.CaptionStyle = MoneyLabel.CaptionStyle.Clone();
            MoneyLabel.CaptionStyle.Size = 15;
            MoneyLabel.CaptionStyle.Color = UIStyle.Current.Text;
            MoneyLabel.Alignment = FSO.Client.UI.Framework.TextAlignment.Center | FSO.Client.UI.Framework.TextAlignment.Middle;
            MoneyLabel.Size = new Microsoft.Xna.Framework.Vector2(128, 24);
            Add(MoneyLabel);

            Bg = Content.Get().CustomUI.Get("money_bg.png").Get(GameFacade.GraphicsDevice);

            UpdateMoneyDisplay();
        }

        public void DisplayChange(int change)
        {
            var newLabel = new UILabel();
            newLabel.Position = ChangeFrom;
            newLabel.CaptionStyle = MoneyLabel.CaptionStyle.Clone();
            newLabel.CaptionStyle.Size = 15;
            newLabel.CaptionStyle.Color = (change > 0) ? UIStyle.Current.PosMoney : UIStyle.Current.NegMoney;
            newLabel.Alignment = ChangeAlignment;
            newLabel.Size = new Microsoft.Xna.Framework.Vector2(128, 24);

            newLabel.Caption = ((change > 0) ? "+" : "-") + "§" + Math.Abs(change);
            Add(newLabel);

            GameFacade.Screens.Tween.To(newLabel, 1.5f, new Dictionary<string, float>() { { "X", ChangeTo.X }, { "Y", ChangeTo.Y }, { "Opacity", 0 } });
            GameThread.SetTimeout(() => { Remove(newLabel); }, 1500);
        }

        private void UpdateMoneyDisplay()
        {
            MoneyLabel.Caption = "§" + LastMoney.ToString("##,#0");
        }

        private int GetMoney()
        {
            return Game.ActiveFamily?.Budget ?? 0;
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            Visible = Game.LotControl.ActiveEntity != null;
            var money = GetMoney();
            if (LastMoney != money)
            {
                DisplayChange(money - LastMoney);
                LastMoney = money;
                UpdateMoneyDisplay();
            }
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            DrawLocalTexture(batch, Bg, new Rectangle(0, 0, 12, 24), Vector2.Zero, Vector2.One, UIStyle.Current.Bg);
            DrawLocalTexture(batch, Bg, new Rectangle(12, 0, 12, 24), new Vector2(12, 0), new Vector2(8.666667f, 1), UIStyle.Current.Bg);
            DrawLocalTexture(batch, Bg, new Rectangle(24, 0, 12, 24), new Vector2(116, 0), Vector2.One, UIStyle.Current.Bg);
            base.Draw(batch);
        }
    }
}
