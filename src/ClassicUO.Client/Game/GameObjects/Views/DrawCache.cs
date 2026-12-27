#nullable enable

using System;
using ClassicUO.Configuration;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.GameObjects
{
    public abstract partial class GameObject
    {
        internal static long DrawCacheHits;
        internal static long DrawCacheMisses;

        private SpriteDrawData? _drawCache;
        private DrawCacheKey _drawCacheKey;

        /// <summary>
        /// Draws through the recorded-quad cache when the object supports it and its draw inputs are
        /// unchanged, otherwise falls back to <see cref="Draw"/> and records the result.
        /// </summary>
        /// <param name="batcher">Batcher receiving the draw.</param>
        /// <param name="posX">Object anchor X for this frame.</param>
        /// <param name="posY">Object anchor Y for this frame.</param>
        /// <param name="depth">Object depth for this frame.</param>
        /// <returns>Whether the object drew anything.</returns>
        internal bool DrawCached(UltimaBatcher2D batcher, int posX, int posY, float depth)
        {
            if (
                ProfileManager.CurrentProfile?.CacheObjectDraws != true
                || !TryBuildDrawCacheKey(out DrawCacheKey key)
            )
            {
                _drawCache = null;

                return Draw(batcher, posX, posY, depth);
            }

            if (_drawCache != null && _drawCacheKey.Equals(in key))
            {
                if (batcher.ReplaySprites(_drawCache, posX, posY, depth))
                {
                    ++DrawCacheHits;

                    OnCachedDrawReplay(posX, posY);

                    return true;
                }
            }

            int start = batcher.SpriteCount;
            bool drawn = Draw(batcher, posX, posY, depth);

            if (!drawn)
            {
                _drawCache = null;

                return false;
            }

            _drawCache ??= new SpriteDrawData();
            batcher.CaptureSprites(_drawCache, start, posX, posY, depth);
            _drawCacheKey = key;
            ++DrawCacheMisses;

            return true;
        }

        /// <summary>Snapshots this object's draw inputs, or returns false when it should be drawn live.</summary>
        internal virtual bool TryBuildDrawCacheKey(out DrawCacheKey key)
        {
            key = default;

            return false;
        }

        /// <summary>Runs the side effects the object's Draw normally performs, for a cache replay.</summary>
        internal virtual void OnCachedDrawReplay(int posX, int posY) { }

        /// <summary>Drops the recorded draw, for example when the object is destroyed.</summary>
        internal void ClearDrawCache() => _drawCache = null;
    }

    /// <summary>Profile settings that can change how a cached Land or Static draw looks.</summary>
    internal struct DrawProfileKey
    {
        /// <summary>Whether the selected object gets the highlight hue.</summary>
        internal bool HighlightGameObjects;

        /// <summary>Whether distant objects are recolored.</summary>
        internal bool NoColorObjectsOutOfRange;

        /// <summary>Whether a dead player recolors objects.</summary>
        internal bool EnableBlackWhiteEffect;

        /// <summary>Whether the display-radius ring is highlighted.</summary>
        internal bool DisplayRadius;

        /// <summary>Distance at which the display-radius ring is drawn.</summary>
        internal int DisplayRadiusDistance;

        /// <summary>Hue of the display-radius ring.</summary>
        internal ushort DisplayRadiusHue;

        /// <summary>Whether shadows are enabled globally.</summary>
        internal bool ShadowsEnabled;

        /// <summary>Whether statics cast shadows.</summary>
        internal bool ShadowsStatics;

        internal bool Equals(in DrawProfileKey other) =>
            HighlightGameObjects == other.HighlightGameObjects
            && NoColorObjectsOutOfRange == other.NoColorObjectsOutOfRange
            && EnableBlackWhiteEffect == other.EnableBlackWhiteEffect
            && DisplayRadius == other.DisplayRadius
            && DisplayRadiusDistance == other.DisplayRadiusDistance
            && DisplayRadiusHue == other.DisplayRadiusHue
            && ShadowsEnabled == other.ShadowsEnabled
            && ShadowsStatics == other.ShadowsStatics;
    }

    /// <summary>Snapshot of the object and world state a cached Land or Static draw was built from.</summary>
    internal struct DrawCacheKey
    {
        /// <summary>Relevant profile settings.</summary>
        internal DrawProfileKey Profile;

        /// <summary>Object graphic.</summary>
        internal ushort Graphic;

        /// <summary>Effective graphic after tree-to-stump replacement.</summary>
        internal ushort DisplayGraphic;

        /// <summary>Object hue.</summary>
        internal ushort Hue;

        /// <summary>Object alpha, including transparency fades.</summary>
        internal byte AlphaHue;

        /// <summary>Whether this object is the selected object.</summary>
        internal bool IsSelected;

        /// <summary>Player view range used for out-of-range hueing.</summary>
        internal int ClientViewRange;

        /// <summary>Object distance when either distance-based hue option is enabled.</summary>
        internal int Distance;

        /// <summary>Whether the player exists.</summary>
        internal bool HasPlayer;

        /// <summary>Whether the player is dead.</summary>
        internal bool PlayerIsDead;

        /// <summary>Player Z when the display-radius ring is enabled.</summary>
        internal sbyte PlayerZ;

        /// <summary>Object Z when the draw depends on it (stretched land or display radius).</summary>
        internal sbyte Z;

        /// <summary>Whether the land tile is stretched.</summary>
        internal bool IsStretched;

        /// <summary>Stretched-land top offset.</summary>
        internal int YOffsetTop;

        /// <summary>Stretched-land right offset.</summary>
        internal int YOffsetRight;

        /// <summary>Stretched-land left offset.</summary>
        internal int YOffsetLeft;

        /// <summary>Stretched-land bottom offset.</summary>
        internal int YOffsetBottom;

        /// <summary>Stretched-land top normal.</summary>
        internal Vector3 NormalTop;

        /// <summary>Stretched-land right normal.</summary>
        internal Vector3 NormalRight;

        /// <summary>Stretched-land left normal.</summary>
        internal Vector3 NormalLeft;

        /// <summary>Stretched-land bottom normal.</summary>
        internal Vector3 NormalBottom;

        /// <summary>Animated-static frame offset.</summary>
        internal sbyte AnimOffset;

        /// <summary>Whether an outline color is set.</summary>
        internal bool HasOutlineColor;

        /// <summary>Outline color when <see cref="HasOutlineColor"/> is true.</summary>
        internal Color OutlineColor;

        internal bool Equals(in DrawCacheKey other) =>
            Profile.Equals(in other.Profile)
            && Graphic == other.Graphic
            && DisplayGraphic == other.DisplayGraphic
            && Hue == other.Hue
            && AlphaHue == other.AlphaHue
            && IsSelected == other.IsSelected
            && ClientViewRange == other.ClientViewRange
            && Distance == other.Distance
            && HasPlayer == other.HasPlayer
            && PlayerIsDead == other.PlayerIsDead
            && PlayerZ == other.PlayerZ
            && Z == other.Z
            && IsStretched == other.IsStretched
            && YOffsetTop == other.YOffsetTop
            && YOffsetRight == other.YOffsetRight
            && YOffsetLeft == other.YOffsetLeft
            && YOffsetBottom == other.YOffsetBottom
            && NormalTop == other.NormalTop
            && NormalRight == other.NormalRight
            && NormalLeft == other.NormalLeft
            && NormalBottom == other.NormalBottom
            && AnimOffset == other.AnimOffset
            && HasOutlineColor == other.HasOutlineColor
            && OutlineColor == other.OutlineColor;
    }
}
