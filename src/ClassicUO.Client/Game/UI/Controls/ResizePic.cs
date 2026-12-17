// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using ClassicUO.Assets;
using ClassicUO.Renderer;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace ClassicUO.Game.UI.Controls
{
    public class ResizePic : Control
    {
        private int _maxIndex;

        public ResizePic(ushort graphic)
        {
            CanMove = true;
            CanCloseWithRightClick = true;
            Graphic = graphic;

            for (_maxIndex = 0; _maxIndex < 9; ++_maxIndex)
            {
                if (Client.Game.UO.Gumps.GetGump((ushort)(Graphic + _maxIndex)).Texture == null)
                {
                    break;
                }
            }
        }

        public ResizePic(List<string> parts) : this(UInt16Converter.Parse(parts[3]))
        {
            X = int.Parse(parts[1]);
            Y = int.Parse(parts[2]);
            Width = int.Parse(parts[4]);
            Height = int.Parse(parts[5]);
            IsFromServer = true;
        }

        public ushort Graphic { get; }

        /// <summary>
        /// Pixel-accurate hit test: true only when (<paramref name="x"/>, <paramref name="y"/>) lands on an opaque
        /// pixel of one of the nine pieces, laid out the same way <see cref="Draw"/> lays them out.
        /// </summary>
        /// <param name="x">X relative to this control.</param>
        /// <param name="y">Y relative to this control.</param>
        /// <returns>Whether the point hits a visible pixel of the frame or its center.</returns>
        /// <remarks>
        /// Edges and the center are tiled, so each is only tested when the control leaves room for it beyond the
        /// corners: a horizontal strip needs leftover width, a vertical strip leftover height. A piece that is drawn
        /// but skipped here becomes a hole clicks fall through.
        /// </remarks>
        public override bool Contains(int x, int y)
        {
            x -= Offset.X;
            y -= Offset.Y;

            // Piece indices (see GetTexture), clockwise round the frame with the center last:
            // 0 top-left, 1 top, 2 top-right, 3 left, 4 right, 5 bottom-left, 6 bottom, 7 bottom-right, 8 center.
            Texture2D texture0 = GetTexture(0, out Rectangle bounds0);
            Texture2D texture1 = GetTexture(1, out Rectangle bounds1);
            Texture2D texture2 = GetTexture(2, out Rectangle bounds2);
            Texture2D texture3 = GetTexture(3, out Rectangle bounds3);
            Texture2D texture4 = GetTexture(4, out Rectangle bounds4);
            Texture2D texture5 = GetTexture(5, out Rectangle bounds5);
            Texture2D texture6 = GetTexture(6, out Rectangle bounds6);
            Texture2D texture7 = GetTexture(7, out Rectangle bounds7);
            Texture2D texture8 = GetTexture(8, out Rectangle bounds8);

            // Compensate for edge pieces thinner than their neighboring corners, matching Draw.
            int offsetTop = Math.Max(bounds0.Height, bounds2.Height) - bounds1.Height;
            int offsetBottom = Math.Max(bounds5.Height, bounds7.Height) - bounds6.Height;
            int offsetLeft = Math.Abs(Math.Max(bounds0.Width, bounds5.Width) - bounds2.Width);
            int offsetRight = Math.Max(bounds2.Width, bounds7.Width) - bounds4.Width;

            // Top-left corner.
            if (PixelsInXY(ref bounds0, Graphic, x, y))
            {
                return true;
            }

            // Top edge, tiled across the width left between the top corners.
            int DW = Width - bounds0.Width - bounds2.Width;

            if (DW >= 1 && PixelsInXY(ref bounds1, (ushort)(Graphic + 1), x - bounds0.Width, y, DW))
            {
                return true;
            }

            // Top-right corner.
            if (
                PixelsInXY(
                    ref bounds2,
                    (ushort)(Graphic + 2),
                    x - (Width - bounds2.Width),
                    y - offsetTop
                )
            )
            {
                return true;
            }

            // Left edge, tiled down the height left between the left corners.
            int DH = Height - bounds0.Height - bounds5.Height;

            if (
                DH >= 1
                && PixelsInXY(
                    ref bounds3,
                    (ushort)(Graphic + 3),
                    x /*- offsetLeft*/
                    ,
                    y - bounds0.Height,
                    0,
                    DH
                )
            )
            {
                return true;
            }

            // Right edge, tiled down the height left between the right corners.
            DH = Height - bounds2.Height - bounds7.Height;

            if (
                DH >= 1
                && PixelsInXY(
                    ref bounds4,
                    (ushort)(Graphic + 5),
                    x
                        - (
                            Width - bounds4.Width /*- offsetRight*/
                        ),
                    y - bounds2.Height,
                    0,
                    DH
                )
            )
            {
                return true;
            }

            // Bottom-left corner.
            if (PixelsInXY(ref bounds5, (ushort)(Graphic + 6), x, y - (Height - bounds5.Height)))
            {
                return true;
            }

            // Bottom edge, tiled across the width left between the bottom corners. Gated on that width, not on
            // leftover height: Draw always draws this strip, so a frame exactly as tall as its corners still has it.
            // Subtracts the top-right corner's width where Draw uses the bottom-right's; equal in standard art.
            DW = Width - bounds5.Width - bounds2.Width;

            if (
                DW >= 1
                && PixelsInXY(
                    ref bounds6,
                    (ushort)(Graphic + 7),
                    x - bounds5.Width,
                    y - (Height - bounds6.Height - offsetBottom),
                    DW
                )
            )
            {
                return true;
            }

            // Bottom-right corner.
            if (
                PixelsInXY(
                    ref bounds7,
                    (ushort)(Graphic + 8),
                    x - (Width - bounds7.Width),
                    y - (Height - bounds7.Height)
                )
            )
            {
                return true;
            }

            // Center, tiled over the area inside the frame; skipped when the frame is no larger than its corners.
            DW = Width - bounds0.Width - bounds2.Width;
            DW += offsetLeft + offsetRight;
            DH = Height - bounds2.Height - bounds7.Height;

            if (
                DW >= 1
                && DH >= 1
                && PixelsInXY(
                    ref bounds8,
                    (ushort)(Graphic + 4),
                    x - bounds0.Width,
                    y - bounds0.Height,
                    DW,
                    DH
                )
            )
            {
                return true;
            }

            return false;
        }

        /// <summary>
        /// Tests one piece at a point relative to the piece's origin, wrapping the point into the texture so tiled
        /// pieces repeat.
        /// </summary>
        /// <param name="bounds">The piece's texture bounds.</param>
        /// <param name="graphic">The piece's gump graphic, for the pixel lookup.</param>
        /// <param name="x">X relative to the piece's origin.</param>
        /// <param name="y">Y relative to the piece's origin.</param>
        /// <param name="width">Area the piece is tiled across; 0 for a single, untiled copy.</param>
        /// <param name="height">Area the piece is tiled down; 0 for a single, untiled copy.</param>
        /// <returns>Whether the point is inside that area and on an opaque pixel.</returns>
        private static bool PixelsInXY(
            ref Rectangle bounds,
            ushort graphic,
            int x,
            int y,
            int width = 0,
            int height = 0
        )
        {
            if (bounds.Width == 0 || bounds.Height == 0)
            {
                return false;
            }

            int textureWidth = bounds.Width;
            int textureHeight = bounds.Height;

            // Default before the range check, so an untiled piece rejects points past its edge; the wrap loops
            // below would otherwise fold the first row or column beyond it back onto the texture.
            if (width == 0)
            {
                width = textureWidth;
            }

            if (height == 0)
            {
                height = textureHeight;
            }

            if (x < 0 || y < 0 || x >= width || y >= height)
            {
                return false;
            }

            while (x >= textureWidth && width >= textureWidth)
            {
                x -= textureWidth;
                width -= textureWidth;
            }

            if (x < 0 || x > width)
            {
                return false;
            }

            while (y >= textureHeight && height >= textureHeight)
            {
                y -= textureHeight;
                height -= textureHeight;
            }

            if (y < 0 || y > height)
            {
                return false;
            }

            return Client.Game.UO.Gumps.PixelCheck(graphic, x, y);
        }

        public override bool Draw(UltimaBatcher2D batcher, int x, int y)
        {
            if (batcher.ClipBegin(x, y, Width, Height))
            {
                Vector3 hueVector = ShaderHueTranslator.GetHueVector(0, false, Alpha, true);

                DrawInternal(batcher, x, y, hueVector);
                base.Draw(batcher, x, y);

                batcher.ClipEnd();
            }

            return true;
        }

        private void DrawInternal(UltimaBatcher2D batcher, int x, int y, Vector3 color)
        {
            Texture2D texture0 = GetTexture(0, out Rectangle bounds0);
            Texture2D texture1 = GetTexture(1, out Rectangle bounds1);
            Texture2D texture2 = GetTexture(2, out Rectangle bounds2);
            Texture2D texture3 = GetTexture(3, out Rectangle bounds3);
            Texture2D texture4 = GetTexture(4, out Rectangle bounds4);
            Texture2D texture5 = GetTexture(5, out Rectangle bounds5);
            Texture2D texture6 = GetTexture(6, out Rectangle bounds6);
            Texture2D texture7 = GetTexture(7, out Rectangle bounds7);
            Texture2D texture8 = GetTexture(8, out Rectangle bounds8);

            int offsetTop = Math.Max(bounds0.Height, bounds2.Height) - bounds1.Height;
            int offsetBottom = Math.Max(bounds5.Height, bounds7.Height) - bounds6.Height;
            int offsetLeft = Math.Abs(Math.Max(bounds0.Width, bounds5.Width) - bounds2.Width);
            int offsetRight = Math.Max(bounds2.Width, bounds7.Width) - bounds4.Width;

            if (texture0 != null)
            {
                batcher.Draw(texture0, new Vector2(x, y), bounds0, color);
            }

            if (texture1 != null)
            {
                batcher.DrawTiled(
                    texture1,
                    new Rectangle(
                        x + bounds0.Width,
                        y,
                        Width - bounds0.Width - bounds2.Width,
                        bounds1.Height
                    ),
                    bounds1,
                    color
                );
            }

            if (texture2 != null)
            {
                batcher.Draw(
                    texture2,
                    new Vector2(x + (Width - bounds2.Width), y + offsetTop),
                    bounds2,
                    color
                );
            }

            if (texture3 != null)
            {
                batcher.DrawTiled(
                    texture3,
                    new Rectangle(
                        x,
                        y + bounds0.Height,
                        bounds3.Width,
                        Height - bounds0.Height - bounds5.Height
                    ),
                    bounds3,
                    color
                );
            }

            if (texture4 != null)
            {
                batcher.DrawTiled(
                    texture4,
                    new Rectangle(
                        x + (Width - bounds4.Width),
                        y + bounds2.Height,
                        bounds4.Width,
                        Height - bounds2.Height - bounds7.Height
                    ),
                    bounds4,
                    color
                );
            }

            if (texture5 != null)
            {
                batcher.Draw(
                    texture5,
                    new Vector2(x, y + (Height - bounds5.Height)),
                    bounds5,
                    color
                );
            }

            if (texture6 != null)
            {
                batcher.DrawTiled(
                    texture6,
                    new Rectangle(
                        x + bounds5.Width,
                        y + (Height - bounds6.Height - offsetBottom),
                        Width - bounds5.Width - bounds7.Width,
                        bounds6.Height
                    ),
                    bounds6,
                    color
                );
            }

            if (texture7 != null)
            {
                batcher.Draw(
                    texture7,
                    new Vector2(x + (Width - bounds7.Width), y + (Height - bounds7.Height)),
                    bounds7,
                    color
                );
            }

            if (texture8 != null)
            {
                batcher.DrawTiled(
                    texture8,
                    new Rectangle(
                        x + bounds0.Width,
                        y + bounds0.Height,
                        (Width - bounds0.Width - bounds2.Width) + (offsetLeft + offsetRight),
                        Height - bounds2.Height - bounds7.Height
                    ),
                    bounds8,
                    color
                );
            }
        }

        private Texture2D GetTexture(int index, out Rectangle bounds)
        {
            if (index >= 0 && index <= _maxIndex)
            {
                if (index >= 8)
                {
                    index = 4;
                }
                else if (index >= 4)
                {
                    ++index;
                }

                ref readonly SpriteInfo gumpInfo = ref Client.Game.UO.Gumps.GetGump(
                    (ushort)(Graphic + index)
                );

                bounds = gumpInfo.UV;
                return gumpInfo.Texture;
            }

            bounds = Rectangle.Empty;
            return null;
        }
    }
}
