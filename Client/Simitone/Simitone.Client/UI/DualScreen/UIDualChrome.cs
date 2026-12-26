using FSO.Client;
using FSO.Client.UI.Framework;
using FSO.Common.Utils;
using FSO.Content;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Simitone.Client.UI.Controls;
using Simitone.Client.UI.Model;
using System;

namespace Simitone.Client.UI.DualScreen
{
    /// <summary>
    /// One of Simitone's own pictures (Content/uigraphics), for the second screen's look. The second screen can show
    /// before the game's content is set up (the first screens of a new install come before it), so a picture is asked
    /// for when it's first drawn, and again each frame until the content is there; if the content hasn't it, it's
    /// left out rather than asked for every frame.
    /// </summary>
    internal class DualArt
    {
        private readonly string Name;
        private Texture2D Texture;
        private bool GaveUp;

        public DualArt(string name)
        {
            Name = name;
        }

        public Texture2D Get()
        {
            if (Texture != null || GaveUp) return Texture;
            var content = Content.Get();
            if (content?.CustomUI == null || GameFacade.GraphicsDevice == null) return null; //(not yet)
            try
            {
                Texture = content.CustomUI.Get(Name)?.Get(GameFacade.GraphicsDevice);
            }
            catch (Exception)
            {
                Texture = null;
            }
            if (Texture == null) GaveUp = true;
            return Texture;
        }
    }

    /// <summary>
    /// Behind everything on the second screen: Simitone's loading background (the main screen's, behind the logo
    /// while a lot loads), dimmed as far as one of its panels would dim it, so the controls and their text read
    /// over it and the two screens look like one game.
    /// </summary>
    public class UIDualBackground : UIElement
    {
        private readonly DualArt Art = new DualArt("load_static_bg.png");
        private readonly float W, H;
        /// <summary>How much of the background's light is left: what <see cref="UIStyle.Bg"/> over it would leave.</summary>
        private const float Light = 0.25f;

        public UIDualBackground(float width, float height)
        {
            W = width;
            H = height;
        }

        public override void Draw(UISpriteBatch batch)
        {
            var Bg = Art.Get();
            if (!Visible || Bg == null) return;
            //(covering the screen, centred, as the loading screen has it)
            var scale = Math.Max(W / Bg.Width, H / Bg.Height);
            var at = new Vector2((W - Bg.Width * scale) / 2, (H - Bg.Height * scale) / 2);
            DrawLocalTexture(batch, Bg, null, at, new Vector2(scale), new Color(Light, Light, Light, 1f));
        }
    }

    /// <summary>
    /// A plain band in the colour of Simitone's panels (<see cref="UIStyle.Bg"/>, the main panel's): behind the
    /// second screen's header, its two columns and its row of modes, and behind a page.
    /// </summary>
    public class UIDualBand : UIElement
    {
        public Rectangle Area;
        public Color Color;

        public UIDualBand(Rectangle area, float strength = 1f)
        {
            Area = area;
            Color = UIStyle.Current.Bg * strength;
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var px = TextureGenerator.GetPxWhite(batch.GraphicsDevice);
            DrawLocalTexture(batch, px, null, new Vector2(Area.X, Area.Y), new Vector2(Area.Width, Area.Height), Color);
        }
    }

    /// <summary>
    /// A title bar as Simitone's dialogs have (UIMobileDialog: the same gradient, with the title in the dialogs'
    /// title colour), at the size of a heading on the second screen.
    /// </summary>
    public class UIDualTitle : UIElement
    {
        public string Caption = "";
        private readonly DualArt Art = new DualArt("dialog_title_grad.png");
        private readonly TextStyle Style;
        private readonly float BarW, BarH;

        public UIDualTitle(float width, float height)
        {
            BarW = width;
            BarH = height;
            Style = TextStyle.DefaultLabel.Clone();
            Style.Size = 13;
            Style.Color = UIStyle.Current.DialogTitle;
        }

        public override void Draw(UISpriteBatch batch)
        {
            if (!Visible) return;
            var Gradient = Art.Get();
            if (Gradient != null)
                DrawLocalTexture(batch, Gradient, null, Vector2.Zero, new Vector2(BarW / Gradient.Width, BarH / Gradient.Height));
            DrawLocalString(batch, Caption ?? "", Vector2.Zero, Style, new Rectangle(12, 0, (int)BarW - 24, (int)BarH),
                TextAlignment.Left | TextAlignment.Middle);
        }
    }

    /// <summary>
    /// One of the game's big buttons fitted to an area of the second screen. (They're 100 units high: here as high as
    /// the area, 60 for most, with the caption shrunk with it unless a size is given, in this screen's units.)
    /// </summary>
    public class UIDualButton : UIBigButton
    {
        public UIDualButton(string caption, Rectangle area, bool green = false, int captionSize = 0) : base(green)
        {
            var scale = area.Height / 100f;
            if (captionSize > 0) CaptionStyle.Size = (int)Math.Round(captionSize / scale);
            Caption = caption;
            Width = area.Width / scale;
            ScaleX = ScaleY = scale;
            Position = new Vector2(area.X, area.Y);
        }
    }

    /// <summary>
    /// A switch: the big button in the game's two colours, white while it's off and green while it's on.
    /// </summary>
    public class UIDualSwitch : UIDualButton
    {
        private readonly Texture2D OffTexture, OnTexture;
        private bool IsOn;

        public UIDualSwitch(string caption, Rectangle area, int captionSize = 0) : base(caption, area, false, captionSize)
        {
            OffTexture = Texture;
            OnTexture = Content.Get().CustomUI.Get("greenbutton.png").Get(GameFacade.GraphicsDevice);
        }

        public bool On
        {
            get { return IsOn; }
            set
            {
                if (IsOn == value) return;
                IsOn = value;
                Texture = value ? OnTexture : OffTexture; //(its width was set, so its touch area stays as it is)
                var colour = value ? UIStyle.Current.GreenBtnTxt : UIStyle.Current.BtnTxt;
                CaptionStyle.Color = colour;
                CaptionStyle.HighlightedColor = Color.Lerp(colour, UIStyle.Current.BtnActive, 0.35f);
                CaptionStyle.SelectedColor = colour;
                Invalidate();
            }
        }
    }

    /// <summary>Simitone's logo (the loading screen's), fitted to a width and centred on its position.</summary>
    public class UIDualLogo : UIElement
    {
        private readonly DualArt Art = new DualArt("load_logo.png");
        private readonly float FitWidth;
        /// <summary>The logo's shape (load_logo.png is 941 by 159), for laying out round it before it's loaded.</summary>
        private const float Shape = 159f / 941f;

        public UIDualLogo(float width)
        {
            FitWidth = width;
        }

        /// <summary>The logo's height as drawn.</summary>
        public float Height => FitWidth * Shape;

        public override void Draw(UISpriteBatch batch)
        {
            var Logo = Art.Get();
            if (!Visible || Logo == null) return;
            var scale = new Vector2(FitWidth / Logo.Width, Height / Logo.Height);
            DrawLocalTexture(batch, Logo, null, new Vector2(-FitWidth / 2, -Height / 2), scale);
        }
    }
}
