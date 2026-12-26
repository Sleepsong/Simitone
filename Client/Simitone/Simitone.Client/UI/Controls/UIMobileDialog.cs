using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Content;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Model;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Simitone.Client.UI.Controls
{
    public class UIMobileDialog : UIContainer
    {
        public UIDiagonalStripe BackStripe;
        public UIDiagonalStripe FrontStripe;

        private UILabel TitleLabel;
        private UIImage TitleBg;

        public string Caption
        {
            set { TitleLabel.Caption = value; }
        }

        public int Width;
        public int Height;
        public int ScrHeight;

        private int BaseY
        {
            get { return (int)FrontStripe.Y; }
        }

        protected bool Closing;

        /// <summary>
        /// Set for a dialog that isn't one of the game screen's dialogs but is laid out for somewhere else and added
        /// there: the size of that place, in the dialog's own units (the second screen's: see UIDualMessages).
        /// It's as wide as that, centred in its height, and leaves its parent when it closes.
        /// </summary>
        public Point? HostSize { get; private set; }

        /// <summary>The dialog has gone: it closed (and finished sliding away), or was taken away.</summary>
        public bool Gone { get; private set; }

        private float _i;
        public float InterpolatedAnimation
        {
            set
            {
                Position = new Vector2(0, (ScrHeight - Height) / 2);
                BackStripe.X = (Closing)?0:(Width * (1 - value));
                BackStripe.BodySize = new Point((int)(value * Width), ScrHeight);
                BackStripe.Y = -Position.Y;

                var t2 = Math.Max(0, value - 0.2f) / 0.8f;
                FrontStripe.X = (Closing)?(Width * (1 - t2)):0;
                FrontStripe.BodySize = new Point((int)(t2 * Width), Height);

                TitleBg.Y = 45 - 35 * t2;
                TitleLabel.Y = 15;
                TitleLabel.CaptionStyle.Color = UIStyle.Current.DialogTitle * t2;
                TitleBg.SetSize(Width, 70 * t2);
                _i = value;
                if (value == 0f && Closing) Remove();
            }

            get
            {
                return _i;
            }
        }

        public UIMobileDialog() : this(null)
        {
        }

        public UIMobileDialog(Point? hostSize) : base()
        {
            HostSize = hostSize;
            Width = hostSize?.X ?? GameFacade.Screens.CurrentUIScreen.ScreenWidth;
            ScrHeight = hostSize?.Y ?? GameFacade.Screens.CurrentUIScreen.ScreenHeight;

            BackStripe = new UIDiagonalStripe(new Point(), UIDiagonalStripeSide.LEFT, new Color(0, 70, 140) * 0.33f);
            Add(BackStripe);
            FrontStripe = new UIDiagonalStripe(new Point(), UIDiagonalStripeSide.RIGHT, UIStyle.Current.DialogBg);
            Add(FrontStripe);

            TitleBg = new UIImage(Content.Get().CustomUI.Get("dialog_title_grad.png").Get(GameFacade.GraphicsDevice));
            TitleBg.SetSize(Width, 70);
            Add(TitleBg);

            TitleLabel = new UILabel();
            TitleLabel.X = 50;
            TitleLabel.CaptionStyle = TitleLabel.CaptionStyle.Clone();
            TitleLabel.CaptionStyle.Size = 37;
            TitleLabel.CaptionStyle.Color = UIStyle.Current.DialogTitle;
            TitleLabel.Alignment = TextAlignment.Top | TextAlignment.Left;
            Add(TitleLabel);

            InterpolatedAnimation = 0f;
            GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "InterpolatedAnimation", 1f} }, TweenQuad.EaseOut);
        }

        public override void GameResized()
        {
            base.GameResized();
            TitleBg.SetSize(Width, 70);
            if (HostSize == null)
            {
                Width = GameFacade.Screens.CurrentUIScreen.ScreenWidth;
                ScrHeight = GameFacade.Screens.CurrentUIScreen.ScreenHeight;
            }
            InterpolatedAnimation = InterpolatedAnimation;
        }

        /// <summary>
        /// Lays the dialog out for somewhere else (see <see cref="HostSize"/>), or, with null, for the game's screen
        /// again: for one that has to move there, as it is, when the place it was shown goes away.
        /// </summary>
        public virtual void Rehost(Point? hostSize)
        {
            HostSize = hostSize;
            Width = hostSize?.X ?? GameFacade.Screens.CurrentUIScreen.ScreenWidth;
            ScrHeight = hostSize?.Y ?? GameFacade.Screens.CurrentUIScreen.ScreenHeight;
            InterpolatedAnimation = InterpolatedAnimation;
        }

        /// <summary>Takes the dialog away at once, wherever it's shown. (<see cref="Close"/> slides it out first.)</summary>
        public void Remove()
        {
            Gone = true;
            if (HostSize != null) Parent?.Remove(this);
            else UIScreen.RemoveDialog(this);
        }

        public void Close()
        {
            if (!Closing)
            {
                Closing = true;
                BackStripe.DiagSide = UIDiagonalStripeSide.RIGHT;
                FrontStripe.DiagSide = UIDiagonalStripeSide.LEFT;
                GameFacade.Screens.Tween.To(this, 0.3f, new Dictionary<string, float>() { { "InterpolatedAnimation", 0f } }, TweenQuad.EaseIn);
            }
        }

        public void SetHeight(int height)
        {
            Height = height;
            InterpolatedAnimation = _i;
        }
    }
}
