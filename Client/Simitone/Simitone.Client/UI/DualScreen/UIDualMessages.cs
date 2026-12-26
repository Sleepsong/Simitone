using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Simitone.Client.UI.Model;
using Simitone.Client.UI.Panels;
using System;
using System.Collections.Generic;

namespace Simitone.Client.UI.DualScreen
{
    /// <summary>
    /// The game's messages and questions with two screens. On a lot they show on the second screen, where the hands
    /// are, and leave the lot's screen clear: the alert is the game's own (<see cref="UIMobileAlert"/>: its stripes,
    /// title bar and buttons), laid out for that screen (<see cref="UIDualMessages"/>). The lot's screen shows a
    /// small marker for as long as one waits (<see cref="UIDualMessageMarker"/>), which is also what holds the game
    /// for it, as the alert itself does there: the lot takes no input, and the controller is on the alert's buttons.
    /// Anywhere else, with one screen, or for an alert that wouldn't fit there, it's shown on the game's screen as
    /// it always was.
    /// </summary>
    public static class DualMessages
    {
        /// <summary>
        /// Shows an alert, on the second screen where it can. <paramref name="prepare"/> finishes it before it shows
        /// (its icon); it can run twice, for an alert that turned out not to fit the second screen.
        /// <paramref name="alive"/>, if given, says whether whatever asked is still there to be answered (a lot that
        /// hasn't been left): once it isn't, the alert goes without an answer.
        /// </summary>
        public static UIMobileAlert Show(UIAlertOptions options, Action<UIMobileAlert> prepare = null, Func<bool> alive = null)
        {
            var layer = SecondScreen.Active ? SecondScreen.Panel?.Messages : null;
            //(typing stays with the game's screen and its keyboard)
            if (layer != null && UIDualDeck.Current != null && !options.TextEntry)
            {
                var card = new UIMobileAlert(options, layer.HostSize);
                prepare?.Invoke(card);
                if (card.Height <= layer.HostSize.Y)
                {
                    layer.Show(card);
                    UIScreen.GlobalShowDialog(new UIDualMessageMarker(card, layer, options, alive), true);
                    return card;
                }
                //(too long for that screen: on this one, which is wider)
            }
            var alert = new UIMobileAlert(options);
            prepare?.Invoke(alert);
            UIScreen.GlobalShowDialog(alert, true);
            return alert;
        }
    }

    /// <summary>
    /// The second screen's alerts, over whatever else it shows: the game's own alert, a little smaller than on the
    /// game's screen (as the Sims' pictures and actions are here), across the screen's whole width. Nothing under it
    /// can be tapped while one shows. With more than one, the latest shows, then the one before it.
    /// </summary>
    public class UIDualMessages : UIContainer
    {
        /// <summary>The alert's size here, of its size on the game's screen: its buttons come out 80 high.</summary>
        public const float CardScale = 0.8f;

        /// <summary>This screen in the alert's own units: what it's laid out for.</summary>
        public readonly Point HostSize;

        private readonly UIBlocker Blocker;
        private readonly UIContainer Holder = new UIContainer();
        private readonly List<UIMobileAlert> Cards = new List<UIMobileAlert>();

        /// <summary>A second screen of this size (in its own units) in the alert's units.</summary>
        public static Point HostSizeFor(float width, float height)
        {
            return new Point((int)Math.Ceiling(width / CardScale), (int)Math.Ceiling(height / CardScale));
        }

        public UIDualMessages(float width, float height)
        {
            HostSize = HostSizeFor(width, height);
            Blocker = new UIBlocker((int)Math.Ceiling(width), (int)Math.Ceiling(height));
            Holder.ScaleX = Holder.ScaleY = CardScale;
            Add(Holder);
        }

        public bool Showing => Cards.Count > 0;

        /// <summary>Whether an alert is (still) shown here.</summary>
        public bool Holds(UIMobileAlert alert)
        {
            return Cards.Contains(alert);
        }

        public void Show(UIMobileAlert alert)
        {
            Cards.Add(alert);
            Holder.Add(alert);
            Refresh();
        }

        /// <summary>Takes an alert off this screen as it is (to be shown on the game's, or dropped).</summary>
        public void Release(UIMobileAlert alert)
        {
            if (!Cards.Remove(alert)) return;
            Holder.Remove(alert);
            Refresh();
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            //(an answered one slides away and takes itself out of the holder)
            if (Cards.RemoveAll(x => x.Gone) > 0) Refresh();
        }

        /// <summary>The latest shows; with any, what's under them takes no touches.</summary>
        private void Refresh()
        {
            for (int i = 0; i < Cards.Count; i++) Cards[i].Visible = i == Cards.Count - 1;
            var blocking = GetChildren().Contains(Blocker);
            if (Cards.Count > 0 && !blocking) AddBefore(Blocker, Holder);
            else if (Cards.Count == 0 && blocking) Remove(Blocker);
        }
    }

    /// <summary>
    /// The lot's screen while an alert waits on the second screen: a small marker at the top, the dialogs' title bar
    /// with the alert's title and, under it, where to answer. It's one of the game screen's modal dialogs, so the
    /// game holds for the alert exactly as it does for one shown here (the lot takes no input meanwhile), and the
    /// controller is on the alert's buttons: A presses, B is No or Cancel, with the outline drawn on that screen.
    /// It goes when the alert does. If the second screen goes first, the alert moves to this one as it is.
    /// </summary>
    public class UIDualMessageMarker : UIContainer, IPadScope, IPadScopeRoots
    {
        private readonly UIMobileAlert Alert;
        private readonly UIDualMessages Host;
        private readonly Func<bool> Alive;
        private readonly string Title, Line;
        private readonly TextStyle TitleStyle, LineStyle, MarkStyle;
        private readonly DualArt Gradient = new DualArt("dialog_title_grad.png");
        private readonly DualArt Disc = new DualArt("pswitch_icon_bg.png");
        private float MarkerWidth;
        private bool Done;

        private const int TitleHeight = 34, LineHeight = 28, MarkSize = 24, Top = 12;

        public UIDualMessageMarker(UIMobileAlert alert, UIDualMessages host, UIAlertOptions options, Func<bool> alive)
        {
            Alert = alert;
            Host = host;
            Alive = alive;
            Title = options.Title ?? "";
            Line = ((options.Buttons?.Length ?? 0) > 1) ? DualText.AnswerOnOther : DualText.ReadOnOther;

            TitleStyle = TextStyle.DefaultLabel.Clone();
            TitleStyle.Size = 17;
            TitleStyle.Color = UIStyle.Current.DialogTitle;
            LineStyle = TextStyle.DefaultLabel.Clone();
            LineStyle.Size = 13;
            LineStyle.Color = UIStyle.Current.DialogText;
            MarkStyle = TextStyle.DefaultLabel.Clone();
            MarkStyle.Size = 15;
            MarkStyle.Color = UIStyle.Current.Text;
            Place();
        }

        /// <summary>At the top of the screen, in the middle: as wide as its words, within the screen.</summary>
        private void Place()
        {
            var screen = GameFacade.Screens?.CurrentUIScreen;
            var screenWidth = screen?.ScreenWidth ?? 640;
            var words = Math.Max(TitleStyle.MeasureString(Title).X + MarkSize + 32, LineStyle.MeasureString(Line).X + 24);
            MarkerWidth = Math.Max(Math.Min(260, screenWidth - 24), Math.Min(words, screenWidth - 24));
            Position = new Vector2((int)((screenWidth - MarkerWidth) / 2), Top);
        }

        // ---- the controller: this dialog's buttons are the alert's, on the other screen

        public IEnumerable<UIElement> PadRoots
        {
            get
            {
                if (!Done && Host.Holds(Alert)) yield return Alert;
            }
        }

        public UIElement PadDefaultFocus => Alert.PadDefaultFocus;

        public bool PadCancel()
        {
            return Alert.PadCancel();
        }

        public override void GameResized()
        {
            base.GameResized();
            Place();
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            if (Done) return;
            if (Alert.Gone)
            {
                //answered (or taken away by whatever asked)
                Finish();
            }
            else if (Alive != null && !Alive())
            {
                //what asked has gone (the lot was left): nothing to answer
                Host.Release(Alert);
                Finish();
            }
            else if (!SecondScreen.Active || SecondScreen.Panel?.Messages != Host || !Host.Holds(Alert))
            {
                //the second screen went (turned off, or unplugged): the alert carries on here, as the game shows it
                Host.Release(Alert);
                Alert.Visible = true;
                Alert.Rehost(null);
                UIScreen.GlobalShowDialog(Alert, true);
                Finish();
            }
        }

        private void Finish()
        {
            Done = true;
            UIScreen.RemoveDialog(this);
        }

        /// <summary>Taken away with the screen's other dialogs (the screen changed): its alert goes with it.</summary>
        public override void Removed()
        {
            if (!Done)
            {
                Done = true;
                Host.Release(Alert);
            }
            base.Removed();
        }

        public override void Draw(UISpriteBatch batch)
        {
            //(of several waiting, only the one that shows over there)
            if (!Visible || Done || !Alert.Visible) return;
            var gradient = Gradient.Get();
            if (gradient != null)
                DrawLocalTexture(batch, gradient, null, Vector2.Zero, new Vector2(MarkerWidth / gradient.Width, TitleHeight / (float)gradient.Height));
            //the mark stage 1 gave a Sim in need: their picture's disc, small, in the colour of money going out
            var disc = Disc.Get();
            var markAt = new Vector2(8, (TitleHeight - MarkSize) / 2);
            if (disc != null)
                DrawLocalTexture(batch, disc, null, markAt, new Vector2(MarkSize / (float)disc.Width, MarkSize / (float)disc.Height), UIStyle.Current.NegMoney);
            DrawLocalString(batch, "!", Vector2.Zero, MarkStyle, new Rectangle((int)markAt.X, (int)markAt.Y, MarkSize, MarkSize),
                TextAlignment.Center | TextAlignment.Middle);
            var titleLeft = (int)markAt.X + MarkSize + 8;
            var titleRoom = (int)MarkerWidth - titleLeft - 12;
            DrawLocalString(batch, TitleStyle.TruncateToWidth(Title, titleRoom), Vector2.Zero, TitleStyle,
                new Rectangle(titleLeft, 0, titleRoom, TitleHeight), TextAlignment.Left | TextAlignment.Middle);

            var px = TextureGenerator.GetPxWhite(batch.GraphicsDevice);
            DrawLocalTexture(batch, px, null, new Vector2(0, TitleHeight), new Vector2(MarkerWidth, LineHeight), UIStyle.Current.DialogBg);
            DrawLocalString(batch, LineStyle.TruncateToWidth(Line, (int)MarkerWidth - 24), Vector2.Zero, LineStyle,
                new Rectangle(12, TitleHeight, (int)MarkerWidth - 24, LineHeight), TextAlignment.Left | TextAlignment.Middle);
        }
    }
}
