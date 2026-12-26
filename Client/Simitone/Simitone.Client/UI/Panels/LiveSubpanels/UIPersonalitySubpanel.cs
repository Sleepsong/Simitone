using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Simitone.Client.UI.Screens;
using Simitone.Client.UI.Model;
using Simitone.Client.UI.Controls;
using FSO.Client.UI.Controls;
using Microsoft.Xna.Framework;
using FSO.Content;
using FSO.Files.Formats.IFF.Chunks;
using FSO.SimAntics.Model;
using FSO.Common.Rendering.Framework.Model;

namespace Simitone.Client.UI.Panels.LiveSubpanels
{
    public class UIPersonalitySubpanel : UISubpanel
    {
        private JobLevel LastJobLevel;

        private UISkillDisplay[] Skills;
        private UILabel[] SkillLabels;
        private string[] SkillNames = new string[]
        {
            "Neat",
            "Outgoing",
            "Active",
            "Playful",
            "Nice",
        };

        private VMPersonDataVariable[] SkillInd = new VMPersonDataVariable[]
        {
            VMPersonDataVariable.NeatPersonality,
            VMPersonDataVariable.OutgoingPersonality,
            VMPersonDataVariable.ActivePersonality,
            VMPersonDataVariable.PlayfulPersonality,
            VMPersonDataVariable.NicePersonality
        };

        public UIPersonalitySubpanel(TS1GameScreen game) : this(game, null)
        {
        }

        /// <param name="area">The area to lay out for, off the main screen's strip (see <see cref="UISubpanel.Area"/>).</param>
        public UIPersonalitySubpanel(TS1GameScreen game, Point? area) : base(game, area)
        {
            Skills = new UISkillDisplay[5];
            SkillLabels = new UILabel[5];
            for (int i=0; i<5; i++)
            {
                Skills[i] = new UISkillDisplay();
                Add(Skills[i]);

                var name = new UILabel();
                name.Caption = SkillNames[i];
                InitLabel(name);
                SkillLabels[i] = name;
            }
            Arrange();
        }

        public override void GameResized()
        {
            base.GameResized();
            Arrange();
        }

        private void Arrange()
        {
            if (Area != null)
            {
                // the second screen's page: the five traits in two columns (three on a wide screen), names on the
                // left and bigger bars, filling the area
                const int pad = 14;
                var area = Area.Value;
                var columns = (area.X >= 720) ? 3 : 2;
                var grid = new Rectangle(pad, 8, area.X - pad * 2, Math.Max(40, area.Y - 16));
                var rowHeight = grid.Height / (float)((5 + columns - 1) / columns);
                ArrangeBarGrid(SkillLabels, Skills, grid, columns, Math.Min(1.5f, (rowHeight - 6) / 20f));
                return;
            }
            // the main screen's strip: three columns, closer together on a screen too narrow for them 140 apart (where
            // the third used to be cut off). They start at 334 as the job panel's do, so the two line up; on a strip
            // too narrow even for that, they start further left.
            var first = Math.Max(18f, Math.Min(334f, Size.X - (SkillBarsWidth + 4) * 3 - 4));
            var pitch = FitPitch(first, SkillBarsWidth, 3, 140, WidestName(SkillLabels));
            for (int i = 0; i < 5; i++)
            {
                Skills[i].Position = new Vector2(first + (i % 3) * pitch, 35 + 60 * (i / 3));
                SkillLabels[i].Position = new Vector2(first - 2 + (i % 3) * pitch, 11 + 60 * (i / 3));
            }
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            var sel = Game.SelectedAvatar;
            if (sel == null) return;
            for (int i = 0; i < 5; i++)
            {
                Skills[i].Value = sel.GetPersonData(SkillInd[i]) / 100;
            }
        }

        private void InitLabel(UILabel label)
        {
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Color = UIStyle.Current.Text;
            label.CaptionStyle.Size = 15;
            Add(label);
        }
    }
}
