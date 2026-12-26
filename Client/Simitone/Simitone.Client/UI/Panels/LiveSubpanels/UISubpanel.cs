using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Simitone.Client.UI.Panels.LiveSubpanels
{
    public class UISubpanel : UICachedContainer
    {
        public TS1GameScreen Game;

        /// <summary>
        /// The area the panel fills when it isn't the main screen's strip (128 high, the screen's width less the
        /// panel's buttons): the second screen's page area, which is narrower and taller. Null on the main screen.
        /// A panel given one lays itself out for it (and keeps that size when the main screen is resized).
        /// </summary>
        public readonly Point? Area;

        public UISubpanel(TS1GameScreen game) : this(game, null)
        {
        }

        public UISubpanel(TS1GameScreen game, Point? area) : base()
        {
            Opacity = 0;
            Area = area;
            Game = game;
            Size = area?.ToVector2() ?? StripSize();
            GameFacade.Screens.Tween.To(this, 0.3f, new Dictionary<string, float>() { { "Opacity", 1f } });
        }

        private Vector2 StripSize()
        {
            var screenWidth = GameFacade.Screens.CurrentUIScreen.ScreenWidth;
            return new Vector2(screenWidth - (342 + (Game.Desktop ? 100 : 0)), 128);
        }

        public override void GameResized()
        {
            if (Area == null) Size = StripSize();
            base.GameResized();
        }

        /// <summary>
        /// The spacing of columns that start at <paramref name="first"/> and are each <paramref name="itemWidth"/>
        /// wide: <paramref name="pitch"/> apart, or closer when the panel is too narrow for that, so the last one
        /// isn't cut off (the panel only draws what's inside its size).
        /// </summary>
        /// <param name="least">
        /// The closest they may come: what the widest thing in a column needs (its name can be wider than the item).
        /// On a panel too narrow even for that, the last column runs off the end, as it would without this.
        /// </param>
        protected float FitPitch(float first, float itemWidth, int columns, float pitch, float least = 0)
        {
            if (columns < 2) return pitch;
            least = Math.Min(pitch, Math.Max(itemWidth + 4, least));
            return Math.Max(least, Math.Min(pitch, (Size.X - first - itemWidth - 4) / (columns - 1)));
        }

        /// <summary>The room the widest of these names needs in a row of them, for <see cref="FitPitch"/>.</summary>
        protected static float WidestName(UILabel[] labels)
        {
            float widest = 0;
            foreach (var label in labels)
            {
                if (label?.Caption != null) widest = Math.Max(widest, label.CaptionStyle.MeasureString(label.Caption).X);
            }
            return widest + 8;
        }

        /// <summary>The filter buttons' block on a panel with an <see cref="Area"/>: two columns, 60 apart.</summary>
        protected const int FilterBlockWidth = 136;

        /// <summary>
        /// For a panel with an <see cref="Area"/>: where the filter button at a place (0 to 3, in rows of two) goes,
        /// in a block down the left that's centred in the height, each 50 unit button with 60 to itself.
        /// </summary>
        protected Vector2 FilterPosition(int index)
        {
            var top = (Size.Y - 120) / 2 + 5;
            return new Vector2(13 + (index % 2) * 60, top + (index / 2) * 60);
        }

        /// <summary>
        /// For a panel with an <see cref="Area"/>: makes a list a grid filling the area right of the filter buttons,
        /// in as many rows of at least <paramref name="minRow"/> as fit and whole columns of about
        /// <paramref name="cellWidth"/>. Returns the size of a cell.
        /// </summary>
        protected Point ArrangeGrid(UITouchScroll list, int cellWidth, int minRow)
        {
            var width = Math.Max(cellWidth, (int)Size.X - FilterBlockWidth);
            var columns = Math.Max(1, width / cellWidth);
            var rows = Math.Max(1, (int)Size.Y / minRow);
            list.X = FilterBlockWidth;
            list.Y = 0;
            list.Rows = rows;
            list.ItemWidth = width / columns;
            list.Size = new Vector2(width, Size.Y);
            return new Point(list.ItemWidth, (int)Size.Y / rows);
        }

        /// <summary>The width of a skill or personality display: ten bars, 8 apart.</summary>
        protected const int SkillBarsWidth = 78;

        /// <summary>
        /// For a panel with an <see cref="Area"/>: names with their bars in a grid filling <paramref name="box"/>,
        /// row by row, each name on the left of its cell and its bars (at <paramref name="scale"/>) on the right.
        /// </summary>
        protected static void ArrangeBarGrid(IList<UILabel> names, IList<UISkillDisplay> bars, Rectangle box, int columns, float scale)
        {
            var rows = (names.Count + columns - 1) / columns;
            var cellW = box.Width / (float)columns;
            var cellH = box.Height / (float)Math.Max(1, rows);
            var barsW = SkillBarsWidth * scale;
            var barsH = 20 * scale;
            const float gap = 14; //between the columns
            for (int i = 0; i < names.Count; i++)
            {
                var x = box.X + cellW * (i % columns);
                var y = box.Y + cellH * (i / columns) + (cellH - barsH) / 2;
                var right = x + cellW - ((i % columns == columns - 1) ? 0 : gap);
                bars[i].ScaleX = bars[i].ScaleY = scale;
                bars[i].Position = new Vector2(right - barsW, y);
                names[i].Alignment = TextAlignment.Left | TextAlignment.Middle;
                names[i].Position = new Vector2(x, y);
                names[i].Size = new Vector2(Math.Max(1, right - barsW - 8 - x), barsH);
            }
        }

        public virtual void Kill()
        {
            GameFacade.Screens.Tween.To(this, 0.3f, new Dictionary<string, float>() { { "Opacity", 0f } });
            GameThread.SetTimeout(() =>
            {
                Parent.Remove(this);
            }, 300);
        }
    }
}
