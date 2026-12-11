// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using ClassicUO.Configuration;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Input;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.UI.Controls
{
    public class ItemGump : Control
    {
        private ushort _graphic;
        private readonly bool _isGump;
        private readonly Gump _gump;

        public ItemGump(Gump gump, uint serial, ushort graphic, ushort hue, int x, int y, bool isGump = false)
        {
            _gump = gump;
            _isGump = isGump;

            AcceptMouseInput = true;
            X = (short)x;
            Y = (short)y;
            HighlightOnMouseOver = true;
            CanPickUp = true;
            LocalSerial = serial;
            WantUpdateSize = false;
            CanMove = false;

            Graphic = graphic;
            Hue = hue;
            HitTestPadding = CurrentClickPadding;

            SetTooltip(serial);
        }

        public ushort Graphic
        {
            get => _graphic;
            set
            {
                _graphic = value;

                ref readonly SpriteInfo spriteInfo = ref _isGump
                    ? ref Client.Game.UO.Gumps.GetGump(value)
                    : ref Client.Game.UO.Arts.GetArt(value);

                if (spriteInfo.Texture == null)
                {
                    Dispose();

                    return;
                }

                Width = spriteInfo.UV.Width;
                Height = spriteInfo.UV.Height;

                // A custom or newer item graphic can exceed the loaded tiledata (a truncated or
                // non-standard file), so look it up through the bounds-checked accessor.
                IsPartialHue = !_isGump && Client.Game.UO.FileManager.TileData.GetStaticTile(value).IsPartialHue;
            }
        }

        public ushort Hue { get; set; }
        public bool IsPartialHue { get; set; }
        public bool HighlightOnMouseOver { get; set; }
        public bool CanPickUp { get; set; }

        /// <remarks>
        ///     Only icons already alive at a profile swap need the push; one built afterwards reads the
        ///     setting in its constructor. A swap before the first icon exists therefore has nothing to
        ///     refresh, which is why lazily initializing this subscription cannot miss anything.
        /// </remarks>
        static ItemGump()
        {
            ProfileManager.CurrentProfileChanged += OnCurrentProfileChanged;
        }

        private static void OnCurrentProfileChanged(object sender, EventArgs e) => RefreshClickPadding();

        /// <summary>
        /// Pushes <see cref="Profile.ItemClickPaddingContainers" /> onto every live item icon.
        /// Instances built after the change read it in their constructor instead.
        /// </summary>
        public static void RefreshClickPadding()
        {
            byte padding = CurrentClickPadding;
            foreach (IGui gump in UIManager.Gumps)
                ApplyClickPadding(gump, padding);
        }


        /// <summary>
        /// The configured padding. Narrowing is safe because <see cref="Profile.MaxItemClickPadding" />
        /// bounds the setting to what <see cref="Control.HitTestPadding" /> holds.
        /// </summary>
        private static byte CurrentClickPadding =>
            (byte)(ProfileManager.CurrentProfile?.ItemClickPaddingContainers ?? 0);

        /// <remarks>
        ///     Disposal is screened here rather than per call site because both the gump list and a
        ///     control's children hold disposed entries until the next cleanup pass.
        /// </remarks>
        private static void ApplyClickPadding(IGui control, byte padding)
        {
            if (control.IsDisposed)
                return;

            if (control is ItemGump item)
                item.HitTestPadding = padding;

            List<IGui> children = control.Children;

            foreach (IGui child in children)
                ApplyClickPadding(child, padding);
        }

        public override void Update()
        {
            if (IsDisposed)
            {
                return;
            }

            base.Update();

            if (!_gump.World.InGame)
                return;

            if (
                CanPickUp
                && !Client.Game.UO.GameCursor.ItemHold.Enabled
                && Mouse.LButtonPressed
                && UIManager.LastControlMouseDown(MouseButtonType.Left) == this
                && (
                    Mouse.LastLeftButtonClickTime != 0xFFFF_FFFF
                    && Mouse.LastLeftButtonClickTime != 0
                    && Mouse.LastLeftButtonClickTime + Mouse.MOUSE_DELAY_DOUBLE_CLICK
                    < Time.Ticks
                    || CanPickup()
                )
            )
            {
                AttemptPickUp();
            }
            else if (MouseIsOver)
            {
                SelectedObject.Object = _gump.World.Get(LocalSerial);
            }
        }

        public override bool Draw(UltimaBatcher2D batcher, int x, int y)
        {
            if (IsDisposed)
            {
                return false;
            }

            base.Draw(batcher, x, y);

            bool partialHue = IsPartialHue;
            ushort hue = Hue;

            if (HighlightOnMouseOver && MouseIsOver || LocalSerial == SelectedObject.SelectedContainer?.Serial)
            {
                hue = 0x0035;
                partialHue = false;
            }

            Vector3 hueVector = ShaderHueTranslator.GetHueVector(hue, partialHue, 1);

            ref readonly SpriteInfo spriteInfo = ref _isGump
                ? ref Client.Game.UO.Gumps.GetGump(Graphic)
                : ref Client.Game.UO.Arts.GetArt(Graphic);

            if (spriteInfo.Texture != null)
            {
                var rect = new Rectangle(x, y, Width, Height);
                Item item = _gump.World.Items.Get(LocalSerial);
                bool stacked =
                    item != null
                    && !item.IsMulti
                    && !item.IsCoin
                    && item.Amount > 1
                    && item.ItemData.IsStackable;

                Rectangle stackedRect = rect;

                if (stacked)
                {
                    stackedRect.X += 5;
                    stackedRect.Y += 5;
                }

                LowContrastHighlightStyle? lowContrast = GetLowContrastHighlightStyle();
                Rectangle union = stacked ? Rectangle.Union(rect, stackedRect) : rect;

                // Spotlight and fill sit behind both copies; an outline is drawn with its own copy
                // so the later sprite cannot paint over it.
                if (lowContrast == LowContrastHighlightStyle.Spotlight)
                {
                    LowContrastItemHighlighter.DrawSpotlight(
                        batcher,
                        union,
                        LowContrastItemHighlighter.InflateRectangle(union, 4)
                    );
                }
                else if (lowContrast == LowContrastHighlightStyle.Full)
                {
                    LowContrastItemHighlighter.DrawFull(batcher, union);
                }
                else if (lowContrast == LowContrastHighlightStyle.Border)
                {
                    DrawLowContrastBorder(batcher, spriteInfo, rect);
                }

                batcher.Draw(spriteInfo.Texture, rect, spriteInfo.UV, hueVector);

                if (stacked)
                {
                    if (lowContrast == LowContrastHighlightStyle.Border)
                    {
                        DrawLowContrastBorder(batcher, spriteInfo, stackedRect);
                    }

                    batcher.Draw(spriteInfo.Texture, stackedRect, spriteInfo.UV, hueVector);
                }
            }

            return true;
        }

        /// <summary>
        /// Returns the highlight style to draw when the item's colours blend into its container
        /// gump, or <see langword="null"/> when no highlight applies.
        /// </summary>
        private LowContrastHighlightStyle? GetLowContrastHighlightStyle()
        {
            Profile profile = ProfileManager.CurrentProfile;

            if (
                profile == null
                || !profile.GridHighlightLowContrastItems
                || _isGump
                || _gump is not ContainerGump container
            )
            {
                return null;
            }

            Rectangle realBounds = Client.Game.UO.Arts.GetRealArtBounds(Graphic);

            if (
                !LowContrastItemHighlighter.IsLowContrast(
                    Graphic,
                    Hue,
                    IsPartialHue,
                    realBounds,
                    container.GetBackgroundLuminance(),
                    profile.GridHighlightLowContrastMinimum
                )
            )
            {
                return null;
            }

            return (LowContrastHighlightStyle)profile.GridHighlightLowContrastItemsStyle;
        }

        /// <summary>
        /// Outlines one copy of the item. The full UV matches how the sprite itself is drawn, so
        /// the outline lands on the same pixels regardless of the art's transparent padding.
        /// </summary>
        private static void DrawLowContrastBorder(UltimaBatcher2D batcher, in SpriteInfo spriteInfo, Rectangle destination) =>
            LowContrastItemHighlighter.DrawBorder(batcher, spriteInfo.Texture, destination, spriteInfo.UV, spriteInfo.UV);

        public override bool Contains(int x, int y)
        {
            ref readonly SpriteInfo spriteInfo = ref _isGump
                ? ref Client.Game.UO.Gumps.GetGump(Graphic)
                : ref Client.Game.UO.Arts.GetArt(Graphic);

            if (spriteInfo.Texture == null)
            {
                return false;
            }

            x -= Offset.X;
            y -= Offset.Y;

            float scale = 1f;

            if (
                ProfileManager.CurrentProfile != null
                && ProfileManager.CurrentProfile.ScaleItemsInsideContainers
            )
            {
                scale = UIManager.ContainerScale;

                x = (int)(x / scale);
                y = (int)(y / scale);
            }

            if (PixelCheck(x, y))
                return true;

            Item item = _gump.World.Items.Get(LocalSerial);

            // A stack draws a second copy 5px down-right, so its art covers that offset too.
            if (
                item != null
                && !item.IsCoin
                && item.Amount > 1
                && item.ItemData.IsStackable
                && PixelCheck(x - 5, y - 5)
            )
                return true;

            int padding = HitTestPadding; // Local copy to avoid extra deref
            if (padding == 0)
                return false;

            // Screen pixels to sprite pixels, so the margin holds its on-screen size at any container scale.
            return IsWithinPaddedBounds(x, y, scale > 0f ? (int)(padding / scale) : padding, spriteInfo);
        }

        private bool PixelCheck(int x, int y) =>
            _isGump
                ? Client.Game.UO.Gumps.PixelCheck(Graphic, x, y)
                : Client.Game.UO.Arts.PixelCheck(Graphic, x, y);

        /// <summary>
        /// The widened hit area, measured from the art's opaque bounds so the margin sits against the
        /// visible sprite rather than against its transparent border.
        /// </summary>
        /// <param name="x">Cursor X relative to the sprite, in sprite pixels.</param>
        /// <param name="y">Cursor Y relative to the sprite, in sprite pixels.</param>
        /// <param name="spritePadding">Margin in sprite pixels.</param>
        /// <param name="spriteInfo">The sprite being tested.</param>
        /// <returns>Whether the cursor falls inside the widened bounds.</returns>
        private bool IsWithinPaddedBounds(int x, int y, int spritePadding, in SpriteInfo spriteInfo)
        {
            // Gump graphics have no trimmed-bounds table, and an empty entry means the art never reached the atlas builder.
            Rectangle bounds = _isGump ? Rectangle.Empty : Client.Game.UO.Arts.GetRealArtBounds(Graphic);

            if (bounds.Width == 0 || bounds.Height == 0)
                bounds = new Rectangle(0, 0, spriteInfo.UV.Width, spriteInfo.UV.Height);

            return SelectedObject.IsPointInPaddedBounds(bounds, x, y, spritePadding);
        }

        public override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            SelectedObject.Object = _gump.World.Get(LocalSerial);
            base.OnMouseUp(x, y, button);
        }

        public override void OnMouseOver(int x, int y) => SelectedObject.Object = _gump.World.Get(LocalSerial);

        private bool CanPickup()
        {
            Point offset = Mouse.LDragOffset;

            if (
                Math.Abs(offset.X) < Constants.MIN_PICKUP_DRAG_DISTANCE_PIXELS
                && Math.Abs(offset.Y) < Constants.MIN_PICKUP_DRAG_DISTANCE_PIXELS
            )
            {
                return false;
            }

            SplitMenuGump split = UIManager.GetGump<SplitMenuGump>(LocalSerial);

            if (split == null)
            {
                return true;
            }

            split.X = Mouse.LClickPosition.X - 80;
            split.Y = Mouse.LClickPosition.Y - 40;
            UIManager.AttemptDragControl(split, true);
            split.BringOnTop();

            return false;
        }

        public override bool OnMouseDoubleClick(int x, int y, MouseButtonType button)
        {
            if (button != MouseButtonType.Left || _gump.World.TargetManager.IsTargeting)
            {
                return false;
            }

            Item item = _gump.World.Items.Get(LocalSerial);
            Item container;

            if (
                !Keyboard.Ctrl
                && ProfileManager.CurrentProfile.DoubleClickToLootInsideContainers
                && item != null
                && !item.IsDestroyed
                && !item.ItemData.IsContainer
                && item.IsEmpty
                && (container = _gump.World.Items.Get(item.RootContainer)) != null
                && container != _gump.World.Player.Backpack
            )
            {
                GameActions.GrabItem(_gump.World, LocalSerial, item.Amount);
            }
            else
            {
                GameActions.DoubleClick(_gump.World, LocalSerial);
            }

            return true;
        }

        private void AttemptPickUp()
        {
            if (CanPickUp)
            {
                ref readonly SpriteInfo spriteInfo = ref _isGump
                    ? ref Client.Game.UO.Gumps.GetGump(Graphic)
                    : ref Client.Game.UO.Arts.GetArt(Graphic);

                int centerX = spriteInfo.UV.Width >> 1;
                int centerY = spriteInfo.UV.Height >> 1;

                if (
                    ProfileManager.CurrentProfile != null
                    && ProfileManager.CurrentProfile.ScaleItemsInsideContainers
                )
                {
                    float scale = UIManager.ContainerScale;
                    centerX = (int)(centerX * scale);
                    centerY = (int)(centerY * scale);
                }

                if (
                    ProfileManager.CurrentProfile != null
                    && ProfileManager.CurrentProfile.RelativeDragAndDropItems
                )
                {
                    // Click padding lets the grab land outside the art, and this offset also shifts
                    // where a drop lands, so keep the grab point on the item itself.
                    var grab = new Point(
                        Math.Clamp(Mouse.Position.X - ScreenCoordinateX, 0, Width),
                        Math.Clamp(Mouse.Position.Y - ScreenCoordinateY, 0, Height)
                    );

                    var p = new Point(centerX - grab.X, centerY - grab.Y);

                    GameActions.PickUp(_gump.World, LocalSerial, centerX, centerY, offset: p, isGump: _isGump);
                }
                else
                {
                    GameActions.PickUp(_gump.World, LocalSerial, centerX, centerY, isGump: _isGump);
                }
            }
        }
    }
}
