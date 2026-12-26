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
using FSO.Client;

namespace Simitone.Client.UI.Panels.LiveSubpanels
{
    public class UIJobSubpanel : UISubpanel
    {
        public UILabel PerformanceTitle;
        public UIMotiveBar PerformanceBar;
        public UILabel JobTitle;
        public UILabel SalaryTitle;
        public UITwoStateButton CareerButton;

        private JobLevel LastJobLevel;

        private UISkillDisplay[] Skills;
        private UILabel[] SkillLabels;
        private string[] SkillNames = new string[]
        {
            "Cooking",
            "Mechanical",
            "Charisma",
            "Body",
            "Logic",
            "Creativity"
        };

        private VMPersonDataVariable[] SkillInd = new VMPersonDataVariable[]
        {
            VMPersonDataVariable.CookingSkill,
            VMPersonDataVariable.MechanicalSkill,
            VMPersonDataVariable.CharismaSkill,
            VMPersonDataVariable.BodySkill,
            VMPersonDataVariable.LogicSkill,
            VMPersonDataVariable.CreativitySkill
        };

        public UIJobSubpanel(TS1GameScreen game) : this(game, null)
        {
        }

        /// <param name="area">The area to lay out for, off the main screen's strip (see <see cref="UISubpanel.Area"/>).</param>
        public UIJobSubpanel(TS1GameScreen game, Point? area) : base(game, area)
        {
            PerformanceTitle = new UILabel();
            PerformanceTitle.Caption = "Performance";
            InitLabel(PerformanceTitle);

            PerformanceBar = new UIMotiveBar();
            DynamicOverlay.Add(PerformanceBar);

            JobTitle = new UILabel();
            JobTitle.Caption = "Subway Musician";
            InitLabel(JobTitle);

            SalaryTitle = new UILabel();
            SalaryTitle.Caption = "Salary: §90";
            InitLabel(SalaryTitle);
            SalaryTitle.CaptionStyle.Color = UIStyle.Current.BtnActive;

            CareerButton = new UITwoStateButton(Content.Get().CustomUI.Get("blank_blue.png").Get(GameFacade.GraphicsDevice));
            Add(CareerButton);

            Skills = new UISkillDisplay[6];
            SkillLabels = new UILabel[6];
            for (int i=0; i<6; i++)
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
                ArrangeForArea(Area.Value);
                return;
            }
            // the main screen's strip: the job on the left, the skills in three columns (closer together on a screen
            // too narrow for them 140 apart, where the third used to be cut off)
            PerformanceTitle.Position = new Vector2(79, 16);
            PerformanceBar.Position = new Vector2(79, 41);
            JobTitle.Position = new Vector2(18, 71);
            SalaryTitle.Position = new Vector2(18, 94);
            CareerButton.Position = new Vector2(20, 15);
            var pitch = FitPitch(334, SkillBarsWidth, 3, 140, WidestName(SkillLabels));
            for (int i = 0; i < 6; i++)
            {
                Skills[i].Position = new Vector2(334 + (i % 3) * pitch, 35 + 60 * (i / 3));
                SkillLabels[i].Position = new Vector2(332 + (i % 3) * pitch, 11 + 60 * (i / 3));
            }
        }

        /// <summary>
        /// The second screen's page: the job, its pay and hours across the top with the performance beside them, and
        /// under them the six skills in two columns (three on a wide screen), names on the left and bigger bars.
        /// </summary>
        private void ArrangeForArea(Point area)
        {
            const int pad = 14;
            var barWidth = Math.Min(190, Math.Max(110, area.X / 3));
            var barLeft = area.X - pad - barWidth;
            CareerButton.Position = new Vector2(pad, 12);
            JobTitle.Position = new Vector2(pad + 60, 13);
            SalaryTitle.Position = new Vector2(pad + 60, 37);
            SalaryTitle.CaptionStyle.Size = 12;
            PerformanceTitle.Position = new Vector2(barLeft + 2, 11);
            PerformanceTitle.CaptionStyle.Size = 12;
            PerformanceBar.Width = barWidth;
            PerformanceBar.Position = new Vector2(barLeft, 34);

            var top = 70;
            var columns = (area.X >= 720) ? 3 : 2;
            var grid = new Rectangle(pad, top, area.X - pad * 2, Math.Max(40, area.Y - top - 6));
            var rowHeight = grid.Height / (float)((6 + columns - 1) / columns);
            ArrangeBarGrid(SkillLabels, Skills, grid, columns, Math.Min(1.5f, (rowHeight - 6) / 20f));
        }

        public int LastPerformance;

        public override void Update(UpdateState state)
        {
            base.Update(state);

            if (Opacity < 1)
            {
                if (DynamicOverlay.GetChildren().Count > 0)
                {
                    DynamicOverlay.Remove(PerformanceBar);
                    Add(PerformanceBar);
                }
            } else
            {
                if (DynamicOverlay.GetChildren().Count == 0)
                {
                    Remove(PerformanceBar);
                    DynamicOverlay.Add(PerformanceBar);
                }
            }
            var sel = Game.SelectedAvatar;
            if (sel == null) return;
            var type = sel.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.JobType);
            var level = sel.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.JobPromotionLevel);
            var performance = sel.GetPersonData(FSO.SimAntics.Model.VMPersonDataVariable.JobPerformance);

            var job = Content.Get().Jobs.GetJob((ushort)type);
            if (job == null)
            {
                if (LastPerformance != -200)
                {
                    JobTitle.Caption = "Unemployed";
                    SalaryTitle.Caption = "";
                    PerformanceBar.Visible = false;
                    PerformanceTitle.Visible = false;

                    LastJobLevel = null;
                    LastPerformance = -200;
                }
            }
            else
            {
                var myLevel = job.JobLevels[level];

                if (myLevel != LastJobLevel)
                {
                    JobTitle.Caption = myLevel.JobName;
                    SalaryTitle.Caption = "Salary: §" + myLevel.Salary + " (" + ToTime(myLevel.StartTime) + "-" + ToTime(myLevel.EndTime) + ")";

                    LastJobLevel = myLevel;
                }

                if (LastPerformance != performance)
                {
                    PerformanceBar.Visible = true;
                    PerformanceTitle.Visible = true;
                    PerformanceBar.MotiveValue = performance;
                    LastPerformance = performance;
                }
                for (int i = 0; i < 6; i++)
                    Skills[i].Needed = myLevel.MinRequired[i + 1] / 100;
            }

            for (int i = 0; i < 6; i++)
            {
                Skills[i].Value = sel.GetPersonData(SkillInd[i]) / 100;
            }
        }

        private string ToTime(int time)
        {
            return ((time > 12) ? (time - 12) : time) + ((time >= 12) ? "pm" : "am");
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
