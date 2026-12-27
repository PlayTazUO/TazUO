#nullable enable

using ClassicUO.Configuration;
using ClassicUO.Game.Managers.SpellVisualRange;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.GameObjects
{
    public sealed partial class Land
    {
        /// <inheritdoc/>
        internal override bool TryBuildDrawCacheKey(out DrawCacheKey key)
        {
            key = default;

            if (!AllowedToDraw || IsDestroyed)
            {
                return false;
            }

            Profile profile = _profile;

            if (profile == null || SpellVisualRangeManager.Instance.ShouldShowSpellIndicators())
            {
                return false;
            }

            if (profile.AnimatedWaterEffect && TileData.IsWet)
            {
                return false;
            }

            bool distanceRelevant = profile.NoColorObjectsOutOfRange || profile.DisplayRadius;

            key = new DrawCacheKey
            {
                Graphic = Graphic,
                DisplayGraphic = Graphic,
                Hue = Hue,
                AlphaHue = AlphaHue,
                IsSelected = ReferenceEquals(SelectedObject.Object, this),
                Profile = new DrawProfileKey
                {
                    HighlightGameObjects = profile.HighlightGameObjects,
                    NoColorObjectsOutOfRange = profile.NoColorObjectsOutOfRange,
                    EnableBlackWhiteEffect = profile.EnableBlackWhiteEffect,
                    DisplayRadius = profile.DisplayRadius,
                    DisplayRadiusDistance = profile.DisplayRadiusDistance,
                    DisplayRadiusHue = profile.DisplayRadiusHue,
                    ShadowsEnabled = profile.ShadowsEnabled,
                    ShadowsStatics = profile.ShadowsStatics,
                },
                ClientViewRange = World.ClientViewRange,
                Distance = distanceRelevant ? Distance : 0,
                HasPlayer = World.Player != null,
                PlayerIsDead = World.Player != null && World.Player.IsDead,
                Z = IsStretched ? Z : (sbyte)0,
                IsStretched = IsStretched,
            };

            if (IsStretched)
            {
                key.YOffsetTop = YOffsets.Top;
                key.YOffsetRight = YOffsets.Right;
                key.YOffsetLeft = YOffsets.Left;
                key.YOffsetBottom = YOffsets.Bottom;
                key.NormalTop = NormalTop;
                key.NormalRight = NormalRight;
                key.NormalLeft = NormalLeft;
                key.NormalBottom = NormalBottom;
            }

            return true;
        }

        /// <inheritdoc/>
        internal override void OnCachedDrawReplay(int posX, int posY)
        {
            if (ReferenceEquals(SelectedObject.Object, this))
            {
                SpellVisualRangeManager.Instance.LastCursorTileLoc = new Vector2(X, Y);
            }
        }
    }
}
