/*
This Source Code Form is subject to the terms of the Mozilla Public License, v. 2.0.
If a copy of the MPL was not distributed with this file, You can obtain one at
http://mozilla.org/MPL/2.0/.
*/

using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using FSO.Client.UI.Framework;
using FSO.Client.UI.Framework.Parser;
using FSO.Client.UI.Model;
using FSO.Common.Rendering.Framework.Model;
using FSO.Common.Rendering.Framework.IO;
using FSO.Client.Utils;
using FSO.SimAntics;
using FSO.Common.Utils;
using FSO.Client.UI.Controls;
using Simitone.Client.UI.Panels;
using FSO.Client;
using FSO.HIT;
using FSO.Content;

namespace Simitone.Client.UI.Controls
{
    /// <summary>
    /// Used to display an interaction. Will eventually have all features like the timer, big huge red x support for cancel etc.
    /// </summary>
    public class UIInteraction : UIContainer
    {
        public Texture2D Icon;
        private UITooltipHandler m_TooltipHandler;
        private Texture2D Background;
        private Texture2D Overlay;
        private Texture2D Rim;
        private bool Active;
        private UIMouseEventRef ClickHandler;
        public event ButtonClickDelegate OnMouseEvent;
        public delegate void InteractionResultDelegate(UIElement me, bool accepted);
        public event InteractionResultDelegate OnInteractionResult;
        public UIIQTrackEntry ParentEntry;

        public UIStencilButton AcceptButton;
        public UIStencilButton DeclineButton;

        public float OverlayScale;
        public float RimScale;
        public bool Dead;

        public void SetCancelled()
        {
            OverlayScale = 2f;
            Overlay = Content.Get().CustomUI.Get("int_cancel.png").Get(GameFacade.GraphicsDevice);
            GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "OverlayScale", 1f }}, TweenQuad.EaseOut);
        }

        public void SetActive(bool active)
        {
            if (active)
            {
                Rim = Content.Get().CustomUI.Get("int_big_sel.png").Get(GameFacade.GraphicsDevice);
                Background = Content.Get().CustomUI.Get("int_big_bg.png").Get(GameFacade.GraphicsDevice);
                if (!Active)
                {
                    ClickHandler.Region = new Rectangle(-55, -55, 110, 110);
                    ScaleX = ScaleY = 0.5f;
                    GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "ScaleX", 1f }, { "ScaleY", 1f } }, TweenQuad.EaseOut);

                    RimScale = 2f;
                    GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "RimScale", 1f } }, TweenQuad.EaseOut);
                }
            }
            else
            {
                Rim = null;
                Background = Content.Get().CustomUI.Get("int_small_bg.png").Get(GameFacade.GraphicsDevice);
                if (Active)
                {
                    ClickHandler.Region = new Rectangle(-23, -23, 46, 46);
                    ScaleX = ScaleY = 2f;
                    GameFacade.Screens.Tween.To(this, 0.5f, new Dictionary<string, float>() { { "ScaleX", 1f }, { "ScaleY", 1f } }, TweenQuad.EaseOut);
                }
            }
            this.Active = active;
        }

        public UIInteraction(bool Active)
        {
            ClickHandler = ListenForMouse(new Rectangle(-23, -23, 46, 46), new UIMouseEvent(MouseEvt));
            SetActive(Active);
            m_TooltipHandler = UIUtils.GiveTooltip(this);
        }


        public void Kill()
        {
            GameFacade.Screens.Tween.To(this, 0.3f, new Dictionary<string, float>() { { "Y", -60f } }, TweenQuad.EaseIn);
            GameThread.SetTimeout(() => Parent.Remove(this), 300);
            Dead = true;
        }

        /*
          actionfaceselection = 0x1B200000001,
          actionhappy = 0x1B300000001,
          actionmad = 0x1B400000001,
          actionneutral = 0x1B500000001,
          actionsad = 0x1B600000001,
          */

        /// <summary>
        /// Shows how our Sim can take this: 0 for a happy and a sad face to choose from, 1 if declined, 2 if accepted, 3 if
        /// it is too late to choose, -1 for no faces.
        /// </summary>
        public void UpdateInteractionResult(sbyte result)
        {
            if (result == -1)
            {
                if (AcceptButton != null) Remove(AcceptButton);
                if (DeclineButton != null) Remove(DeclineButton);
                AcceptButton = DeclineButton = null;
                return;
            }
            if (AcceptButton == null)
            {
                HITVM.Get().PlaySoundEvent(UISounds.CallRecieve);
                AcceptButton = AddFace("int_accept.png", "Accept", -1, true);
                DeclineButton = AddFace("int_decline.png", "Decline", 1, false);
            }
            AcceptButton.Disabled = DeclineButton.Disabled = result != 0;
            AcceptButton.Alpha = (result == 0 || result == 2) ? 1f : 0.35f;
            DeclineButton.Alpha = (result == 0 || result == 1) ? 1f : 0.35f;
        }

        private UIStencilButton AddFace(string image, string tooltip, int side, bool accept)
        {
            var face = new UIStencilButton(Content.Get().CustomUI.Get(image).Get(GameFacade.GraphicsDevice));
            face.Color = face.DisabledColor = new Color(225, 225, 225, 255);
            face.HoverColor = Color.White;
            face.ActiveColor = new Color(170, 170, 170, 255);
            face.Tooltip = tooltip;
            var scale = Active ? 1f : 0.62f;
            var size = face.Texture.Width * scale;
            face.ScaleX = face.ScaleY = scale;
            face.X = side * (size / 2 + 2 * scale) - size / 2;
            face.Y = Active ? 20 : 4;
            face.OnButtonClick += (btn) => { if (!Dead) OnInteractionResult?.Invoke(this, accept); };
            Add(face);
            //they slide out from under the icon
            GameFacade.Screens.Tween.To(face, 0.33f, new Dictionary<string, float>() { { "Y", Active ? 60f : 27f } }, TweenQuad.EaseOut);
            return face;
        }

        private void MouseEvt(UIMouseEventType type, UpdateState state)
        {
            if (Dead) return;
            if (type == UIMouseEventType.MouseDown) OnMouseEvent(this); //pass to parents to handle
        }

        public override void Draw(UISpriteBatch batch)
        {
            base.Draw(batch);
            DrawLocalTexture(batch, Background, null, new Vector2(-Background.Width, -Background.Height)/2, Vector2.One, new Color(104, 164, 184, 255));
            var iconSize = (Active) ? 74f : 37f;
            if (Icon != null)
            {
                if (Icon.Width/(float)Icon.Height < 1.1f)
                {
                    DrawLocalTexture(batch, Icon, new Rectangle(0, 0, Icon.Width, Icon.Height), new Vector2(iconSize/-2, iconSize / -2), new Vector2(iconSize / Icon.Width, iconSize / Icon.Height));
                }
                else DrawLocalTexture(batch, Icon, new Rectangle(0, 0, Icon.Width / 2, Icon.Height), new Vector2(iconSize / -2, iconSize / -2), new Vector2(iconSize / Icon.Height, iconSize / Icon.Height));
            }
            if (Overlay != null) DrawLocalTexture(batch, Overlay, null, new Vector2(Overlay.Width, Overlay.Height) * (OverlayScale/-2), new Vector2(OverlayScale), Color.White * (2 - OverlayScale));
            if (Rim != null) DrawLocalTexture(batch, Rim, null, new Vector2(Rim.Width, Rim.Height) * (RimScale / -2), new Vector2(RimScale), Color.Yellow * (2-RimScale));
        }

        public override Rectangle GetBounds()
        {
            return new Rectangle(0, 0, ClickHandler.Region.Width, ClickHandler.Region.Height);
        }
    }
}
