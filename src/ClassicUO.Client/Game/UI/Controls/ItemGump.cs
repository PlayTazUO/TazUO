// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Input;
using ClassicUO.Assets;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using ClassicUO.Game.Scenes;

namespace ClassicUO.Game.UI.Controls
{
    public class ItemGump : Control
    {
        private ushort _graphic;
        private readonly bool _is_gump;
        private readonly Gump _gump;

        public ItemGump(Gump gump, uint serial, ushort graphic, ushort hue, int x, int y, bool is_gump = false)
        {
            _gump = gump;
            _is_gump = is_gump;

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

            SetTooltip(serial);
        }

        public ushort Graphic
        {
            get => _graphic;
            set
            {
                _graphic = value;

                ref readonly SpriteInfo spriteInfo = ref _is_gump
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
                IsPartialHue = !_is_gump && Client.Game.UO.FileManager.TileData.GetStaticTile(value).IsPartialHue;
            }
        }

        public ushort Hue { get; set; }
        public bool IsPartialHue { get; set; }
        public bool HighlightOnMouseOver { get; set; }
        public bool CanPickUp { get; set; }

        public override void Update()
        {
            if (IsDisposed)
            {
                return;
            }

            base.Update();

            if (_gump.World.InGame)
            {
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

            ref readonly SpriteInfo spriteInfo = ref _is_gump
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
                var stackedRect = rect;

                if (stacked)
                {
                    stackedRect.X += 5;
                    stackedRect.Y += 5;
                }

                DrawLowContrastHighlight(batcher, spriteInfo, rect, stacked ? stackedRect : null);

                batcher.Draw(spriteInfo.Texture, rect, spriteInfo.UV, hueVector);

                if (stacked)
                {
                    batcher.Draw(spriteInfo.Texture, stackedRect, spriteInfo.UV, hueVector);
                }
            }

            return true;
        }

        /// <summary>
        /// Draws the configured low-contrast highlight (outline, spotlight or fill) behind the
        /// item when the item's colours blend into its container gump.
        /// </summary>
        private void DrawLowContrastHighlight(
            UltimaBatcher2D batcher,
            in SpriteInfo spriteInfo,
            Rectangle destination,
            Rectangle? stackedDestination
        )
        {
            Profile profile = ProfileManager.CurrentProfile;

            if (
                profile == null
                || !profile.GridHighlightLowContrastItems
                || _is_gump
                || _gump is not ContainerGump container
            )
            {
                return;
            }

            Rectangle realBounds = Client.Game.UO.Arts.GetRealArtBounds(Graphic);

            if (realBounds.Width <= 0 || realBounds.Height <= 0)
            {
                return;
            }

            double backgroundLuminance = container.GetBackgroundLuminance();

            if (
                !LowContrastItemHighlighter.IsLowContrast(
                    Graphic,
                    Hue,
                    IsPartialHue,
                    realBounds,
                    backgroundLuminance,
                    profile.GridHighlightLowContrastMinimum
                )
            )
            {
                return;
            }

            Rectangle union = stackedDestination.HasValue
                ? Rectangle.Union(destination, stackedDestination.Value)
                : destination;
            var source = new Rectangle(
                spriteInfo.UV.X + realBounds.X,
                spriteInfo.UV.Y + realBounds.Y,
                realBounds.Width,
                realBounds.Height
            );

            switch ((LowContrastHighlightStyle)profile.GridHighlightLowContrastItemsStyle)
            {
                case LowContrastHighlightStyle.Spotlight:
                    LowContrastItemHighlighter.DrawSpotlight(
                        batcher,
                        union,
                        LowContrastItemHighlighter.InflateRectangle(union, 4)
                    );
                    break;

                case LowContrastHighlightStyle.Full:
                    LowContrastItemHighlighter.DrawFull(batcher, union);
                    break;

                default:
                    LowContrastItemHighlighter.DrawBorder(batcher, spriteInfo.Texture, destination, source, spriteInfo.UV);

                    if (stackedDestination.HasValue)
                    {
                        LowContrastItemHighlighter.DrawBorder(
                            batcher,
                            spriteInfo.Texture,
                            stackedDestination.Value,
                            source,
                            spriteInfo.UV
                        );
                    }
                    break;
            }
        }

        public override bool Contains(int x, int y)
        {
            ref readonly SpriteInfo spriteInfo = ref _is_gump
                ? ref Client.Game.UO.Gumps.GetGump(Graphic)
                : ref Client.Game.UO.Arts.GetArt(Graphic);

            if (spriteInfo.Texture == null)
            {
                return false;
            }

            x -= Offset.X;
            y -= Offset.Y;

            if (
                ProfileManager.CurrentProfile != null
                && ProfileManager.CurrentProfile.ScaleItemsInsideContainers
            )
            {
                float scale = UIManager.ContainerScale;

                x = (int)(x / scale);
                y = (int)(y / scale);
            }

            if (_is_gump)
            {
                if (Client.Game.UO.Gumps.PixelCheck(Graphic, x, y))
                {
                    return true;
                }

                Item item = _gump.World.Items.Get(LocalSerial);

                if (item != null && !item.IsCoin && item.Amount > 1 && item.ItemData.IsStackable)
                {
                    if (Client.Game.UO.Gumps.PixelCheck(Graphic, x - 5, y - 5))
                    {
                        return true;
                    }
                }
            }
            else
            {
                if (Client.Game.UO.Arts.PixelCheck(Graphic, x, y))
                {
                    return true;
                }

                Item item = _gump.World.Items.Get(LocalSerial);

                if (item != null && !item.IsCoin && item.Amount > 1 && item.ItemData.IsStackable)
                {
                    if (Client.Game.UO.Arts.PixelCheck(Graphic, x - 5, y - 5))
                    {
                        return true;
                    }
                }
            }

            return false;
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
                ref readonly SpriteInfo spriteInfo = ref _is_gump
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
                    var p = new Point(
                        centerX - (Mouse.Position.X - ScreenCoordinateX),
                        centerY - (Mouse.Position.Y - ScreenCoordinateY)
                    );

                    GameActions.PickUp(_gump.World, LocalSerial, centerX, centerY, offset: p, isGump: _is_gump);
                }
                else
                {
                    GameActions.PickUp(_gump.World, LocalSerial, centerX, centerY, isGump: _is_gump);
                }
            }
        }
    }
}
