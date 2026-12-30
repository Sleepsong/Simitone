using FSO.Client.UI.Controls;
using FSO.Client.UI.Framework;
using FSO.Common.Rendering.Framework.Model;

namespace Simitone.Client.UI.Controls
{
    /// <summary>
    /// Whether the player is typing something, so that keys should not do anything else.
    /// </summary>
    public static class UITyping
    {
        /// <summary>
        /// True while a text box on the screen has the keyboard. A box keeps it when the dialog or panel it is on goes
        /// away, and would then hold on to Delete and the other shortcuts for good: that is put right here.
        /// </summary>
        public static bool Active(UpdateState state)
        {
            var focus = state.InputManager.GetFocus();
            if (focus == null) return false;
            var element = focus as UIElement;
            if (element == null || OnScreen(element)) return true;
            state.InputManager.SetFocus(null);
            return false;
        }

        private static bool OnScreen(UIElement element)
        {
            while (true)
            {
                if (!element.Visible) return false;
                var parent = element.Parent;
                if (parent == null) return true;
                if (!parent.GetChildren().Contains(element)) return false; //removed, although it still has its parent
                element = parent;
            }
        }
    }
}
