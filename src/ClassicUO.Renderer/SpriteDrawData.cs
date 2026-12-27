#nullable enable

using System;
using Microsoft.Xna.Framework.Graphics;

namespace ClassicUO.Renderer
{
    /// <summary>
    /// Batcher quads recorded for one drawable object, stored relative to the anchor they were
    /// captured at so they can be replayed at a new anchor on a later frame.
    /// </summary>
    public sealed class SpriteDrawData
    {
        /// <summary>Captured quads, stored relative to the capture anchor.</summary>
        internal UltimaBatcher2D.PositionNormalTextureColor4[] Quads =
            Array.Empty<UltimaBatcher2D.PositionNormalTextureColor4>();

        /// <summary>Texture used by each captured quad; parallel to <see cref="Quads"/>.</summary>
        internal Texture2D[] Textures = Array.Empty<Texture2D>();

        /// <summary>Number of sprites recorded.</summary>
        public int Count { get; internal set; }
    }
}
