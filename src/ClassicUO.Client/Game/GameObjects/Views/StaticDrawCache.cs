#nullable enable

using ClassicUO.Configuration;
using ClassicUO.Game.Managers.SpellVisualRange;
using ClassicUO.Game.Scenes;
using ClassicUO.IO;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.GameObjects
{
    public sealed partial class Static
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

            if (profile.AnimatedWaterEffect && ItemData.IsWet)
            {
                return false;
            }

            ushort displayGraphic = GetDisplayGraphic(Graphic);
            ref UOFileIndex index = ref Client.Game.UO.FileManager.Arts.File.GetValidRefEntry(
                displayGraphic + 0x4000
            );

            bool displayRadius = profile.DisplayRadius;
            bool distanceRelevant = profile.NoColorObjectsOutOfRange || displayRadius;
            Color? outline = OutlineColor;

            key = new DrawCacheKey
            {
                Graphic = Graphic,
                DisplayGraphic = displayGraphic,
                Hue = Hue,
                AlphaHue = AlphaHue,
                IsSelected = ReferenceEquals(SelectedObject.Object, this),
                Profile = new DrawProfileKey
                {
                    HighlightGameObjects = profile.HighlightGameObjects,
                    NoColorObjectsOutOfRange = profile.NoColorObjectsOutOfRange,
                    EnableBlackWhiteEffect = profile.EnableBlackWhiteEffect,
                    DisplayRadius = displayRadius,
                    DisplayRadiusDistance = profile.DisplayRadiusDistance,
                    DisplayRadiusHue = profile.DisplayRadiusHue,
                    ShadowsEnabled = profile.ShadowsEnabled,
                    ShadowsStatics = profile.ShadowsStatics,
                },
                ClientViewRange = World.ClientViewRange,
                Distance = distanceRelevant ? Distance : 0,
                HasPlayer = World.Player != null,
                PlayerIsDead = World.Player != null && World.Player.IsDead,
                PlayerZ = displayRadius && World.Player != null ? World.Player.Z : (sbyte)0,
                Z = displayRadius ? Z : (sbyte)0,
                AnimOffset = index.AnimOffset,
                HasOutlineColor = outline.HasValue,
                OutlineColor = outline ?? default,
            };

            return true;
        }

        /// <inheritdoc/>
        internal override void OnCachedDrawReplay(int posX, int posY)
        {
            if (ReferenceEquals(SelectedObject.Object, this))
            {
                SpellVisualRangeManager.Instance.LastCursorTileLoc = new Vector2(X, Y);
            }

            if (_isLight && GameScene.Instance != null)
            {
                GameScene.Instance.AddLight(this, this, posX + LIGHT_OFFSET, posY + LIGHT_OFFSET);
            }
        }
    }
}
