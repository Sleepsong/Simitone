using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.Model;
using Microsoft.Xna.Framework;
using Simitone.Client.Network.Coop;
using Simitone.Client.UI.Screens;
using System.Collections.Generic;
using System.Diagnostics;

namespace Simitone.Client.UI.Panels
{
    /// <summary>
    /// The optional counters in the top right corner: frames drawn per second, and how long the other co-op players'
    /// games take to answer (there and back).
    /// </summary>
    public class UICounters : UIContainer
    {
        private const double Interval = 0.5; //seconds between updates, so they can be read
        private const int LabelWidth = 700;

        private readonly UIScreen Screen;
        private readonly UILabel Shadow;
        private readonly UILabel Label;
        private readonly Stopwatch Timer = Stopwatch.StartNew();
        private int Frames;
        private double Fps;

        public UICounters(UIScreen screen)
        {
            Screen = screen;
            Shadow = NewLabel(new Vector2(1, 1), Color.Black * 0.7f);
            Label = NewLabel(Vector2.Zero, Color.White);
        }

        private UILabel NewLabel(Vector2 position, Color color)
        {
            var label = new UILabel();
            label.Alignment = TextAlignment.Right | TextAlignment.Top;
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = 14;
            label.CaptionStyle.Color = color;
            label.Size = new Vector2(LabelWidth, 24);
            label.Position = position;
            Add(label);
            return label;
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            //the neighbourhood has its buttons in this corner
            var right = ((Screen as TS1GameScreen)?.InLot ?? true) ? 12 : 124;
            Position = new Vector2(Screen.ScreenWidth - LabelWidth - right, 6);
            var time = Timer.Elapsed.TotalSeconds;
            if (time < Interval && Label.Caption != "") return;
            if (time >= Interval)
            {
                Fps = Frames / time;
                Frames = 0;
                Timer.Restart();
            }
            Label.Caption = Shadow.Caption = Text();
        }

        private string Text()
        {
            var parts = new List<string>();
            if (GlobalSettings.Default.ShowPing) parts.AddRange(CoopManager.Pings());
            if (GlobalSettings.Default.ShowFPS) parts.Add(Fps.ToString("0") + " FPS");
            return string.Join("    ", parts);
        }

        public override void Draw(UISpriteBatch batch)
        {
            Frames++;
            base.Draw(batch);
        }
    }
}
