// SPDX-License-Identifier: BSD-2-Clause

using System.Runtime.CompilerServices;
using ClassicUO.Game.GameObjects;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game
{
    internal static class SelectedObject
    {
        public static Point TranslatedMousePositionByViewport;

        /// <summary>
        ///     Extra world pixels a ground item's clickable area is grown by, already converted from
        ///     the profile's screen-pixel setting through the camera zoom.
        /// </summary>
        public static int GroundItemClickPadding;

        /// <summary>
        ///     Set by a world object whose mouse test only matched because of
        ///     <see cref="GroundItemClickPadding" />, so the selection pass can rank such a claim below
        ///     anything the cursor is genuinely over. Read and cleared by the pass.
        /// </summary>
        public static bool MatchedByPadding;

        public static BaseGameObject Object;
        public static BaseGameObject LastLeftDownObject;
        public static Entity HealthbarObject;
        public static Item SelectedContainer;
        public static Item CorpseObject;

        private static readonly bool[,] _InternalArea = new bool[44, 44];

        static SelectedObject()
        {
            for (int y = 21, i = 0; y >= 0; --y, i++)
            {
                for (int x = 0; x < 22; x++)
                {
                    if (x < i)
                    {
                        continue;
                    }

                    _InternalArea[x, y] = _InternalArea[43 - x, 43 - y] = _InternalArea[43 - x, y] = _InternalArea[x, 43 - y] = true;
                }
            }
        }


        /// <summary>
        ///     Tests a point against <paramref name="bounds" /> grown by <paramref name="padding" /> on
        ///     every side.
        /// </summary>
        /// <param name="bounds">Sprite-space bounds of the art.</param>
        /// <param name="x">Point X, in the same space as <paramref name="bounds" />.</param>
        /// <param name="y">Point Y, in the same space as <paramref name="bounds" />.</param>
        /// <param name="padding">Pixels to grow by, in the same space.</param>
        /// <returns>Whether the point falls inside the grown bounds.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsPointInPaddedBounds(in Rectangle bounds, int x, int y, int padding) =>
            x >= bounds.X - padding
            && x < bounds.X + bounds.Width + padding
            && y >= bounds.Y - padding
            && y < bounds.Y + bounds.Height + padding;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool IsPointInLand(int x, int y)
        {
            x = TranslatedMousePositionByViewport.X - x;
            y = TranslatedMousePositionByViewport.Y - y;

            return x is >= 0 and < 44 && y is >= 0 and < 44 && _InternalArea[x, y];
        }

        public static bool IsPointInStretchedLand(ref UltimaBatcher2D.YOffsets yOffsets, int x, int y)
        {
            //y -= 22;
            x += 22;

            int testX = TranslatedMousePositionByViewport.X - x;
            int testY = TranslatedMousePositionByViewport.Y;

            int y0 = -yOffsets.Top;
            int y1 = 22 - yOffsets.Left;
            int y2 = 44 - yOffsets.Bottom;
            int y3 = 22 - yOffsets.Right;


            return testY >= testX * (y1 - y0) / -22 + y + y0 && testY >= testX * (y3 - y0) / 22 + y + y0 && testY <= testX * (y3 - y2) / 22 + y + y2 && testY <= testX * (y1 - y2) / -22 + y + y2;
        }
    }
}
