using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Model;
using FSO.Common.Rendering.Framework.IO;
using FSO.Common.Rendering.Framework.Model;
using FSO.Content;
using FSO.HIT;
using FSO.SimAntics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using Simitone.Client.UI.Panels;
using Simitone.Client.UI.Panels.LiveSubpanels;
using Simitone.Client.UI.Screens;
using System;
using System.Collections.Generic;

namespace Simitone.Client.UI.DualScreen
{
    /// <summary>
    /// Options mode on the second screen: one panel, left of the floor and walls, under a title bar.
    /// - Options' buttons, the main panel's own (<see cref="UIMainPanel.OptionFuncs"/>: save, the neighbourhood,
    ///   quit, settings) and Free Will, each a ring with its name under it. What they open (the settings, the
    ///   question before leaving) is the game's own: the settings on the main screen, the question here, as the
    ///   lot's are (DualMessages). Save shows that it has.
    /// - Under them, Controls: the controller's buttons, a mode at a time (any mode, live, buy and build), in the
    ///   look of the hints the main screen shows for the pad, and a switch for those hints. With the list here
    ///   they can be turned off, to leave the lot's screen clear (GlobalSettings.DualScreenHints).
    /// The main screen's own Options panel stays closed (UISimitoneFrontend). The pad is on these buttons for as
    /// long as the mode lasts: the d-pad moves, A presses, B goes back from the list and then to live mode (see
    /// <see cref="UIDualDeck.PadUpdate"/>).
    /// </summary>
    public class UIDualOptions : UIContainer
    {
        private readonly DualLayout Layout;
        private readonly UIDualTitle Title;
        private readonly UIContainer OptionsPage = new UIContainer();
        private readonly UIContainer ControlsPage = new UIContainer();

        private readonly List<OptionButton> Options = new List<OptionButton>();
        private OptionButton SaveOption, FreeWillOption;
        private string SaveName;
        private float SavedFor; //seconds left of Save's name reading "Saved"
        private bool? FreeWillShown;
        private const string SaveIcon = "opt_save.png";

        private readonly UIDualSwitch[] Tabs;
        private readonly UIDualSwitch Hints;
        private readonly ControlsList List;
        private int Section;

        public UIDualOptions(TS1GameScreen game, DualLayout layout)
        {
            Layout = layout;
            var ui = Content.Get().CustomUI;
            var gd = GameFacade.GraphicsDevice;

            Add(new UIDualBand(layout.OptionsPanel));
            Title = new UIDualTitle(layout.OptionsTitle.Width, layout.OptionsTitle.Height);
            Title.Position = new Vector2(layout.OptionsTitle.X, layout.OptionsTitle.Y);
            Add(Title);
            Add(OptionsPage);
            Add(ControlsPage);

            // --- the options, in a row: the main panel's, then Free Will
            var funcs = game.Frontend?.MainPanel?.OptionFuncs() ?? new UICatFunc[0];
            var count = funcs.Length + 1;
            for (int i = 0; i < count; i++)
            {
                var func = (i < funcs.Length) ? funcs[i] : null;
                var option = new OptionButton(ui.Get(func?.IconName ?? UIMainPanel.FreeWillIcon).Get(gd), layout.Option(i, count));
                if (func != null)
                {
                    option.Name = func.Name;
                    option.Pressed = () =>
                    {
                        //(not under a dialog on the game's screen: a second tap would open the settings twice)
                        if (GameFacade.Screens.HasModalDialog) return;
                        func.Func();
                        if (option == SaveOption) SavedFor = 2f;
                    };
                    if (func.IconName == SaveIcon)
                    {
                        SaveOption = option;
                        SaveName = func.Name;
                    }
                }
                else
                {
                    FreeWillOption = option;
                    option.Pressed = UIMainPanel.ToggleFreeWill;
                }
                OptionsPage.Add(option);
                Options.Add(option);
            }
            var controls = new UIDualButton(DualText.Controls, layout.ControlsButton);
            controls.OnButtonClick += (b) => ShowControls(true);
            OptionsPage.Add(controls);

            // --- the controller's buttons: the parts of the list along the top, the list, then Back and the hints
            var sections = DualText.ControlSections;
            Tabs = new UIDualSwitch[sections.Length];
            for (int i = 0; i < sections.Length; i++)
            {
                var section = i;
                var tab = new UIDualSwitch(sections[i], layout.ControlsTab(i, sections.Length));
                tab.OnButtonClick += (b) => ShowSection(section);
                ControlsPage.Add(tab);
                Tabs[i] = tab;
            }
            var listArea = layout.ControlsList;
            List = new ControlsList(listArea.Width, listArea.Height);
            List.Position = new Vector2(listArea.X, listArea.Y);
            ControlsPage.Add(List);

            var back = new UIDualButton(DualText.Back, layout.ControlsBack);
            back.OnButtonClick += (b) => ShowControls(false);
            ControlsPage.Add(back);

            var hintsLabel = new UILabel();
            hintsLabel.CaptionStyle = hintsLabel.CaptionStyle.Clone();
            hintsLabel.CaptionStyle.Size = 14;
            hintsLabel.CaptionStyle.Color = UIStyle.Current.Text;
            hintsLabel.Alignment = TextAlignment.Right | TextAlignment.Middle;
            hintsLabel.Position = new Vector2(layout.HintsLabel.X, layout.HintsLabel.Y);
            hintsLabel.Size = new Vector2(layout.HintsLabel.Width, layout.HintsLabel.Height);
            hintsLabel.Caption = DualText.HintsLabel;
            ControlsPage.Add(hintsLabel);
            Hints = new UIDualSwitch(DualText.Off, layout.HintsSwitch);
            Hints.Tooltip = DualText.HintsLabel;
            Hints.OnButtonClick += (b) =>
            {
                var settings = GlobalSettings.Default;
                settings.DualScreenHints = !settings.DualScreenHints;
                settings.Save();
            };
            ControlsPage.Add(Hints);

            ShowSection(0);
            ShowControls(false);
        }

        /// <summary>The list of the controller's buttons shows, in place of the options.</summary>
        public bool ShowingControls => ControlsPage.Visible;

        private void ShowControls(bool show)
        {
            ControlsPage.Visible = show;
            OptionsPage.Visible = !show;
            Title.Caption = show ? DualText.Controls : DualText.Options;
        }

        private void ShowSection(int section)
        {
            Section = section;
            for (int i = 0; i < Tabs.Length; i++) Tabs[i].On = i == section;
            List.Show(section);
        }

        /// <summary>Where the pad starts: on the first option, or on the showing part of the list's button.</summary>
        public UIElement PadDefaultFocus => ShowingControls ? (UIElement)Tabs[Section] : ((Options.Count > 0) ? Options[0] : null);

        /// <summary>The pad's B: from the list back to the options. False from the options (it leaves the mode).</summary>
        public bool PadBack()
        {
            if (!ShowingControls) return false;
            ShowControls(false);
            return true;
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            //(the controller is read for the game's screen; this screen's own state hasn't got it)
            List.Pad = GameFacade.LastUpdateState?.Pad ?? state.Pad;

            if (SavedFor > 0) SavedFor -= (float)state.Time.ElapsedGameTime.TotalSeconds;
            if (SaveOption != null) SaveOption.Name = (SavedFor > 0) ? DualText.Saved : SaveName;

            var freeWill = VM.FreeWillEnabled;
            if (FreeWillOption != null && FreeWillShown != freeWill)
            {
                FreeWillShown = freeWill;
                FreeWillOption.Name = DualText.FreeWill(freeWill);
                FreeWillOption.NameColor = freeWill ? UIStyle.Current.Text : UIStyle.Current.NegMoney; //(as the main panel has it)
            }

            var hints = GlobalSettings.Default.DualScreenHints;
            if (Hints.On != hints || Hints.Caption != (hints ? DualText.On : DualText.Off))
            {
                Hints.On = hints;
                Hints.Caption = hints ? DualText.On : DualText.Off;
            }
        }

        /// <summary>
        /// An option: the main panel's ring and icon at the top of its place, its name under it, and the whole place
        /// to tap (or for the pad to stop on).
        /// </summary>
        private class OptionButton : UICatButton, IPadNavigable
        {
            public string Name = "";
            public Color NameColor = UIStyle.Current.Text;
            public Action Pressed;
            private readonly Rectangle Place; //around the icon's corner
            private readonly TextStyle Style;

            public OptionButton(Texture2D icon, Rectangle area) : base(icon)
            {
                // the ring is 75 across, drawn 5 out all round the 65 unit icon
                Position = new Vector2(area.X + (area.Width - 65) / 2, area.Y + 5);
                Place = new Rectangle(area.X - (int)Position.X, area.Y - (int)Position.Y, area.Width, area.Height);
                ClickHandler.Region = Place;
                OnButtonClick += (b) => Pressed?.Invoke();
                Style = TextStyle.DefaultLabel.Clone();
                Style.Size = 13;
            }

            public bool PadFocusable => Visible && !Disabled;
            public Rectangle PadBounds => Place;
            public bool PadMove(PadDirection direction) => false;

            public void PadActivate()
            {
                HITVM.Get()?.PlaySoundEvent(UISounds.Click);
                Pressed?.Invoke();
            }

            public override Rectangle GetBounds() => Place;

            public override void Draw(UISpriteBatch batch)
            {
                if (!Visible) return;
                base.Draw(batch);
                Style.Color = NameColor;
                var text = Name ?? "";
                var room = new Rectangle(Place.X + 2, 75 + 1, Place.Width - 4, DualLayout.OptionHeight - 75 - 6);
                //(two lines at most: a name too long for one is split at a space near its middle)
                if (Style.MeasureString(text).X > room.Width && text.IndexOf('\n') < 0)
                {
                    var middle = text.Length / 2;
                    var split = -1;
                    for (int i = 0; i < text.Length; i++)
                    {
                        if (text[i] == ' ' && (split < 0 || Math.Abs(i - middle) < Math.Abs(split - middle))) split = i;
                    }
                    if (split > 0) text = text.Substring(0, split) + "\n" + text.Substring(split + 1);
                }
                var lines = text.Split('\n');
                var lineHeight = 17;
                for (int i = 0; i < lines.Length && i < 2; i++)
                {
                    var line = Style.TruncateToWidth(lines[i], room.Width);
                    DrawLocalString(batch, line, Vector2.Zero, Style, new Rectangle(room.X, room.Y + i * lineHeight, room.Width, lineHeight),
                        TextAlignment.Center | TextAlignment.Middle);
                }
            }
        }

        /// <summary>
        /// The controller's buttons and what each does, on the panel the pad's hints have on the main screen (near
        /// white, with the same glyphs for the pad in use), a line each.
        /// </summary>
        private class ControlsList : UIElement
        {
            public GamePadInput Pad;
            private readonly int ListW, ListH;
            private readonly int MostLines;
            private DualText.ControlLine[] Lines = new DualText.ControlLine[0];
            private PadPrompt[][] Glyphs = new PadPrompt[0][];
            private TextStyle Style;
            private const float GlyphSize = 22f;
            private const int GlyphLeft = 14, DoesLeft = 80;

            public ControlsList(int width, int height)
            {
                ListW = width;
                ListH = height;
                foreach (var part in DualText.ControlLines) MostLines = Math.Max(MostLines, part.Length);
            }

            public void Show(int section)
            {
                Lines = DualText.ControlLines[Math.Max(0, Math.Min(DualText.ControlLines.Length - 1, section))];
                Glyphs = new PadPrompt[Lines.Length][];
                for (int i = 0; i < Lines.Length; i++) Glyphs[i] = Parse(Lines[i].Buttons);
            }

            /// <summary>A line's buttons, from their names in <see cref="DualText.ControlLine.Buttons"/>.</summary>
            private static PadPrompt[] Parse(string buttons)
            {
                var result = new List<PadPrompt>();
                foreach (var name in (buttons ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    switch (name)
                    {
                        case "LS": result.Add(PadPrompt.For(PadStick.Left, null)); break;
                        case "RS": result.Add(PadPrompt.For(PadStick.Right, null)); break;
                        case "DPAD": result.Add(PadPrompt.For(PadStick.DPad, null)); break;
                        case "A": result.Add(PadPrompt.Of(PadAction.Confirm, null)); break;
                        case "B": result.Add(PadPrompt.Of(PadAction.Cancel, null)); break;
                        case "X": result.Add(PadPrompt.Of(PadAction.FaceLeft, null)); break;
                        case "Y": result.Add(PadPrompt.Of(PadAction.FaceTop, null)); break;
                        case "LB": result.Add(PadPrompt.Of(PadAction.ShoulderLeft, null)); break;
                        case "RB": result.Add(PadPrompt.Of(PadAction.ShoulderRight, null)); break;
                        case "LT": result.Add(PadPrompt.Of(PadAction.TriggerLeft, null)); break;
                        case "RT": result.Add(PadPrompt.Of(PadAction.TriggerRight, null)); break;
                        case "SELECT": result.Add(PadPrompt.Of(PadAction.Select, null)); break;
                        case "START": result.Add(PadPrompt.Of(PadAction.Start, null)); break;
                        case "L3": result.Add(PadPrompt.Of(PadAction.LeftStickClick, null)); break;
                        case "R3": result.Add(PadPrompt.Of(PadAction.RightStickClick, null)); break;
                    }
                }
                return result.ToArray();
            }

            public override void Draw(UISpriteBatch batch)
            {
                if (!Visible) return;
                if (Style == null)
                {
                    Style = TextStyle.DefaultLabel.Clone();
                    Style.Size = 13;
                    Style.Color = PadDraw.Ink;
                }
                PadDraw.DrawPanel(this, batch, new Rectangle(0, 0, ListW, ListH));
                if (Lines.Length == 0) return;
                //(the same spacing for every part of the list, so a line keeps its height from one to the next)
                var pitch = Math.Min(30f, (ListH - 8) / (float)Math.Max(1, MostLines));
                var top = (ListH - pitch * Lines.Length) / 2f;
                for (int i = 0; i < Lines.Length; i++)
                {
                    var centreY = top + pitch * (i + 0.5f);
                    float x = GlyphLeft;
                    foreach (var glyph in Glyphs[i]) x += PadDraw.DrawPromptButtons(this, batch, glyph, Pad, x, centreY, GlyphSize) + 3;
                    var left = (int)Math.Max(DoesLeft, x + 5);
                    var room = ListW - left - 10;
                    DrawLocalString(batch, Style.TruncateToWidth(Lines[i].Does, room), Vector2.Zero, Style,
                        new Rectangle(left, (int)(centreY - pitch / 2), room, (int)pitch), TextAlignment.Left | TextAlignment.Middle);
                }
            }
        }
    }
}
