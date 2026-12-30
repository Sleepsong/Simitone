using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common;
using FSO.Common.Rendering.Framework.Model;
using FSO.SimAntics;
using Microsoft.Xna.Framework;
using Simitone.Client.Network.Coop;
using Simitone.Client.UI.Screens;
using System.Collections.Generic;
using System.Linq;

namespace Simitone.Client.UI.Controls
{
    /// <summary>
    /// On a lot, writes the name of each other co-op player over the Sim they are playing, in the colour of
    /// their pointer. Takes no input. Off unless turned on in Options.
    /// </summary>
    public class UICoopNames : UIContainer
    {
        private readonly TS1GameScreen Game;

        private class Shown
        {
            public UILabel Label;
            public UILabel Shadow;
        }
        private readonly Dictionary<uint, Shown> Names = new Dictionary<uint, Shown>();

        public UICoopNames(TS1GameScreen game)
        {
            Game = game;
        }

        public override void Update(UpdateState state)
        {
            base.Update(state);
            var vm = Game.vm;
            var seen = new HashSet<uint>();
            if (vm != null && vm.Ready && Game.LotControl?.Visible == true && Game.LotControl.Parent != null)
            {
                foreach (var avatar in vm.Context.ObjectQueries.Avatars)
                {
                    var player = Game.CoopPlayerOf(avatar);
                    if (player == 0 || player == vm.MyUID || !seen.Add(player)) continue;
                    if (!Place(player, (VMAvatar)avatar)) seen.Remove(player);
                }
            }
            foreach (var gone in Names.Keys.Where(x => !seen.Contains(x)).ToList())
            {
                Remove(Names[gone].Shadow);
                Remove(Names[gone].Label);
                Names.Remove(gone);
            }
        }

        private bool Place(uint player, VMAvatar avatar)
        {
            var world = Game.vm.Context.World?.State;
            if (world == null || avatar.Dead || avatar.WorldUI == null || avatar.Position == FSO.LotView.Model.LotTilePos.OUT_OF_WORLD) return false;
            if (avatar.Position.Level > world.Level) return false; //on a floor that is not being shown
            if (avatar.GetValue(FSO.SimAntics.Model.VMStackObjectVariable.Hidden) > 0) return false;

            if (world.CameraMode == FSO.LotView.Model.CameraRenderMode._3D)
            {
                //behind the camera, it would come out mirrored in front of it
                var at = avatar.WorldUI.Position;
                if (Vector3.Transform(new Vector3(at.X, at.Z, at.Y) * 3, world.View).Z > 0) return false;
            }

            if (!Names.TryGetValue(player, out var shown))
            {
                shown = new Shown();
                shown.Shadow = MakeLabel(Color.Black * 0.75f);
                shown.Label = MakeLabel(UICoopPointers.ColourFor(player));
                Names[player] = shown;
            }
            var name = CoopManager.PlayerName(player);
            if (shown.Label.Caption != name)
            {
                shown.Label.Caption = name;
                shown.Shadow.Caption = name;
            }
            //the head's place in the picture of the lot, which is drawn larger or smaller while zooming
            var head = avatar.WorldUI.GetScreenPos(world) / FSOEnvironment.DPIScaleFactor;
            var middle = new Vector2(Game.ScreenWidth, Game.ScreenHeight) / 2;
            head = (head - middle) * Game.LotControl.World.BackbufferScale + middle;
            var above = 70f / (1 << (3 - (int)world.Zoom)); //clear of the thought balloons' tail and the plumb bob
            shown.Label.Position = new Vector2((int)head.X - LabelWidth / 2, (int)(head.Y - above) - LabelHeight);
            shown.Shadow.Position = shown.Label.Position + new Vector2(1, 1);
            return true;
        }

        private const int LabelWidth = 260;
        private const int LabelHeight = 20;

        private UILabel MakeLabel(Color colour)
        {
            var label = new UILabel();
            label.CaptionStyle = label.CaptionStyle.Clone();
            label.CaptionStyle.Size = 13;
            label.CaptionStyle.Color = colour;
            label.Alignment = TextAlignment.Center | TextAlignment.Middle;
            label.Size = new Vector2(LabelWidth, LabelHeight);
            Add(label);
            return label;
        }
    }
}
