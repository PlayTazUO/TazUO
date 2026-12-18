// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Scenes;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.IO;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using MathHelper = ClassicUO.Utility.MathHelper;
using ClassicUO.Assets;

namespace ClassicUO.Game.GameObjects
{
    public partial class Item
    {
        // Corpses draw a few pixels above their tile anchor.
        private const int CORPSE_DRAW_LIFT = 3;
        // Corpse sprites are split at their anchor and drawn forward so they cover the land of the rows in front:
        // the part above the anchor by CORPSE_DEPTH_BAND, the part below by CORPSE_LOWER_SLICE_ROWS more rows.
        private const float CORPSE_DEPTH_BAND = RenderDepth.Mobile;
        private const int CORPSE_LOWER_SLICE_ROWS = 2;

        private static EquipConvData? _equipConvData;

        public override bool Draw(UltimaBatcher2D batcher, int posX, int posY, float depth)
        {
            if (IsDestroyed)
            {
                return false;
            }

            if (
                _isLight
                || DisplayedGraphic >= 0x3E02 && DisplayedGraphic <= 0x3E0B
                || DisplayedGraphic >= 0x3914 && DisplayedGraphic <= 0x3929
            )
            {
                Client.Game.GetScene<GameScene>().AddLight(this, this, posX + 22, posY + 22);
            }

            if (!AllowedToDraw)
            {
                return false;
            }

            //Engine.DebugInfo.ItemsRendered++;
            Vector3 hueVec;

            posX += (int)Offset.X;
            posY += (int)(Offset.Y + Offset.Z);

            float alpha = AlphaHue / 255f;

            if (IsCorpse)
            {
                hueVec = ShaderHueTranslator.GetHueVector(0, false, alpha);
                return DrawCorpse(batcher, posX, posY - CORPSE_DRAW_LIFT, hueVec, depth);
            }

            bool isSelected = ReferenceEquals(SelectedObject.Object, this);
            ushort hue = Hue;
            ushort graphic = DisplayedGraphic;
            bool partial = ItemData.IsPartialHue;
            if (ProfileManager.CurrentProfile.AutoAvoidObstacules) {
                if  (StaticFilters.isHumanAndMonster(graphic))
                {
                    if (StaticFilters.IsOutStamina(World))
                    {
                        Client.Game.UO.FileManager.TileData.StaticData[Graphic].SetImpassable(true);
                    }
                    else
                    {
                        Client.Game.UO.FileManager.TileData.StaticData[Graphic].SetImpassable(false);
                    }

                }
            }

            if (OnGround)
            {
                if (ItemData.IsAnimated)
                {
                    if (ProfileManager.CurrentProfile.FieldsType == 2)
                    {
                        if (StaticFilters.IsFireField(Graphic))
                        {
                            graphic = Constants.FIELD_REPLACE_GRAPHIC;
                            hue = 0x0020;
                        }
                        else if (StaticFilters.IsParalyzeField(Graphic))
                        {
                            graphic = Constants.FIELD_REPLACE_GRAPHIC;
                            hue = 0x0058;
                        }
                        else if (StaticFilters.IsEnergyField(Graphic))
                        {
                            graphic = Constants.FIELD_REPLACE_GRAPHIC;
                            hue = 0x0070;
                        }
                        else if (StaticFilters.IsPoisonField(Graphic))
                        {
                            graphic = Constants.FIELD_REPLACE_GRAPHIC;
                            hue = 0x0044;
                        }
                        else if (StaticFilters.IsWallOfStone(Graphic))
                        {
                            graphic = Constants.FIELD_REPLACE_GRAPHIC;
                            hue = 0x038A;
                        }
                    }
                }

                if (ItemData.IsContainer && SelectedObject.SelectedContainer == this)
                {
                    hue = 0x0035;
                    partial = false;
                }
            }

            if (
                ProfileManager.CurrentProfile.HighlightGameObjects
                && isSelected
            )
            {
                hue = Constants.HIGHLIGHT_CURRENT_OBJECT_HUE;
                partial = false;
            }
            else if (
                ProfileManager.CurrentProfile.NoColorObjectsOutOfRange
                && Distance > World.ClientViewRange
            )
            {
                hue = Constants.OUT_RANGE_COLOR;
            }
            else if (World.Player.IsDead && ProfileManager.CurrentProfile.EnableBlackWhiteEffect)
            {
                hue = Constants.DEAD_RANGE_COLOR;
            }
            else
            {
                if (!IsLocked && !IsMulti && isSelected)
                {
                    // TODO: check why i put this.
                    //isPartial = ItemData.Weight == 0xFF;
                    hue = 0x0035;
                }
                else if (IsHidden)
                {
                    hue = 0x038E;
                }
            }

            hueVec = ShaderHueTranslator.GetHueVector(hue, partial, alpha);

            if (!IsMulti && !IsCoin && Amount > 1 && ItemData.IsStackable)
            {
                DrawStaticAnimated(batcher, graphic, posX - 5, posY - 5, hueVec, false, depth, outlineColor: OutlineColor);
            }

            if (
                !SerialHelper.IsValid(Serial)
                && IsMulti
                && World.TargetManager.TargetingState == CursorTarget.MultiPlacement
            )
            {
                hueVec.Z = 0.5f;
            }

            DrawStaticAnimated(batcher, graphic, posX, posY, hueVec, false, depth, outlineColor: OutlineColor);

            return true;
        }



        private bool DrawCorpse(
            UltimaBatcher2D batcher,
            int posX,
            int posY,
            Vector3 hueVec,
            float depth
        )
        {
            if (IsDestroyed || World.CorpseManager.Exists(Serial, 0))
            {
                return false;
            }

            posX += 22;
            posY += 22;

            byte direction = (byte)((byte)Layer & 0x7F & 7);
            Client.Game.UO.Animations.GetAnimDirection(ref direction, ref IsFlipped);

            byte animIndex = (byte)AnimIndex;
            ushort graphic = GetGraphicForAnimation();

            Client.Game.UO.Animations.ConvertBodyIfNeeded(ref graphic, isCorpse: IsCorpse);
            AnimationGroupsType animGroup = Client.Game.UO.Animations.GetAnimType(graphic);
            AnimationFlags animFlags = Client.Game.UO.Animations.GetAnimFlags(graphic);
            byte group = GetCorpseDeathAction(graphic, animFlags, animGroup);

            bool ishuman = IsHumanCorpse;

            DrawLayer(
                batcher,
                posX,
                posY,
                this,
                Layer.Invalid,
                animIndex,
                ishuman,
                Hue,
                IsFlipped,
                hueVec.Z,
                group,
                direction,
                hueVec,
                depth
            );

            for (int i = 0; i < Constants.USED_LAYER_COUNT; i++)
            {
                Layer layer = LayerOrder.UsedLayers[direction, i];

                DrawLayer(
                    batcher,
                    posX,
                    posY,
                    this,
                    layer,
                    animIndex,
                    ishuman,
                    0,
                    IsFlipped,
                    hueVec.Z,
                    group,
                    direction,
                    hueVec,
                    depth
                );
            }

            return true;
        }

        private void DrawLayer(
            UltimaBatcher2D batcher,
            int posX,
            int posY,
            Item owner,
            Layer layer,
            byte animIndex,
            bool ishuman,
            ushort color,
            bool flipped,
            float alpha,
            byte animGroup,
            byte dir,
            Vector3 hueVec,
            float depth
        )
        {
            _equipConvData = null;
            bool ispartialhue = false;

            ushort graphic;

            if (layer == Layer.Invalid)
            {
                graphic = owner.GetGraphicForAnimation();
            }
            else if (ishuman)
            {
                if (!TryGetCorpseEquipment(owner, layer, out Item itemEquip, out graphic, out _equipConvData))
                {
                    return;
                }

                ispartialhue = itemEquip.ItemData.IsPartialHue;
                color = itemEquip.Hue;
            }
            else
            {
                return;
            }

            Span<SpriteInfo> frames = Client.Game.UO.Animations.GetAnimationFrames(
                graphic,
                animGroup,
                dir,
                out ushort newHue,
                out _,
                isEquip: layer != Layer.Invalid,
                isCorpse: layer == Layer.Invalid
            );

            if (color == 0)
            {
                color = newHue;
            }

            if (frames.Length == 0)
            {
                return;
            }

            animIndex = ClampCorpseFrame(animIndex, frames.Length);

            if (animIndex < frames.Length)
            {
                ref SpriteInfo spriteInfo = ref frames[animIndex];

                if (spriteInfo.Texture == null)
                {
                    return;
                }

                if (flipped)
                {
                    posX -= spriteInfo.UV.Width - spriteInfo.Center.X;
                }
                else
                {
                    posX -= spriteInfo.Center.X;
                }

                posY -= spriteInfo.UV.Height + spriteInfo.Center.Y;

                if (color == 0)
                {
                    if ((color & 0x8000) != 0)
                    {
                        ispartialhue = true;
                        color &= 0x7FFF;
                    }

                    if (color == 0 && _equipConvData.HasValue)
                    {
                        color = _equipConvData.Value.Color;
                        ispartialhue = false;
                    }
                }

                if (
                    ProfileManager.CurrentProfile.NoColorObjectsOutOfRange
                    && owner.Distance > World.ClientViewRange
                )
                {
                    hueVec = ShaderHueTranslator.GetHueVector(
                        Constants.OUT_RANGE_COLOR + 1,
                        false,
                        1
                    );
                }
                else if (
                    World.Player.IsDead && ProfileManager.CurrentProfile.EnableBlackWhiteEffect
                )
                {
                    hueVec = ShaderHueTranslator.GetHueVector(
                        Constants.DEAD_RANGE_COLOR + 1,
                        false,
                        1
                    );
                }
                else
                {
                    if (ProfileManager.CurrentProfile.CorpseContainerStyle != CorpseContainerStyle.Original && SelectedObject.CorpseObject == owner)
                    {
                        color = 0x0034;
                    }
                    else if (
                        ProfileManager.CurrentProfile.HighlightGameObjects
                        && ReferenceEquals(SelectedObject.Object, owner)
                    )
                    {
                        color = Constants.HIGHLIGHT_CURRENT_OBJECT_HUE;
                    }

                    hueVec = ShaderHueTranslator.GetHueVector(color, ispartialhue, alpha);
                }

                var pos = new Vector2(posX, posY);
                Rectangle rect = spriteInfo.UV;

                int diffY = (spriteInfo.UV.Height + spriteInfo.Center.Y);
                int value = /*!isMounted && diffX <= 44 ? spriteInfo.UV.Height * 2 :*/
                Math.Max(1, diffY);
                int count = Math.Max((spriteInfo.UV.Height / value) + 1, 2);

                rect.Height = Math.Min(value, rect.Height);
                int remains = spriteInfo.UV.Height - rect.Height;

                int tiles = CORPSE_LOWER_SLICE_ROWS;

                for (int i = 0; i < count; ++i)
                {
                    //hueVec.Y = 1;
                    //hueVec.X = 0x44 + (i * 20);

                    batcher.Draw(
                        spriteInfo.Texture,
                        pos,
                        rect,
                        hueVec,
                        0f,
                        Vector2.Zero,
                        1f,
                        flipped ? SpriteEffects.FlipHorizontally : SpriteEffects.None,
                        depth + CORPSE_DEPTH_BAND + (i * tiles)
                    );

                    pos.Y += rect.Height;
                    rect.Y += rect.Height;
                    rect.Height = remains; // Math.Min(value, remains);
                    remains -= rect.Height;
                }
            }
        }

        public override bool CheckMouseSelection()
        {
            if (!IsCorpse)
            {
                if (
                    ReferenceEquals(SelectedObject.Object, this)
                    || World.TargetManager.TargetingState == CursorTarget.MultiPlacement
                )
                {
                    return false;
                }

                return IsCursorOnItemArt(GetDrawnGraphic());
            }

            if (!SerialHelper.IsValid(Serial))
            {
                return false;
            }

            if (ReferenceEquals(SelectedObject.Object, this))
            {
                return true;
            }

            Renderer.Animations.Animations animations = Client.Game.UO.Animations;

            Point position = GetCorpseAnchor();

            byte direction = (byte)((byte)Layer & 0x7F & 7);
            animations.GetAnimDirection(ref direction, ref IsFlipped);
            ushort bodyGraphic = GetGraphicForAnimation();
            animations.ConvertBodyIfNeeded(ref bodyGraphic, isCorpse: true);
            AnimationGroupsType animGroup = animations.GetAnimType(bodyGraphic);
            AnimationFlags animFlags = animations.GetAnimFlags(bodyGraphic);
            // Every layer plays the body's death action, as in DrawCorpse.
            byte group = GetCorpseDeathAction(bodyGraphic, animFlags, animGroup);
            bool ishuman = IsHumanCorpse;

            for (int i = -1; i < Constants.USED_LAYER_COUNT; i++)
            {
                Layer layer = i == -1 ? Layer.Invalid : LayerOrder.UsedLayers[direction, i];
                bool isBody = layer == Layer.Invalid;
                ushort graphic;

                if (isBody)
                {
                    graphic = bodyGraphic;
                }
                else if (!ishuman || !TryGetCorpseEquipment(this, layer, out _, out graphic, out _))
                {
                    continue;
                }

                // Same flags as DrawLayer, so the frames tested are the ones drawn and cached.
                Span<SpriteInfo> frames = animations.GetAnimationFrames(
                    graphic,
                    group,
                    direction,
                    out _,
                    out bool isUOP,
                    isEquip: !isBody,
                    isCorpse: isBody
                );

                if (frames.Length == 0)
                {
                    continue;
                }

                byte animIndex = ClampCorpseFrame(AnimIndex, frames.Length);
                ref SpriteInfo spriteInfo = ref frames[animIndex];

                if (spriteInfo.Texture != null)
                {
                    int x =
                        position.X
                        - (
                            IsFlipped
                                ? spriteInfo.UV.Width - spriteInfo.Center.X
                                : spriteInfo.Center.X
                        );
                    int y = position.Y - (spriteInfo.UV.Height + spriteInfo.Center.Y);

                    if (
                        animations.PixelCheck(
                            graphic,
                            group,
                            direction,
                            isUOP,
                            animIndex,
                            IsFlipped
                                ? x
                                  + spriteInfo.UV.Width
                                  - SelectedObject.TranslatedMousePositionByViewport.X
                                : SelectedObject.TranslatedMousePositionByViewport.X - x,
                            SelectedObject.TranslatedMousePositionByViewport.Y - y
                        )
                    )
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// The graphic this item actually draws, which differs from <see cref="DisplayedGraphic" /> only
        /// for an animated field lying on the ground.
        /// </summary>
        /// <returns>The art graphic to render and to hit-test against</returns>
        /// <remarks>
        ///     Every hit test has to use the same graphic the renderer drew - testing a different one
        ///     makes the item select and deselect on alternating frames.
        /// </remarks>
        public ushort GetDrawnGraphic()
        {
            ushort graphic = DisplayedGraphic;

            if (!OnGround || !ItemData.IsAnimated)
            {
                return graphic;
            }

            if (
                ProfileManager.CurrentProfile.FieldsType == 2
                && (
                    StaticFilters.IsFireField(Graphic)
                    || StaticFilters.IsParalyzeField(Graphic)
                    || StaticFilters.IsEnergyField(Graphic)
                    || StaticFilters.IsPoisonField(Graphic)
                    || StaticFilters.IsWallOfStone(Graphic)
                )
            )
            {
                return Constants.FIELD_REPLACE_GRAPHIC;
            }

            ref UOFileIndex index = ref Client.Game.UO.FileManager.Arts.File.GetValidRefEntry(graphic + 0x4000);

            return (ushort)(graphic + index.AnimOffset);
        }

        /// <summary>
        /// Whether the cursor falls on this item's art - on a visible pixel, or within the margin
        /// <see cref="SelectedObject.GroundItemClickPadding" /> allows.
        /// </summary>
        /// <param name="graphic">Art graphic, with any animated-field substitution already applied</param>
        /// <returns>Whether the cursor is over the item</returns>
        private bool IsCursorOnItemArt(ushort graphic)
        {
            ref readonly SpriteInfo spriteInfo = ref Client.Game.UO.Arts.GetArt(graphic);

            if (spriteInfo.Texture == null)
                return false;

            ref UOFileIndex index = ref Client.Game.UO.FileManager.Arts.File.GetValidRefEntry(graphic + 0x4000);

            Point position = RealScreenPosition;
            position.X += (int)Offset.X;
            position.Y += (int)(Offset.Y + Offset.Z);
            position.X -= index.Width;
            position.Y -= index.Height;

            int localX = SelectedObject.TranslatedMousePositionByViewport.X - position.X;
            int localY = SelectedObject.TranslatedMousePositionByViewport.Y - position.Y;

            if (Client.Game.UO.Arts.PixelCheck(graphic, localX, localY))
                return true;

            bool stacked = !IsMulti && !IsCoin && Amount > 1 && ItemData.IsStackable;
            if (stacked && Client.Game.UO.Arts.PixelCheck(graphic, localX + 5, localY + 5))
                return true;

            int padding = SelectedObject.GroundItemClickPadding;
            if (padding == 0)
                return false;

            Rectangle bounds = Client.Game.UO.Arts.GetRealArtBounds(graphic);

            // Empty means this art was never scanned for its visible area, so fall back to the whole
            // sprite.
            if (bounds.Width == 0 || bounds.Height == 0)
                bounds = new Rectangle(0, 0, spriteInfo.UV.Width, spriteInfo.UV.Height);

            // These bounds enclose every visible pixel of the art, so anything outside them is ruled
            // out with four compares instead of searching the art for a pixel near the cursor.
            if (SelectedObject.IsPointInPaddedBounds(bounds, localX, localY, padding)
                && Client.Game.UO.Arts.PixelCheck(graphic, localX, localY, extraRange: padding))
            {
                SelectedObject.MatchedByPadding = true;

                return true;
            }

            if (!stacked
                || !SelectedObject.IsPointInPaddedBounds(bounds, localX + 5, localY + 5, padding)
                || !Client.Game.UO.Arts.PixelCheck(graphic, localX + 5, localY + 5, extraRange: padding))
                return false;

            SelectedObject.MatchedByPadding = true;
            return true;
        }

        /// <summary>
        /// For a corpse, the depth of the slice under the mouse, so the land of the rows it lies across does not
        /// take its clicks.
        /// </summary>
        /// <returns>The draw depth of the hovered pixel.</returns>
        public override float CalculateSelectionDepthZ()
        {
            if (!IsCorpse)
            {
                return base.CalculateSelectionDepthZ();
            }

            bool belowAnchor = SelectedObject.TranslatedMousePositionByViewport.Y >= GetCorpseAnchor().Y;

            return CalculateDepthZ() + CORPSE_DEPTH_BAND + (belowAnchor ? CORPSE_LOWER_SLICE_ROWS : 0);
        }

        /// <summary>
        /// The screen point corpse sprites are anchored at, as <see cref="DrawCorpse"/> places them.
        /// </summary>
        private Point GetCorpseAnchor()
        {
            Point anchor = RealScreenPosition;
            anchor.X += (int)Offset.X + 22;
            anchor.Y += (int)(Offset.Y + Offset.Z) - CORPSE_DRAW_LIFT + 22;

            return anchor;
        }

        /// <summary>
        /// Resolves the animation a corpse draws for one equipment layer, after the Equipconv.def conversion for the
        /// corpse body. Shared by drawing and mouse selection so both test the same animation.
        /// </summary>
        /// <param name="corpse">The corpse holding the equipment.</param>
        /// <param name="layer">The equipment layer to resolve.</param>
        /// <param name="itemEquip">The item on <paramref name="layer"/>, or <c>null</c>.</param>
        /// <param name="graphic">The animation to draw for the item.</param>
        /// <param name="conversion">The Equipconv.def entry applied, or <c>null</c> when none matched.</param>
        /// <returns><c>false</c> when nothing is equipped on <paramref name="layer"/>.</returns>
        private static bool TryGetCorpseEquipment(
            Item corpse,
            Layer layer,
            out Item itemEquip,
            out ushort graphic,
            out EquipConvData? conversion
        )
        {
            conversion = null;
            graphic = 0;
            itemEquip = corpse.FindItemByLayer(layer);

            if (itemEquip == null)
            {
                return false;
            }

            graphic = itemEquip.ItemData.AnimID;

            // Equipconv.def is keyed by the wearer's body, then by the equipment animation.
            if (
                Client.Game.UO.FileManager.Animations.EquipConversions.TryGetValue(
                    corpse.GetGraphicForAnimation(),
                    out Dictionary<ushort, EquipConvData> map
                )
                && map.TryGetValue(graphic, out EquipConvData data)
            )
            {
                conversion = data;
                graphic = data.Graphic;
            }

            return true;
        }

        /// <summary>
        /// Picks the frame a corpse layer shows: corpses hold a past-the-end index to stay on their last frame, so
        /// each layer clamps it to its own frame count.
        /// </summary>
        /// <param name="animIndex">The corpse's animation index.</param>
        /// <param name="frameCount">Frames in the layer's animation; must be greater than zero.</param>
        /// <returns>The frame index to draw or test.</returns>
        private static byte ClampCorpseFrame(byte animIndex, int frameCount)
        {
            return animIndex >= frameCount ? (byte)(frameCount - 1) : animIndex;
        }
    }
}
