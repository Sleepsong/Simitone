using FSO.SimAntics;
using Microsoft.Xna.Framework;
using Simitone.Client.UI.Panels;

namespace Simitone.Client.Network.Coop
{
    /// <summary>
    /// Taking control of a Sim moves the camera to them, in every player's game. This puts the camera back after a tick
    /// in which that was not this player, or their Sim is not somewhere worth looking at (in a car just coming in, say).
    /// </summary>
    public struct CoopCamera
    {
        private Vector2 Center;
        private sbyte Level;
        private bool Saved;

        public static CoopCamera Save(VM vm)
        {
            var state = vm.Context.World?.State;
            if (state == null) return new CoopCamera();
            return new CoopCamera { Center = state.CenterTile, Level = state.Level, Saved = true };
        }

        public void Restore(VM vm, bool ownSwitch)
        {
            var state = vm.Context.World?.State;
            if (!Saved || state == null) return;
            var own = vm.GetAvatarByPersist(vm.MyUID);
            if (ownSwitch && own != null && UILotControl.IsOnLot(own)) return;
            state.CenterTile = Center;
            state.Level = Level;
        }
    }
}
