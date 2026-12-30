using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Model;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.HIT;
using Microsoft.Xna.Framework;
using Simitone.Client.Network.Coop;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using Simitone.Client.UI.Screens;
using System.Linq;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// Asks how our Sim takes what another player's Sim is about to do, while the game goes on. See <see cref="CoopReactions"/>.
    /// </summary>
    public class UICoopReaction : UIContainer
    {
        private const int PanelHeight = 122;
        private const int ButtonWidth = 190;
        private const int Gap = 12;
        private const float ButtonScale = 0.5f;

        private readonly TS1GameScreen Screen;
        private readonly CoopReactions.Waiting Asked;
        private readonly int PanelWidth;
        private float TimeLeft = 1;
        private bool Answered;

        public UICoopReaction(TS1GameScreen screen, CoopReactions.Waiting asked)
        {
            Screen = screen;
            Asked = asked;
            var count = asked.Choices.Count + 1;
            PanelWidth = System.Math.Max(460, count * ButtonWidth + (count + 1) * Gap);

            //or a click between the buttons would go to the lot
            ListenForMouse(new Rectangle(0, 0, PanelWidth, PanelHeight), (type, state) => { });

            AddLabel(asked.From.Name + ": " + asked.Action, 10, 20);
            AddLabel("How does " + asked.To.Name + " react?", 38, 15);

            var x = (PanelWidth - count * ButtonWidth - (count - 1) * Gap) / 2;
            foreach (var choice in asked.Choices) x = AddChoice(x, choice.Text, choice.Answer, choice == asked.Choices[0]);
            AddChoice(x, "Let them decide", CoopReactions.LetThemDecide, false);
            HITVM.Get().PlaySoundEvent(UISounds.CallRecieve);
        }

        public bool IsFor(CoopReactions.Waiting asked)
        {
            return asked != null && asked.From.ObjectID == Asked.From.ObjectID && asked.To.ObjectID == Asked.To.ObjectID && asked.Action == Asked.Action;
        }

        public void SetTimeLeft(float time)
        {
            TimeLeft = time;
        }

        private void AddLabel(string text, int y, int size)
        {
            var label = new UILabel();
            label.Alignment = TextAlignment.Center | TextAlignment.Middle;
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = size;
            label.CaptionStyle.Color = Color.White;
            label.Size = new Vector2(PanelWidth, 24);
            label.Position = new Vector2(0, y);
            label.Caption = text;
            Add(label);
        }

        private int AddChoice(int x, string text, byte answer, bool green)
        {
            var button = new UIBigButton(green);
            button.Caption = text;
            button.CaptionStyle.Size = 28;
            button.ScaleX = button.ScaleY = ButtonScale;
            button.Width = ButtonWidth / ButtonScale;
            button.Position = new Vector2(x, 68);
            button.OnButtonClick += (btn) =>
            {
                if (Answered) return;
                Answered = true;
                foreach (var other in GetChildren().OfType<UIBigButton>()) other.Disabled = true;
                Screen.vm.SendCommand(new CoopReactionCmd { ActorUID = Screen.vm.MyUID, From = Asked.From.ObjectID, Answer = answer });
            };
            Add(button);
            return x + ButtonWidth + Gap;
        }

        public override void Update(UpdateState state)
        {
            Position = new Vector2((Screen.ScreenWidth - PanelWidth) / 2, 96);
            base.Update(state);
        }

        public override void Draw(UISpriteBatch batch)
        {
            var white = TextureGenerator.GetPxWhite(batch.GraphicsDevice);
            DrawLocalTexture(batch, white, null, Vector2.Zero, new Vector2(PanelWidth, PanelHeight), Color.Black * 0.75f);
            DrawLocalTexture(batch, white, null, new Vector2(0, PanelHeight - 4), new Vector2(PanelWidth * MathHelper.Clamp(TimeLeft, 0, 1), 4), UIStyle.Current.ActiveSelection);
            base.Draw(batch);
        }
    }
}
