using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Model;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.HIT;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Simitone.Client.Network.Coop;
using Simitone.Client.UI.Model;
using Simitone.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.UI.Controls
{
    /// <summary>
    /// Text chat between co-op players. T opens a line to type on, Enter sends it and Escape closes it. What was said
    /// stays up for a while, and all that fits is shown again while typing.
    /// </summary>
    public class UICoopChat : UIContainer
    {
        private const double ShownFor = 15; //seconds
        private const int LinesShown = 5;
        private const int LinesTyping = 9;
        private const int LineHeight = 22;
        private const int BoxHeight = 34;
        private const int Left = 24;

        private static UICoopChat Current;
        private static string Draft = ""; //kept if the line is closed without sending, or goes with its screen
        private static TimeSpan ClosedAt;

        private readonly TextStyle Style;
        private readonly List<UILabel> Labels = new List<UILabel>();
        private string LabelsShown;
        private UITextBox Box;
        private int LineWidth;
        private int LastCount;

        /// <summary>Whether the keys pressed in this frame were for the chat, Escape above all.</summary>
        public static bool HasKeys(UpdateState state)
        {
            return Current != null && (Current.Box != null || ClosedAt == state.Time.TotalGameTime);
        }

        /// <summary>Keeps the chat on whichever screen is showing while there is someone to talk to. Called once a frame.</summary>
        public static void Attend(UIScreen screen)
        {
            var wanted = CoopManager.CanChat && (screen is TS1GameScreen || screen is TS1CASScreen);
            if (Current != null && (!wanted || Current.Parent != screen))
            {
                Current.CloseBox();
                Current.Parent?.Remove(Current);
                Current = null;
            }
            if (!wanted) return;
            if (Current == null)
            {
                Current = new UICoopChat();
                screen.Add(Current);
                return;
            }
            //panels that opened since would cover it. Not while typing: taking it off the screen would end that
            var children = screen.GetChildren();
            if (Current.Box == null && children.Skip(children.IndexOf(Current) + 1).Any(x => !(x is UILabel) && !(x is UICoopPointers)))
            {
                screen.Remove(Current);
                screen.Add(Current);
            }
        }

        private UICoopChat()
        {
            Style = TextStyle.DefaultLabel.Clone();
            Style.Size = 13;
            LastCount = CoopManager.ChatCount;
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            var focus = state.InputManager.GetFocus();
            if (Box == null)
            {
                if (!UITyping.Active(state) && state.NewKeys.Contains(Keys.T) && !state.CtrlDown) OpenBox(state);
            }
            else if (focus != Box || state.NewKeys.Contains(Keys.Escape))
            {
                if (focus == Box) state.InputManager.SetFocus(null);
                ClosedAt = state.Time.TotalGameTime;
                CloseBox();
            }
            if (LastCount != CoopManager.ChatCount)
            {
                LastCount = CoopManager.ChatCount;
                HITVM.Get().PlaySoundEvent(UISounds.Click);
            }
            ShowLines();
        }

        private void OpenBox(UpdateState state)
        {
            var background = TextureGenerator.GetPxWhite(GameFacade.GraphicsDevice);
            Box = new UITextBox();
            Box.MaxChars = CoopManager.MaxChatLength;
            Box.SetBackgroundTexture(background, 0, 0, 0, 0);
            Box.FrameColor = Color.Transparent;
            Box.TextMargin = new Rectangle(10, 7, 10, 5);
            Box.TextStyle = Style.Clone();
            Box.TextStyle.Color = Color.Black;
            Box.CurrentText = Draft;
            Box.SelectionToEnd();
            Box.OnEnterPress += (box) =>
            {
                CoopManager.SendChat(Box.CurrentText);
                Draft = "";
                Box.CurrentText = "";
                state.InputManager.SetFocus(null); //closes it, in Update
            };
            Add(Box);
            //the T that opened it is not part of the message
            GameThread.NextUpdate(x => { if (Box != null) x.InputManager.SetFocus(Box); });
            state.InputManager.SetFocus(Box);
        }

        private void CloseBox()
        {
            if (Box == null) return;
            Draft = Box.CurrentText;
            Remove(Box);
            Box = null;
        }

        private struct Line
        {
            public string Name; //on the first line of a message
            public Color Colour;
            public string Text;
        }

        private void ShowLines()
        {
            var screen = GameFacade.Screens.CurrentUIScreen;
            LineWidth = Math.Min(460, screen.ScreenWidth - Left * 2);
            var bottom = Math.Max(200, screen.ScreenHeight - 320); //clear of the control panel on a lot
            if (Box != null)
            {
                Box.Position = new Vector2(Left, bottom);
                Box.SetSize(LineWidth, BoxHeight);
            }

            var lines = new List<Line>();
            foreach (var said in CoopManager.Chat)
            {
                if (Box != null || said.Time > DateTime.UtcNow.AddSeconds(-ShownFor)) Wrap(said, lines);
            }
            var most = (Box != null) ? LinesTyping : LinesShown;
            if (lines.Count > most) lines.RemoveRange(0, lines.Count - most);

            var key = bottom + "|" + LineWidth + "|" + string.Join("\n", lines.Select(x => x.Name + "\t" + x.Text));
            if (key == LabelsShown) return;
            LabelsShown = key;
            foreach (var label in Labels) Remove(label);
            Labels.Clear();
            for (int i = 0; i < lines.Count; i++)
            {
                var at = new Vector2(Left, bottom - 8 - (lines.Count - i) * LineHeight);
                if (lines[i].Name != null)
                {
                    AddLabel(lines[i].Name, at, lines[i].Colour);
                    at.X += NameWidth(lines[i].Name);
                }
                else at.X += Indent;
                AddLabel(lines[i].Text, at, Color.White);
            }
        }

        private const int Indent = 16; //of the second line of a message, and any more

        private float NameWidth(string name)
        {
            return Style.MeasureString(name).X + 8;
        }

        private void Wrap(CoopChatLine said, List<Line> lines)
        {
            var line = new Line { Name = said.Name + ":", Colour = said.Colour, Text = "" };
            var room = LineWidth - NameWidth(line.Name);
            foreach (var word in said.Text.Split(' '))
            {
                var rest = word;
                while (true)
                {
                    var longer = (line.Text == "") ? rest : line.Text + " " + rest;
                    if (Style.MeasureString(longer).X <= room)
                    {
                        line.Text = longer;
                        break;
                    }
                    if (line.Text == "")
                    {
                        //a word too long for a line of its own
                        var fits = rest.Length;
                        while (fits > 1 && Style.MeasureString(rest.Substring(0, fits)).X > room) fits--;
                        if (fits < rest.Length && char.IsHighSurrogate(rest[fits - 1]) && fits > 1) fits--;
                        line.Text = rest.Substring(0, fits);
                        rest = rest.Substring(fits);
                        if (rest == "") break;
                    }
                    lines.Add(line);
                    line = new Line { Text = "" };
                    room = LineWidth - Indent;
                }
            }
            lines.Add(line);
        }

        private void AddLabel(string text, Vector2 at, Color colour)
        {
            for (int i = 0; i < 2; i++)
            {
                var label = new UILabel();
                label.CaptionStyle = Style.Clone();
                label.CaptionStyle.Color = (i == 0) ? Color.Black * 0.8f : colour;
                label.Alignment = TextAlignment.Left | TextAlignment.Top;
                label.Size = new Vector2(LineWidth, LineHeight);
                label.Position = at + ((i == 0) ? new Vector2(1, 1) : Vector2.Zero);
                label.Caption = text;
                Labels.Add(label);
                Add(label);
            }
        }
    }
}
