using FSO.Client;
using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Model;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Utils;
using FSO.Content;
using FSO.Files.Formats.IFF.Chunks;
using FSO.HIT;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using Simitone.Client.UI.Panels;
using Simitone.Client.UI.Screens;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.UI.DualScreen
{
    /// <summary>
    /// The neighbourhood's controls on the second screen, so the main screen shows just the map:
    /// - the neighbourhood's name, and what to do (pick a house; or, moving a family in, their new lot);
    /// - the map's buttons (Create a family, Options, back to the neighbourhood, the other neighbourhoods), which
    ///   press the main screen's own (hidden there while this shows), so they do just what they do there;
    /// - the map's houses in a list, each with its picture, its name and who lives there (or its price, or that
    ///   it's a community lot): families first, or the lots for sale first when a family is moving in. A tap picks
    ///   the house, as a tap on it on the map does. The list and the map show the same house: the one the pointer
    ///   or the pad is on on the map lights up here and scrolls into view, and the one the pad is on here opens up
    ///   on the map, as under the pointer;
    /// - a picked house's panel (<see cref="UIHouseSelectPanel"/>, laid out for this screen) over all of that.
    /// The pad reaches these from the map: down from its lowest house (the second screen counts as below the main
    /// one; see <see cref="SecondScreen"/>), to the buttons, then the list.
    /// </summary>
    public class UIDualNeighbourhood : UIContainer
    {
        /// <summary>The deck on the second screen, while it shows the neighbourhood.</summary>
        public static UIDualNeighbourhood Current { get; private set; }

        private readonly TS1GameScreen Game;
        private readonly float W, H;
        private readonly DualLayout Layout;
        private readonly UILabel Title, Hint;
        private readonly UITouchScroll List;
        private readonly List<UIElement> Mirrors = new List<UIElement>();
        private string MirrorKey;

        // the houses listed: the map's, as it has them now
        private readonly List<HouseEntry> Houses = new List<HouseEntry>();
        private Dictionary<int, UINeighborhoodHouseButton> HousesFor;
        private bool HousesMovingIn;
        private int HousesFamilies;
        /// <summary>The house the map has the pointer or the pad on (lit in the list), or -1.</summary>
        private int MapHouse = -1;
        private int MapPadHouse = -1;
        /// <summary>The house the list has the pad on (opened up on the map), or -1.</summary>
        private int ListHouse = -1;
        private bool ListHasPad;

        public UIDualNeighbourhood(TS1GameScreen game, float width, float height)
        {
            Game = game;
            W = width;
            H = height;
            Layout = new DualLayout(width, height);

            Title = new UILabel();
            Title.CaptionStyle = Title.CaptionStyle.Clone();
            Title.CaptionStyle.Size = 26;
            Title.CaptionStyle.Color = UIStyle.Current.Text;
            Title.Alignment = TextAlignment.Center | TextAlignment.Middle;
            Place(Title, Layout.NeighTitle);
            Add(Title);

            Hint = new UILabel();
            Hint.CaptionStyle = Hint.CaptionStyle.Clone();
            Hint.CaptionStyle.Size = 14;
            Hint.CaptionStyle.Color = UIStyle.Current.Text * 0.7f;
            Hint.Alignment = TextAlignment.Center | TextAlignment.Middle;
            Place(Hint, Layout.NeighHint);
            Add(Hint);

            var list = Layout.NeighList;
            List = new UITouchScroll(() => Houses.Count, (index) => new HouseRow(this, Houses[index], list.Width));
            List.VerticalMode = true;
            List.ItemWidth = DualLayout.NeighRowHeight;
            List.DrawBounds = false;
            List.PadHighlightOnly = true; //(the pad moves over the houses; A picks one)
            List.Size = new Vector2(list.Width, list.Height);
            List.Position = new Vector2(list.X, list.Y);
            Add(List);

            Current = this;
        }

        private static void Place(UILabel label, Rectangle area)
        {
            label.Position = new Vector2(area.X, area.Y);
            label.Size = new Vector2(area.Width, area.Height);
        }

        /// <summary>The size a house panel lays out for to fill this screen (it takes half of what it's given).</summary>
        public Point HousePanelLayout => new Point((int)(W * 2), (int)H);

        /// <summary>Shows a house's panel here, over the rest.</summary>
        public void HostHousePanel(UIHouseSelectPanel panel)
        {
            Add(panel);
        }

        public override void Update(UpdateState state)
        {
            var switcher = Game.NeighSwitcher;
            var map = Game.ActiveNeighPanel;
            Title.Caption = NeighbourhoodName(switcher?.NeighMode ?? 4);
            Hint.Caption = (Game.MoveInFamily != null) ? DualText.ChooseLot : DualText.ChooseHouse;
            UpdateMirrors(switcher);
            //(what the pad is on, on either screen: read here, not heard of as it moves, so a page made after it
            //settled knows too)
            var focus = Game.NeighPadFocus;
            ListHasPad = focus != null && focus == List;
            MapPadHouse = (focus as UINeighborhoodHouseButton)?.House ?? -1;
            UpdateHouses(map);
            //(a house's panel covers the list: it waits under it, out of the pad's way)
            List.Visible = map?.LastHS?.Parent == null;
            LinkMap();
            base.Update(state);
        }

        private static string NeighbourhoodName(ushort mode)
        {
            switch (mode)
            {
                case 2: return "Downtown";
                case 3: return "Vacation Island";
                case 5: return "Studio Town";
                case 7: return "Magic Town";
                default: return "The Neighborhood";
            }
        }

        // ---- the map's buttons

        /// <summary>
        /// The map's buttons, again whenever its set changes (it changes with the neighbourhood): its own group
        /// (Create a family, Options...) then the other neighbourhoods, in a row, each named under it.
        /// </summary>
        private void UpdateMirrors(UINeighbourhoodSwitcher switcher)
        {
            var left = switcher?.LeftBtns ?? new List<UIElasticButton>();
            var right = switcher?.RightBtns ?? new List<UIElasticButton>();
            var key = string.Join("|", left.Select(x => x.Tooltip)) + "#" + string.Join("|", right.Select(x => x.Tooltip));
            if (key == MirrorKey) return;
            MirrorKey = key;
            foreach (var old in Mirrors) Remove(old);
            Mirrors.Clear();
            var all = left.Concat(right).ToList();
            for (int i = 0; i < all.Count; i++) AddMirror(all[i], i, all.Count);
            //a house panel opened before stays on top
            foreach (var panel in GetChildren().OfType<UIHouseSelectPanel>().ToList()) Add(panel);
        }

        private void AddMirror(UIElasticButton original, int index, int count)
        {
            var mirror = new UIElasticButton(original.Texture);
            mirror.Tooltip = original.Tooltip;
            mirror.OnButtonClick += (b) =>
            {
                //(not under a dialog on the other screen, which a touch here would otherwise reach past)
                if (!GameFacade.Screens.HasModalDialog) original.PerformClick();
            };
            //(in a holder: the button animates its own scale when pressed)
            var holder = new UIContainer();
            holder.ScaleX = holder.ScaleY = DualLayout.NeighButtonScale;
            holder.Position = Layout.NeighButton(index, count);
            holder.Add(mirror);
            Add(holder);
            Mirrors.Add(holder);

            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = 13;
            label.CaptionStyle.Color = UIStyle.Current.Text;
            label.Alignment = TextAlignment.Center | TextAlignment.Top;
            label.Wrapped = true;
            label.MaxLines = 2;
            Place(label, Layout.NeighButtonName(index, count));
            label.Caption = original.Tooltip;
            Add(label);
            Mirrors.Add(label);
        }

        // ---- the houses

        /// <summary>A house in the list: what the map and the neighbourhood's files say of it.</summary>
        private class HouseEntry
        {
            public readonly int House;
            public readonly string Name, Line;
            public readonly bool Occupied, Community;
            private readonly UINeighborhoodHouseButton Button;
            /// <summary>
            /// The lot's picture, as the map has it; null once the map has let go of it (it does when it changes
            /// neighbourhood, a moment before this list is made again).
            /// </summary>
            public Texture2D Picture
            {
                get
                {
                    var picture = Button.Picture;
                    return (picture == null || picture.IsDisposed) ? null : picture;
                }
            }

            public HouseEntry(int house, UINeighborhoodHouseButton button)
            {
                House = house;
                Button = button;
                Occupied = button.Occupied;
                Community = button.Community;
                Name = UINeighborhoodHouseButton.LotName(house);
                if (string.IsNullOrEmpty(Name)) Name = DualText.LotNumber(house);
                Line = "";
                try
                {
                    var neigh = Content.Get().Neighborhood;
                    var family = neigh.GetFamilyForHouse((short)house);
                    //(who lives there now: the map's button only knows who did when it was made, before an eviction)
                    Occupied = family != null;
                    Community = !Occupied && button.Community;
                    if (family != null)
                    {
                        //(what the house's own panel calls the family's worth)
                        Line = DualText.FamilyLine(UINeighborhoodHouseButton.FamilyName(house) ?? "",
                            "\u00A7" + (family.ValueInArch + family.Budget).ToString("##,#0"));
                    }
                    else if (Community) Line = DualText.CommunityLot;
                    else Line = DualText.ForSale("\u00A7" + button.PurchaseValue.ToString("##,#0"));
                }
                catch (Exception)
                {
                    //(a house the files say too little of still has its name and picture)
                }
            }

            /// <summary>Where it comes in the list: the houses the visit is likely for, first.</summary>
            public int Rank(bool movingIn)
            {
                if (movingIn) return (!Occupied && !Community) ? 0 : (Occupied ? 1 : 2);
                return Occupied ? 0 : (Community ? 2 : 1);
            }
        }

        /// <summary>Who lives in which of these houses, as one number: it changes when a family is evicted or moves.</summary>
        private static int FamiliesIn(Dictionary<int, UINeighborhoodHouseButton> buttons)
        {
            if (buttons == null) return 0;
            var result = 17;
            try
            {
                var neigh = Content.Get().Neighborhood;
                foreach (var house in buttons.Keys)
                    result = unchecked(result * 31 + house * 7919 + (neigh.GetFamilyForHouse((short)house)?.ChunkID ?? -1));
            }
            catch (Exception) { }
            return result;
        }

        /// <summary>
        /// The list is made again when the map changes (another neighbourhood), a move in starts or ends, or a
        /// house gains or loses its family (an eviction leaves the map as it is).
        /// </summary>
        private void UpdateHouses(UINeighborhoodSelectionPanel map)
        {
            var buttons = map?.HouseButtons;
            var movingIn = Game.MoveInFamily != null;
            var families = FamiliesIn(buttons);
            if (buttons == HousesFor && movingIn == HousesMovingIn && families == HousesFamilies) return;
            //(the same map: the house the pad's row had open on it closes, till the new list's row opens its own)
            if (buttons != null && buttons == HousesFor && ListHouse != MapPadHouse && buttons.TryGetValue(ListHouse, out var open))
                open.SetPadHover(false);
            HousesFor = buttons;
            HousesMovingIn = movingIn;
            HousesFamilies = families;
            Houses.Clear();
            if (buttons != null)
            {
                foreach (var pair in buttons) Houses.Add(new HouseEntry(pair.Key, pair.Value));
                Houses.Sort((a, b) =>
                {
                    var rank = a.Rank(movingIn).CompareTo(b.Rank(movingIn));
                    return (rank != 0) ? rank : a.House.CompareTo(b.House);
                });
            }
            List.Reset();
            List.SetScroll(0);
            MapHouse = ListHouse = -1;
        }

        /// <summary>A house was picked here: as a tap on it on the map.</summary>
        private void Pick(int house)
        {
            var map = Game.ActiveNeighPanel;
            if (map == null || HousesFor != map.HouseButtons || !map.HouseButtons.ContainsKey(house)) return;
            if (GameFacade.Screens.HasModalDialog) return; //(as the map's houses, which a dialog covers)
            if (map.LastHS != null && map.LastHS.HouseID == house) return; //(it's open: picking it again would close it)
            HITVM.Get().PlaySoundEvent(UISounds.NeighborhoodClick);
            map.SelectHouse(house);
        }

        /// <summary>
        /// Keeps the list and the map on the same house: the map's (under its pointer, or the pad's) lights up here
        /// and scrolls into view; the one the pad is on here opens up on the map.
        /// </summary>
        private void LinkMap()
        {
            var buttons = HousesFor;
            var mapHouse = -1;
            if (buttons != null && List.Visible)
            {
                foreach (var button in buttons.Values)
                {
                    if (!button.MouseHovered) continue;
                    mapHouse = button.House;
                    break;
                }
                if (mapHouse < 0 && buttons.ContainsKey(MapPadHouse)) mapHouse = MapPadHouse;
            }
            if (mapHouse != MapHouse)
            {
                MapHouse = mapHouse;
                var index = Houses.FindIndex(x => x.House == mapHouse);
                if (index >= 0) List.ScrollToItem(index);
            }

            var listHouse = -1;
            if (ListHasPad && List.Visible)
            {
                var index = List.PadFocusIndex;
                if (index >= 0 && index < Houses.Count) listHouse = Houses[index].House;
            }
            if (listHouse != ListHouse)
            {
                if (buttons != null)
                {
                    //(not closed if the pad went from its row straight to the house itself: the map opened it again)
                    if (ListHouse != MapPadHouse && buttons.TryGetValue(ListHouse, out var was)) was.SetPadHover(false);
                    if (buttons.TryGetValue(listHouse, out var now)) now.SetPadHover(true);
                }
                ListHouse = listHouse;
            }
        }

        /// <summary>
        /// A house's row: its picture as the map has it, its name, and who lives there. Lit (the dialogs' title
        /// gradient across it, and the selection's colour at its edge) while the map is on the same house.
        /// </summary>
        private class HouseRow : UITSContainer
        {
            private readonly UIDualNeighbourhood Owner;
            private readonly HouseEntry Entry;
            private readonly int RowWidth;
            private readonly TextStyle NameStyle, LineStyle;
            /// <summary>The name and the line under it, cut to the row's width (once: the list is drawn every frame).</summary>
            private readonly string NameText, LineText;
            private readonly DualArt Gradient = new DualArt("dialog_title_grad.png");
            private bool Lit;
            /// <summary>How far the row is lit (0 to 1; it sweeps in, as a picked family's does in Create a Family).</summary>
            public float LitPct { get; set; }

            private const int Gap = 3, PictureWidth = 84, TextLeft = 8 + PictureWidth + 12;

            public HouseRow(UIDualNeighbourhood owner, HouseEntry entry, int width)
            {
                Owner = owner;
                Entry = entry;
                RowWidth = width;
                NameStyle = TextStyle.DefaultLabel.Clone();
                NameStyle.Size = 15;
                NameStyle.Color = UIStyle.Current.Text;
                LineStyle = TextStyle.DefaultLabel.Clone();
                LineStyle.Size = 12;
                LineStyle.Color = entry.Occupied ? UIStyle.Current.SecondaryText : UIStyle.Current.Text * 0.7f;
                var textWidth = RowWidth - TextLeft - 12;
                NameText = NameStyle.TruncateToWidth(entry.Name, textWidth);
                LineText = LineStyle.TruncateToWidth(entry.Line, textWidth);
            }

            /// <summary>Tapped, or the pad's A. (Not when the list only makes the row again: it has no parent yet then.)</summary>
            public override void Selected()
            {
                if (Parent != null) Owner.Pick(Entry.House);
            }

            public override void Update(UpdateState state)
            {
                base.Update(state);
                var lit = Owner.MapHouse == Entry.House;
                if (lit == Lit) return;
                Lit = lit;
                GameFacade.Screens.Tween.To(this, 0.25f, new Dictionary<string, float>() { { "LitPct", lit ? 1f : 0f } }, TweenQuad.EaseOut);
            }

            public override void Draw(UISpriteBatch batch)
            {
                if (!Visible) return;
                var px = TextureGenerator.GetPxWhite(batch.GraphicsDevice);
                var height = DualLayout.NeighRowHeight - Gap * 2;
                DrawLocalTexture(batch, px, null, new Vector2(0, Gap), new Vector2(RowWidth, height), UIStyle.Current.Bg);
                if (LitPct > 0)
                {
                    var gradient = Gradient.Get();
                    if (gradient != null)
                        DrawLocalTexture(batch, gradient, null, new Vector2(0, Gap),
                            new Vector2(RowWidth / (float)gradient.Width * LitPct, height / (float)gradient.Height), Color.White * 0.4f);
                    DrawLocalTexture(batch, px, null, new Vector2(0, Gap), new Vector2(4, height), UIStyle.Current.ActiveSelection * LitPct);
                }

                var picture = Entry.Picture;
                if (picture != null && picture.Width > 0 && picture.Height > 0)
                {
                    var room = new Vector2(PictureWidth, height - 6);
                    var scale = Math.Min(room.X / picture.Width, room.Y / picture.Height);
                    var at = new Vector2(8 + (room.X - picture.Width * scale) / 2, Gap + 3 + (room.Y - picture.Height * scale) / 2);
                    DrawLocalTexture(batch, picture, null, at, new Vector2(scale));
                }

                var textWidth = RowWidth - TextLeft - 12;
                DrawLocalString(batch, NameText, Vector2.Zero, NameStyle,
                    new Rectangle(TextLeft, Gap + 8, textWidth, 24), TextAlignment.Left | TextAlignment.Middle);
                DrawLocalString(batch, LineText, Vector2.Zero, LineStyle,
                    new Rectangle(TextLeft, Gap + 32, textWidth, 20), TextAlignment.Left | TextAlignment.Middle);
            }
        }

        public override void Removed()
        {
            //(the map's house isn't left open for a list that's gone)
            if (HousesFor != null && HousesFor.TryGetValue(ListHouse, out var lit)) lit.SetPadHover(false);
            ListHouse = -1;
            if (Current == this) Current = null;
            base.Removed();
        }
    }
}
