// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Runtime.CompilerServices;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Map;
using ClassicUO.Renderer;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using System.Collections.Generic;
using ClassicUO.Assets;
using ClassicUO.IO;

namespace ClassicUO.Game.Scenes
{
    public partial class GameScene
    {
        private static GameObject[] _foliages = new GameObject[100];
        private static readonly TreeUnion[] _treeInfos =
        {
            new TreeUnion(0x0D45, 0x0D4C),
            new TreeUnion(0x0D5C, 0x0D62),
            new TreeUnion(0x0D73, 0x0D79),
            new TreeUnion(0x0D87, 0x0D8B),
            new TreeUnion(0x12BE, 0x12C7),
            new TreeUnion(0x0D4D, 0x0D53),
            new TreeUnion(0x0D63, 0x0D69),
            new TreeUnion(0x0D7A, 0x0D7F),
            new TreeUnion(0x0D8C, 0x0D90)
        };

        // Art sprites are anchored at their base tile and extend upward by (art height - this offset),
        // matching the y -= index.Height positioning in DrawStaticAnimated. Horizontally the art is
        // centered on the tile, so it extends (art width / 2 - this offset) past the base on both sides.
        private const int SPRITE_BASE_OFFSET_PIXELS = 44;
        private const int SPRITE_CENTER_OFFSET_PIXELS = 22;

        // A tile advances 22 screen pixels along either isometric axis. Used to convert the light
        // halo cull margin into the extra tiles the chunk walk must cover.
        private const int SCREEN_STEP_PER_TILE = 22;

        private sbyte _maxGroundZ;
        private int _maxZ;
        private Vector2 _minPixel,
            _maxPixel,
            _lastCamOffset;
        private bool _noDrawRoofs;
        private Point _offset,
            _maxTile,
            _minTile,
            _last_scaled_offset;
        private int _oldPlayerX,
            _oldPlayerY,
            _oldPlayerZ;
        private int _foliageCount;

        // World mouse-selection cache: the per-object pixel pass (CheckMouseSelection) is skipped
        // while neither the cursor nor the view transform moved, and last frame's selection is
        // reused. _selectionDirty is raised by GetViewPort when the view transform changes.
        // Best item found only because the click padding widened its clickable area. Kept out of
        // SelectedObject.Object so it cannot beat an item the cursor is directly over.
        private GameObject _paddedSelection;

        private bool _runWorldSelection;
        private bool _selectionDirty = true;
        private Point _lastSelectionMousePosition = new Point(int.MinValue, int.MinValue);
        private GameObject _lastWorldSelectionObject;

        // Cached world-space cursor: MouseToWorldPosition is a pure function of the mouse position
        // and the camera transform, so skip recomputing it while both are unchanged.
        private Point _lastTranslatedMouseMouse = new Point(int.MinValue, int.MinValue);
        private Rectangle _lastTranslatedMouseBounds;
        private ulong _lastTranslatedCameraVersion = ulong.MaxValue;

        private readonly List<GameObject> _renderListStatics = new List<GameObject>();
        private readonly List<GameObject> _renderListTransparentObjects = new List<GameObject>();
        private readonly List<GameObject> _renderListAnimations = new List<GameObject>();
        private readonly List<GameObject> _renderListEffects = new List<GameObject>();

        //// statics
        //private GameObject _renderListStaticsHead, _renderList;
        //private int _renderListStaticsCount;

        //// lands
        //private GameObject _renderListTransparentObjectsHead, _renderListTransparentObjects;
        //private int _renderListTransparentObjectsCount;

        //// animations
        //private GameObject _renderListAnimationsHead, _renderListAnimations;
        //private int _renderListAnimationCount;

        //private GameObject _renderListEffectsHead, _renderListEffects;
        //private int _renderListEffectCount;

        public sbyte FoliageIndex { get; private set; }

        public void UpdateMaxDrawZ(bool force = false)
        {
            int playerX = _world.Player.X;
            int playerY = _world.Player.Y;
            int playerZ = _world.Player.Z;

            if (
                playerX == _oldPlayerX && playerY == _oldPlayerY && playerZ == _oldPlayerZ && !force
            )
            {
                return;
            }

            _oldPlayerX = playerX;
            _oldPlayerY = playerY;
            _oldPlayerZ = playerZ;

            sbyte maxGroundZ = 127;
            _maxGroundZ = 127;
            _maxZ = 127;
            _noDrawRoofs = !ProfileManager.CurrentProfile.DrawRoofs;
            int bx = playerX;
            int by = playerY;
            Chunk chunk = _world.Map.GetChunk(bx, by, false);

            if (chunk != null)
            {
                int x = playerX % 8;
                int y = playerY % 8;

                int pz14 = playerZ + 14;
                int pz16 = playerZ + 16;

                for (GameObject obj = chunk.GetHeadObject(x, y); obj != null; obj = obj.TNext)
                {
                    sbyte tileZ = obj.Z;

                    if (obj is Land l)
                    {
                        if (l.IsStretched)
                        {
                            tileZ = l.AverageZ;
                        }

                        if (pz16 <= tileZ)
                        {
                            maxGroundZ = (sbyte)pz16;
                            _maxGroundZ = (sbyte)pz16;
                            _maxZ = _maxGroundZ;

                            break;
                        }

                        continue;
                    }

                    if (obj is Mobile)
                    {
                        continue;
                    }

                    //if (obj is Item it && !it.ItemData.IsRoof || !(obj is Static) && !(obj is Multi))
                    //    continue;

                    if (tileZ > pz14 && _maxZ > tileZ)
                    {
                        // Effects (e.g. a lightning strike above the player) can carry a graphic the
                        // local tiledata does not describe; the safe accessor keeps the draw going.
                        ref StaticTiles itemdata = ref Client.Game.UO.FileManager.TileData.GetStaticTile(
                            obj.Graphic
                        );

                        //if (GameObjectHelper.TryGetStaticData(obj, out var itemdata) && ((ulong) itemdata.Flags & 0x20004) == 0 && (!itemdata.IsRoof || itemdata.IsSurface))
                        if (
                            ((ulong)itemdata.Flags & 0x20004) == 0
                            && (!itemdata.IsRoof || itemdata.IsSurface)
                        )
                        {
                            _maxZ = tileZ;
                            _noDrawRoofs = true;
                        }
                    }
                }

                int tempZ = _maxZ;
                _maxGroundZ = (sbyte)_maxZ;
                playerX++;
                playerY++;
                bx = playerX;
                by = playerY;
                chunk = _world.Map.GetChunk(bx, by, false);

                if (chunk != null)
                {
                    x = playerX % 8;
                    y = playerY % 8;

                    for (
                        GameObject obj2 = chunk.GetHeadObject(x, y);
                        obj2 != null;
                        obj2 = obj2.TNext
                    )
                    {
                        //if (obj is Item it && !it.ItemData.IsRoof || !(obj is Static) && !(obj is Multi))
                        //    continue;

                        if (obj2 is Mobile)
                        {
                            continue;
                        }

                        sbyte tileZ = obj2.Z;

                        if (tileZ > pz14 && _maxZ > tileZ)
                        {
                            if (!(obj2 is Land))
                            {
                                ref StaticTiles itemdata = ref Client.Game.UO.FileManager.TileData.GetStaticTile(
                                    obj2.Graphic
                                );

                                if (((ulong)itemdata.Flags & 0x204) == 0 && itemdata.IsRoof)
                                {
                                    _maxZ = tileZ;
                                    _world.Map.ClearBockAccess();
                                    _maxGroundZ = _world.Map.CalculateNearZ(
                                        tileZ,
                                        playerX,
                                        playerY,
                                        tileZ
                                    );
                                    _noDrawRoofs = true;
                                }
                            }

                            //if (GameObjectHelper.TryGetStaticData(obj2, out var itemdata) && ((ulong) itemdata.Flags & 0x204) == 0 && itemdata.IsRoof)
                            //{
                            //    _maxZ = tileZ;
                            //    World.Map.ClearBockAccess();
                            //    _maxGroundZ = World.Map.CalculateNearZ(tileZ, playerX, playerY, tileZ);
                            //    _noDrawRoofs = true;
                            //}
                        }
                    }

                    tempZ = _maxGroundZ;
                }

                _maxZ = _maxGroundZ;

                if (tempZ < pz16)
                {
                    _maxZ = pz16;
                    _maxGroundZ = (sbyte)pz16;
                }

                _maxGroundZ = maxGroundZ;
            }
        }

        private void IsFoliageUnion(ushort graphic, int x, int y, int z)
        {
            for (int i = 0; i < _treeInfos.Length; i++)
            {
                ref TreeUnion info = ref _treeInfos[i];

                if (info.Start <= graphic && graphic <= info.End)
                {
                    while (graphic > info.Start)
                    {
                        graphic--;
                        x--;
                        y++;
                    }

                    for (graphic = info.Start; graphic <= info.End; graphic++, x++, y--)
                    {
                        ApplyFoliageTransparency(graphic, x, y, z);
                    }

                    break;
                }
            }
        }

        private void ApplyFoliageTransparency(ushort graphic, int x, int y, int z)
        {
            GameObject tile = _world.Map.GetTile(x, y);

            if (tile != null)
            {
                for (GameObject obj = tile; obj != null; obj = obj.TNext)
                {
                    ushort testGraphic = obj.Graphic;

                    if (testGraphic == graphic && obj.Z == z)
                    {
                        obj.FoliageIndex = FoliageIndex;
                    }
                }
            }
        }

        private void UpdateObjectHandles(Entity obj, bool useObjectHandles)
        {
            if (useObjectHandles && _world.NameOverHeadManager.IsAllowed(obj))
            {
                if (obj.ObjectHandlesStatus != ObjectHandlesStatus.CLOSED)
                {
                    if (obj.ObjectHandlesStatus == ObjectHandlesStatus.NONE)
                    {
                        obj.ObjectHandlesStatus = ObjectHandlesStatus.OPEN;
                    }

                    obj.UpdateTextCoordsV();
                }
            }
            else if (obj.ObjectHandlesStatus != ObjectHandlesStatus.NONE)
            {
                obj.ObjectHandlesStatus = ObjectHandlesStatus.NONE;
                obj.UpdateTextCoordsV();
            }
        }

        private void CheckIfBehindATree(
            GameObject obj,
            ref StaticTiles itemData
        )
        {
            if (obj.Z < _maxZ && itemData.IsFoliage)
            {
                if (obj.FoliageIndex != FoliageIndex)
                {
                    sbyte index = 0;

                    bool check = _world.Player.X <= obj.X && _world.Player.Y <= obj.Y;

                    if (!check)
                    {
                        check = _world.Player.Y <= obj.Y && _world.Player.X <= obj.X + 1;

                        if (!check)
                        {
                            check = _world.Player.X <= obj.X && _world.Player.Y <= obj.Y + 1;
                        }
                    }

                    if (check)
                    {
                        Rectangle rect = Client.Game.UO.Arts.GetRealArtBounds(obj.Graphic);

                        rect.X = obj.RealScreenPosition.X - (rect.Width >> 1) + rect.X;
                        rect.Y = obj.RealScreenPosition.Y - rect.Height + rect.Y;

                        check = Utility.Extensions.InRect(ref rect, ref _rectanglePlayer);

                        if (check)
                        {
                            index = FoliageIndex;
                            IsFoliageUnion(obj.Graphic, obj.X, obj.Y, obj.Z);
                        }
                    }

                    obj.FoliageIndex = index;
                }

                if (_foliageCount >= _foliages.Length)
                {
                    int newsize = _foliages.Length + 50;
                    Array.Resize(ref _foliages, newsize);
                }

                _foliages[_foliageCount++] = obj;
            }
        }

        private bool ProcessAlpha(
            GameObject obj,
            ref StaticTiles itemData,
            bool useCoT,
            ref Vector2 playerPos,
            int cotZ,
            out bool allowSelection
        )
        {
            allowSelection = true;
            if (ProfileManager.GlobalSettings.UseCircleOfTransparency && ProfileManager.GlobalSettings.CircleOfTransparencyType == 2)
            {
                if (Vector2.Distance(new Vector2(obj.RealScreenPosition.X, obj.RealScreenPosition.Y), playerPos) < ProfileManager.GlobalSettings.CircleOfTransparencyRadius)
                {
                    // _maxZ stays at the map ceiling (127) when nothing is overhead: nothing to hide then.
                    if (obj.Z >= _maxZ && _maxZ < 127)
                    {
                        obj.AlphaHue = 0;
                        //CalculateAlpha(ref obj.AlphaHue, 0);
                    }
                    else
                    {
                        if (itemData.IsWall || itemData.IsWindow)
                        {
                            obj.AlphaHue = 65;
                            allowSelection = false;
                            return true;
                        }
                        if (itemData.IsRoof && _noDrawRoofs)
                        {
                            return false;
                        }
                        if (itemData.IsDoor || itemData.IsRoof)
                        {
                            obj.AlphaHue = 65;
                            allowSelection = itemData.IsDoor;
                            return true;
                        }
                        if (itemData.IsFoliage || obj.Graphic == Constants.TREE_REPLACE_GRAPHIC || StaticFilters.IsTree(obj.Graphic, out int _) || (!itemData.IsMultiMovable && obj is Static stat && stat.IsVegetation) || (!itemData.IsMultiMovable && obj is Multi multi && multi.IsVegetation))
                        {
                            obj.AlphaHue = 65;
                            allowSelection = true;
                            return true;
                        }
                    }
                }
            }
            // _maxZ stays at the map ceiling (127) when nothing is overhead: nothing to hide then.
            if (obj.Z >= _maxZ && _maxZ < 127)
            {
                bool changed;

                if (_alphaChanged)
                {
                    changed = CalculateAlpha(ref obj.AlphaHue, 0);
                }
                else
                {
                    changed = obj.AlphaHue != 0;
                }

                if (!changed)
                {
                    return false;
                }
            }
            else if (_noDrawRoofs && itemData.IsRoof)
            {
                if (_alphaChanged)
                {
                    if (!CalculateAlpha(ref obj.AlphaHue, 0))
                    {
                        return false;
                    }
                }

                return obj.AlphaHue != 0;
            }
            else if (itemData.IsTranslucent)
            {
                if (_alphaChanged)
                {
                    CalculateAlpha(ref obj.AlphaHue, 178);
                }
            }
            else if (!itemData.IsFoliage)
            {
                if (
                    useCoT
                    && CheckCircleOfTransparencyRadius(obj, cotZ, ref playerPos, ref allowSelection)
                ) { }
                else if (_alphaChanged && obj.AlphaHue != 0xFF)
                {
                    CalculateAlpha(ref obj.AlphaHue, 0xFF);
                }
            }

            return true;
        }

        private bool CheckCircleOfTransparencyRadius(
            GameObject obj,
            int maxZ,
            ref Vector2 playerPos,
            ref bool allowSelection
        )
        {
            if (ProfileManager.GlobalSettings.UseCircleOfTransparency && obj.TransparentTest(maxZ))
            {
                int maxDist = ProfileManager.GlobalSettings.CircleOfTransparencyRadius + 0;
                var pos = new Vector2(obj.RealScreenPosition.X, obj.RealScreenPosition.Y - 44);
                Vector2.Distance(ref playerPos, ref pos, out float dist);

                if (dist <= maxDist)
                {
                    float delta = (maxDist - 44) * 0.5f;
                    float fraction = (dist - delta) / (maxDist - delta);

                    obj.AlphaHue = (byte)
                        Microsoft.Xna.Framework.MathHelper.Clamp(
                            fraction * 255f,
                            byte.MinValue,
                            byte.MaxValue
                        );

                    //const byte ALPHA_ERROR = 44;

                    //if (obj.AlphaHue > ALPHA_ERROR && obj.AlphaHue >= byte.MaxValue - ALPHA_ERROR)
                    //{
                    //    obj.AlphaHue = 255;

                    //    return false;
                    //}

                    allowSelection = obj.AlphaHue >= 127;

                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Determines whether a foliage object should be hidden as part of the tree-to-stumps
        /// feature. When <see cref="Profile.TreeToStumpsWithinRadius"/> is enabled the foliage is
        /// only hidden while it is within the circle of transparency radius from the player.
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool HideFoliageForStumps(GameObject obj, Profile profile, ref Vector2 playerScreePos)
        {
            if (!profile.TreeToStumps || World.DisabledFeatures.Contains(Network.EnhancedPacketDisabledFeaturesEnum.TreeToStumps))
            {
                return false;
            }

            if (profile.TreeToStumpsWithinRadius)
            {
                return StaticFilters.IsWithinStumpRadius(obj.GetScreenPosition(), playerScreePos, ref obj.WithinStumpRadius);
            }

            return true;
        }

        private static bool CalculateAlpha(ref byte alphaHue, int maxAlpha)
        {
            if (
                ProfileManager.CurrentProfile != null
                && !ProfileManager.CurrentProfile.UseObjectsFading
            )
            {
                alphaHue = (byte)maxAlpha;

                return maxAlpha != 0;
            }

            bool result = false;

            int alpha = alphaHue;

            if (alpha > maxAlpha)
            {
                alpha -= 25;

                if (alpha < maxAlpha)
                {
                    alpha = maxAlpha;
                }

                result = true;
            }
            else if (alpha < maxAlpha)
            {
                alpha += 25;

                if (alpha > maxAlpha)
                {
                    alpha = maxAlpha;
                }

                result = true;
            }

            alphaHue = (byte)alpha;

            return result;
        }

        /// <summary>
        /// Extra cull margin, in pixels, for an object that emits light. Zero when lighting is off.
        /// </summary>
        /// <remarks>
        /// The halo is drawn centered on the source and reaches half the light texture past it in
        /// every direction, which is far larger than the source art. Without this the source is
        /// culled while its glow is still on screen, and the glow pops at the edge.
        /// </remarks>
        private int LightHaloCullMargin
        {
            get
            {
                if (!UseLights && !UseAltLights)
                {
                    return 0;
                }

                return Client.Game.UO.FileManager.Lights.MaxLightDimension >> 1;
            }
        }

        /// <summary>
        /// Tests whether an object is a light source whose halo must be kept alive past its art.
        /// </summary>
        /// <param name="obj">Object being culled.</param>
        /// <param name="itemData">The object's static tile data, whose flags mark most light sources.</param>
        /// <returns>True when the object draws a light halo.</returns>
        private static bool EmitsLight(GameObject obj, ref StaticTiles itemData)
        {
            if (itemData.IsLight)
            {
                return true;
            }

            // ItemView also lights a few graphics that the tile flags miss.
            if (obj is Item item)
            {
                ushort graphic = item.DisplayedGraphic;

                return (graphic >= 0x3E02 && graphic <= 0x3E0B)
                    || (graphic >= 0x3914 && graphic <= 0x3929);
            }

            return false;
        }

        /// <summary>
        /// Resolves the art a static/item actually draws, following the animation offset that
        /// <c>DrawStaticAnimated</c> applies, so culling measures the same sprite that is rendered.
        /// </summary>
        /// <param name="graphic">Base graphic id.</param>
        /// <returns>Sprite info for the drawn frame, or an empty sprite when there is no art.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static ref readonly SpriteInfo GetCullArt(ushort graphic)
        {
            ref UOFileIndex index = ref Client.Game.UO.FileManager.Arts.File.GetValidRefEntry(graphic + 0x4000);
            return ref Client.Game.UO.Arts.GetArt((ushort)(graphic + index.AnimOffset));
        }

        /// <summary>
        /// Tests whether a tile-anchored sprite is fully below the viewport bottom.
        /// </summary>
        /// <remarks>
        /// These sprites are anchored at their base tile and grow upward (see
        /// <c>DrawStaticAnimated</c>), so comparing only the base Y culls tall art such as trees
        /// whose canopy is still on screen, making it pop in at the bottom edge while the camera
        /// scrolls. The sprite height is added back before culling. The top edge needs no such
        /// allowance: art above the top extent stays above the top.
        /// </remarks>
        /// <param name="screenY">Sprite base Y in viewport space.</param>
        /// <param name="graphic">Graphic id whose art height defines the upward extent.</param>
        /// <param name="margin">Extra reach (shadow/light) to keep while it still overlaps.</param>
        /// <returns>True when no part of the sprite can be visible.</returns>
        private bool IsBelowViewportBottom(int screenY, ushort graphic, int margin = 0)
        {
            if (screenY <= _maxPixel.Y + margin)
            {
                return false;
            }

            ref readonly SpriteInfo artInfo = ref GetCullArt(graphic);

            if (artInfo.Texture == null)
            {
                return true;
            }

            return screenY + SPRITE_BASE_OFFSET_PIXELS - artInfo.UV.Height > _maxPixel.Y + margin;
        }

        /// <summary>
        /// Tests whether a tile-anchored sprite is fully outside the viewport left or right.
        /// </summary>
        /// <remarks>
        /// These sprites are centered on their base tile (see <c>DrawStaticAnimated</c>), so a base
        /// X just past either horizontal edge can still have more than half the art on screen.
        /// Using the base X alone culls it and makes the art pop in from the side. The art width is
        /// applied before culling; the sprite is kept while any column of it remains visible. Drop
        /// shadows lean down-right, so they can also reach past the right edge by half the art
        /// height and are given the same allowance.
        /// </remarks>
        /// <param name="screenX">Sprite base X in viewport space.</param>
        /// <param name="graphic">Graphic id whose art width defines the horizontal extent.</param>
        /// <param name="margin">Extra reach (light halo) to keep while it still overlaps.</param>
        /// <param name="castsShadow">Whether this sprite draws a skewed drop shadow.</param>
        /// <returns>True when no part of the sprite can be visible.</returns>
        private bool IsSpriteOutsideHorizontally(int screenX, ushort graphic, int margin = 0, bool castsShadow = false)
        {
            if (screenX >= _minPixel.X && screenX <= _maxPixel.X)
            {
                return false;
            }

            ref readonly SpriteInfo artInfo = ref GetCullArt(graphic);

            if (artInfo.Texture == null)
            {
                return true;
            }

            int width = artInfo.UV.Width;
            int effectiveMargin = castsShadow ? Math.Max(margin, artInfo.UV.Height >> 1) : margin;
            int left = screenX + SPRITE_CENTER_OFFSET_PIXELS - (width >> 1);

            return left + width < _minPixel.X - effectiveMargin
                || left > _maxPixel.X + effectiveMargin;
        }

        private static byte CalculateObjectHeight(ref int maxObjectZ, ref StaticTiles itemData)
        {
            if (
                itemData.Height != 0xFF /*&& itemData.Flags != 0*/
            )
            {
                byte height = itemData.Height;

                if (itemData.Height == 0)
                {
                    if (!itemData.IsBackground && !itemData.IsSurface)
                    {
                        height = 10;
                    }
                }

                if ((itemData.Flags & TileFlag.Bridge) != 0)
                {
                    height /= 2;
                }

                maxObjectZ += height;

                return height;
            }

            return 0xFF;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static bool IsFoliageVisibleAtSeason(
            ref StaticTiles itemData, ushort graphic, Season season, bool seasonalGraphics)
        {
            if (!itemData.IsFoliage || itemData.IsMultiMovable || season < Season.Winter)
            {
                return true;
            }

            return seasonalGraphics && season == Season.Winter && graphic is
                0x0CD7 or 0x0CD9 or 0xA604 or 0xA605 or // cedar needles
                >= 0x30A6 and <= 0x30AE;                // tall pine canopy
        }

        private bool HasSurfaceOverhead(Entity obj)
        {
            if (
                obj.Serial == _world.Player.Serial /* || _maxZ == _maxGroundZ*/
            )
            {
                return false;
            }

            bool found = false;

            for (int y = -1; y <= 2; ++y)
            {
                for (int x = -1; x <= 2; ++x)
                {
                    GameObject tile = _world.Map.GetTile(obj.X + x, obj.Y + y);

                    found = false;

                    while (tile != null)
                    {
                        GameObject next = tile.TNext;

                        if (tile.Z > obj.Z && (tile is Static || tile is Multi))
                        {
                            ref StaticTiles itemData = ref Client.Game.UO.FileManager.TileData.GetStaticTile(tile.Graphic);

                            if (itemData.IsNoShoot || itemData.IsWindow)
                            {
                                if (_maxZ - tile.Z + 5 >= tile.Z - obj.Z)
                                {
                                    found = true;

                                    break;
                                }
                            }
                        }

                        tile = next;
                    }

                    if (!found)
                    {
                        return false;
                    }
                }
            }

            return found;
        }

        private void PushToRenderList(
            GameObject obj,
            List<GameObject> renderList,
            bool allowSelection
        )
        {
            if (obj.AlphaHue == 0)
            {
                return;
            }

            RecordLightOccluder(obj);

            if (
                _runWorldSelection
                && allowSelection
                && obj.Z <= _maxGroundZ
                && obj.AllowedToDraw
                && obj.CheckMouseSelection()
            )
            {
                // Don't select it yet - FillGameObjectList falls back to this only if the cursor turns
                // out to be over nothing but floor. Frontmost wins, same rule as a direct hit.
                if (SelectedObject.MatchedByPadding)
                {
                    SelectedObject.MatchedByPadding = false;
                    if (_paddedSelection == null || obj.CalculateDepthZ() >= _paddedSelection.CalculateDepthZ())
                        _paddedSelection = obj;
                }
                else if (SelectedObject.Object is GameObject prev)
                {
                    if (IsSelectionInFront(obj, prev))
                    {
                        SelectedObject.Object = obj;
                    }
                }
                else
                {
                    SelectedObject.Object = obj;
                }
            }

            if (obj.AlphaHue != byte.MaxValue)
            {
                _renderListTransparentObjects.Add(obj);
            }
            else
            {
                renderList.Add(obj);
            }
        }

        /// <summary>
        /// Whether <paramref name="candidate"/> is drawn in front of <paramref name="current"/> where both contain
        /// the mouse.
        /// </summary>
        /// <remarks>
        /// Land against an object compares draw depths: land sits in a lower band than what stands on it, and a
        /// corpse is drawn forward over the rows in front of it, so tile depth alone lets the next row's land take
        /// clicks on the corpse. Other pairs keep the tile depth order.
        /// </remarks>
        private static bool IsSelectionInFront(GameObject candidate, GameObject current)
        {
            if ((candidate is Land) != (current is Land))
            {
                return candidate.CalculateSelectionDepthZ() >= current.CalculateSelectionDepthZ();
            }

            return candidate.CalculateDepthZ() >= current.CalculateDepthZ();
        }

        /// <summary>
        /// Cheap screen-space re-validation of a cached world selection while the cursor is frozen.
        /// Immovable tiles (land, static, multi, corpses) only need a liveness check - they can't
        /// leave the cursor. Mobiles and ground items use their sprite bounds so one that moved away
        /// still deselects without paying the pixel picker's RLE walk.
        /// </summary>
        private bool IsWorldSelectionValid(GameObject obj)
        {
            if (obj.IsDestroyed || !obj.AllowedToDraw)
            {
                return false;
            }

            Point mouse = SelectedObject.TranslatedMousePositionByViewport;

            switch (obj)
            {
                case Land:
                case Static:
                case Multi:
                    // Matches the foliage-index exclusion in StaticView/MultiView.CheckMouseSelection.
                    if (obj.FoliageIndex != -1 && FoliageIndex == obj.FoliageIndex)
                    {
                        return false;
                    }

                    return true;

                case Mobile:
                {
                    Point position = obj.RealScreenPosition;
                    position.Y -= 3;
                    position.X += (int)obj.Offset.X + 22;
                    position.Y += (int)(obj.Offset.Y - obj.Offset.Z) + 22;

                    Rectangle r = obj.FrameInfo;
                    r.X = position.X - r.X;
                    r.Y = position.Y - r.Y;

                    return r.Contains(mouse);
                }

                case Item item:
                    // Corpses don't move; only the liveness check above applies.
                    return item.IsCorpse || IsPointInItemArtBounds(item, mouse);

                default:
                    return true;
            }
        }

        /// <summary>
        /// Whether the cursor is over nothing but floor, so a nearby item that only the click padding
        /// brought within reach may be selected instead.
        /// </summary>
        /// <remarks>
        ///     Terrain always covers the cursor's own tile, and a floor covers it indoors, so without
        ///     this the padding could never win anything.
        /// </remarks>
        /// <param name="obj">What the cursor is directly over, or <see langword="null" /> if nothing</param>
        /// <returns>Whether an item found through the padding may replace it</returns>
        private static bool IsNothingButGround(GameObject obj) =>
            obj switch
            {
                null => true,
                Land => true,
                Static staticObject => IsFloor(staticObject.ItemData),
                Multi multi => IsFloor(multi.ItemData),
                Item item => IsFloor(item.ItemData), // e.g., Rugs or other 'floor' items
                _ => false
            };

        // A ship's hatch or a display case is flagged as a surface and as a container; a click has to
        // open it, so it does not count as floor.
        private static bool IsFloor(in StaticTiles tileData) => tileData is { IsSurface: true, IsContainer: false };

        private static bool IsPointInItemArtBounds(Item item, in Point mouse)
        {
            ushort graphic = item.GetDrawnGraphic();

            ref readonly SpriteInfo info = ref Client.Game.UO.Arts.GetArt(graphic);

            if (info.Texture == null)
            {
                return true;
            }

            Point position = item.RealScreenPosition;
            position.X += (int)item.Offset.X;
            position.Y += (int)(item.Offset.Y + item.Offset.Z);

            int width = info.UV.Width;
            int height = info.UV.Height;

            // The art is anchored at its center offset (index.Width = (w >> 1) - 22, index.Height = h - 44),
            // so the picker's bounds rect is the full sprite shifted by that anchor.
            var rect = new Rectangle(
                position.X + 22 - (width >> 1),
                position.Y + 44 - height,
                width,
                height
            );

            // Same margin the hit test used, or an item selected only thanks to the padding is
            // dropped on the next frame and selected again on the one after.
            int padding = SelectedObject.GroundItemClickPadding;

            if (SelectedObject.IsPointInPaddedBounds(rect, mouse.X, mouse.Y, padding))
                return true;

            // Stacked piles repeat the art 5px up-left, matching the second PixelCheck in ItemView.
            if (item.IsMulti || item.IsCoin || item.Amount <= 1 || !item.ItemData.IsStackable)
                return false;

            var stackedRect = new Rectangle(rect.X - 5, rect.Y - 5, width, height);
            return SelectedObject.IsPointInPaddedBounds(stackedRect, mouse.X, mouse.Y, padding);
        }

        // Records a drawn opaque tile (terrain/static/multi) as a light occluder, bucketed by isometric column (X - Y).
        private void RecordLightOccluder(GameObject obj)
        {
            if (!UseLights && !UseAltLights)
            {
                return;
            }

            int z;

            if (obj is Land land)
            {
                z = land.IsStretched ? land.AverageZ : land.Z;
            }
            else if (obj is Static s && !s.ItemData.IsTransparent)
            {
                z = obj.Z;
            }
            else if (obj is Multi m && !m.ItemData.IsTransparent)
            {
                z = obj.Z;
            }
            else
            {
                return;
            }

            int column = obj.X - obj.Y;

            if (!_lightOccluders.TryGetValue(column, out List<LightOccluder> bucket))
            {
                bucket = _lightOccluderPool.Count > 0 ? _lightOccluderPool.Pop() : new List<LightOccluder>();
                _lightOccluders[column] = bucket;
            }

            bucket.Add(new LightOccluder { X = obj.X, Z = z });
        }

        private unsafe bool AddTileToRenderList(
            GameObject obj,
            bool useObjectHandles,
            int maxZ,
            int cotZ,
            ref Vector2 playerScreePos
        )
        {
            Profile profile = ProfileManager.CurrentProfile;

            for (; obj != null; obj = obj.TNext)
            {
                if (UpdateDrawPosition || obj.IsPositionChanged)
                {
                    obj.UpdateRealScreenPosition(_offset.X, _offset.Y);
                }

                int screenX = obj.RealScreenPosition.X;

                if (screenX < _minPixel.X || screenX > _maxPixel.X)
                {
                    // Static/Multi/Item sprites can be wider than their base tile (and light
                    // sources out-reach it with their halo), so part of them may still be on screen;
                    // they get an exact, extent-aware test in their case handlers. Not a break: the
                    // tile list head is usually a Land, and breaking on its base X would skip a wider
                    // static sharing the same tile.
                    if (obj is not Static && obj is not Multi && obj is not Item)
                    {
                        continue;
                    }
                }

                int screenY = obj.RealScreenPosition.Y;
                int maxObjectZ = obj.PriorityZ;

                switch (obj)
                {
                    case Land land:
                        if (maxObjectZ > maxZ)
                        {
                            return false;
                        }

                        if (screenY > _maxPixel.Y)
                        {
                            continue;
                        }

                        if (land.IsStretched)
                        {
                            screenY += (land.Z << 2);
                            screenY -= (land.MinZ << 2);
                        }

                        if (screenY < _minPixel.Y)
                        {
                            continue;
                        }

                        PushToRenderList(
                            obj,
                            _renderListStatics,
                            true
                        );
                        break;
                    case Static staticc:
                        {
                            ref StaticTiles itemData = ref staticc.ItemData;

                            if (itemData.IsInternal)
                            {
                                continue;
                            }

                            if (!IsFoliageVisibleAtSeason(
                                ref itemData, staticc.Graphic, _world.Season, _world.ClientFeatures.SeasonalGraphics))
                            {
                                continue;
                            }

                            if (
                                !ProcessAlpha(
                                    obj,
                                    ref itemData,
                                    true,
                                    ref playerScreePos,
                                    cotZ,
                                    out bool allowSelection
                                )
                            )
                            {
                                continue;
                            }

                            //we avoid to hide impassable foliage or bushes, if present...
                            if (itemData.IsFoliage && HideFoliageForStumps(obj, profile, ref playerScreePos))
                            {
                                continue;
                            }

                            if (
                                !itemData.IsMultiMovable
                                && staticc.IsVegetation
                                && profile.HideVegetation
                            )
                            {
                                continue;
                            }

                            byte height = 0;

                            if (obj.AllowedToDraw)
                            {
                                height = CalculateObjectHeight(ref maxObjectZ, ref itemData);
                            }

                            if (maxObjectZ > maxZ)
                            {
                                return itemData.Height != 0 && maxObjectZ - maxZ < height;
                            }

                            int lightMargin = EmitsLight(obj, ref itemData) ? LightHaloCullMargin : 0;
                            bool castsShadow = profile.ShadowsEnabled
                                && profile.ShadowsStatics
                                && (
                                    StaticFilters.IsTree(obj.Graphic, out _)
                                    || itemData.IsFoliage
                                    || StaticFilters.IsRock(obj.Graphic)
                                );

                            if (
                                screenY < _minPixel.Y - lightMargin
                                || IsBelowViewportBottom(screenY, obj.Graphic, lightMargin)
                                || IsSpriteOutsideHorizontally(screenX, obj.Graphic, lightMargin, castsShadow)
                            )
                            {
                                continue;
                            }

                            CheckIfBehindATree(obj, ref itemData);

                            // hacky way to render shadows without z-fight
                            if (castsShadow)
                            {
                                PushToRenderList(
                                    obj,
                                    _renderListTransparentObjects,
                                    allowSelection
                                );
                            }
                            else
                            {
                                PushToRenderList(
                                    obj,
                                    _renderListStatics,
                                    allowSelection
                                );
                            }

                            break;
                        }

                    case Multi multi:
                        {
                            ref StaticTiles itemData = ref multi.ItemData;

                            if (itemData.IsInternal)
                            {
                                continue;
                            }

                            if (
                                !ProcessAlpha(
                                    obj,
                                    ref itemData,
                                    true,
                                    ref playerScreePos,
                                    cotZ,
                                    out bool allowSelection
                                )
                            )
                            {
                                continue;
                            }

                            //we avoid to hide impassable foliage or bushes, if present...

                            if (!itemData.IsMultiMovable)
                            {
                                if (itemData.IsFoliage && HideFoliageForStumps(obj, profile, ref playerScreePos))
                                {
                                    continue;
                                }

                                if (multi.IsVegetation && profile.HideVegetation)
                                {
                                    continue;
                                }
                            }

                            byte height = 0;

                            if (obj.AllowedToDraw)
                            {
                                height = CalculateObjectHeight(ref maxObjectZ, ref itemData);
                            }

                            if (maxObjectZ > maxZ)
                            {
                                return itemData.Height != 0 && maxObjectZ - maxZ < height;
                            }

                            int lightMargin = EmitsLight(obj, ref itemData) ? LightHaloCullMargin : 0;
                            bool castsShadow = profile.ShadowsEnabled
                                && profile.ShadowsStatics
                                && (
                                    StaticFilters.IsTree(obj.Graphic, out _)
                                    || itemData.IsFoliage
                                    || StaticFilters.IsRock(obj.Graphic)
                                );

                            if (
                                screenY < _minPixel.Y - lightMargin
                                || IsBelowViewportBottom(screenY, obj.Graphic, lightMargin)
                                || IsSpriteOutsideHorizontally(screenX, obj.Graphic, lightMargin, castsShadow)
                            )
                            {
                                continue;
                            }

                            CheckIfBehindATree(obj, ref itemData);

                            // hacky way to render shadows without z-fight
                            if (castsShadow)
                            {
                                PushToRenderList(
                                    obj,
                                    _renderListTransparentObjects,
                                    allowSelection
                                );
                            }
                            else
                            {
                                PushToRenderList(
                                    obj,
                                    _renderListStatics,
                                    allowSelection
                                );
                            }

                            break;
                        }

                    case Mobile mobile:
                        {
                            UpdateObjectHandles(mobile, useObjectHandles);

                            maxObjectZ += Constants.DEFAULT_CHARACTER_HEIGHT;

                            if (maxObjectZ > maxZ)
                            {
                                return false;
                            }

                            StaticTiles empty = default;

                            if (
                                !ProcessAlpha(
                                    obj,
                                    ref empty,
                                    false,
                                    ref playerScreePos,
                                    cotZ,
                                    out bool allowSelection
                                )
                            )
                            {
                                continue;
                            }

                            if (screenY < _minPixel.Y || screenY > _maxPixel.Y)
                            {
                                continue;
                            }

                            obj.AllowedToDraw = !HasSurfaceOverhead(mobile);

                            PushToRenderList(
                                obj,
                                _renderListAnimations,
                                allowSelection
                            );
                            break;
                        }

                    case Item item:
                        {
                            ref StaticTiles itemData = ref (
                                item.IsMulti
                                    ? ref Client.Game.UO.FileManager.TileData.GetStaticTile(item.MultiGraphic)
                                    : ref item.ItemData
                            );

                            if (!item.IsCorpse && itemData.IsInternal)
                            {
                                continue;
                            }

                            if (
                                item.IsCorpse
                                || (
                                    !item.IsMulti
                                    && (!item.IsLocked || item.IsLocked && itemData.IsContainer)
                                )
                            )
                            {
                                UpdateObjectHandles(item, useObjectHandles);
                            }

                            if (!item.IsMulti && !IsFoliageVisibleAtSeason(
                                ref itemData, item.Graphic, _world.Season, _world.ClientFeatures.SeasonalGraphics))
                            {
                                continue;
                            }

                            if (
                                !ProcessAlpha(
                                    obj,
                                    ref itemData,
                                    false,
                                    ref playerScreePos,
                                    cotZ,
                                    out bool allowSelection
                                )
                            )
                            {
                                continue;
                            }

                            if (
                                !itemData.IsMultiMovable
                                && itemData.IsFoliage
                                && HideFoliageForStumps(obj, profile, ref playerScreePos)
                            )
                            {
                                continue;
                            }

                            byte height = 0;

                            if (obj.AllowedToDraw)
                            {
                                height = CalculateObjectHeight(ref maxObjectZ, ref itemData);
                            }

                            if (maxObjectZ > maxZ)
                            {
                                return itemData.Height != 0 && maxObjectZ - maxZ < height;
                            }

                            if (item.IsCorpse)
                            {
                                // Corpses draw as animation frames, not base-anchored static art.
                                if (
                                    screenX < _minPixel.X
                                    || screenX > _maxPixel.X
                                    || screenY < _minPixel.Y
                                    || screenY > _maxPixel.Y
                                )
                                {
                                    continue;
                                }
                            }
                            else
                            {
                                // Ground items draw like statics (base-anchored, growing up), and
                                // many are light sources, so they need the same extent-aware culling.
                                int itemLightMargin = EmitsLight(obj, ref itemData) ? LightHaloCullMargin : 0;
                                ushort itemGraphic = item.DisplayedGraphic;

                                if (
                                    screenY < _minPixel.Y - itemLightMargin
                                    || IsBelowViewportBottom(screenY, itemGraphic, itemLightMargin)
                                    || IsSpriteOutsideHorizontally(screenX, itemGraphic, itemLightMargin)
                                )
                                {
                                    continue;
                                }
                            }

                            if (!item.IsCorpse)
                            {
                                CheckIfBehindATree(obj, ref itemData);
                            }

                            if (item.IsCorpse)
                            {
                                PushToRenderList(
                                    obj,
                                    _renderListAnimations,
                                    allowSelection
                                );
                            }
                            else
                            {
                                PushToRenderList(
                                    obj,
                                    _renderListStatics,
                                    true
                                );
                            }

                            break;
                        }

                    case GameEffect effect:
                        // An effect attached to an entity below the roof cut (player and entity under the same roof)
                        // is always drawn, even when the effect itself is raised above the cut. A mobile hidden by a
                        // surface overhead (upper floor seen from below) is not drawn, so neither are the effects attached to it.
                        if (
                            effect.Source != null
                            && !effect.Source.IsDestroyed
                            && effect.Source.Z < _maxZ
                        )
                        {
                            if (!effect.IsMoving && effect.Source is Mobile sourceMobile && HasSurfaceOverhead(sourceMobile))
                            {
                                continue;
                            }

                            obj.AlphaHue = 0xFF;
                        }
                        else if (obj.Z >= _maxZ && _maxZ < 127)
                        {
                            // Hidden at once: an effect is born opaque, and fading it out like a static would flash
                            // it for a few frames on the floors below.
                            obj.AlphaHue = 0;

                            continue;
                        }
                        else if (
                            !ProcessAlpha(
                                obj,
                                ref Client.Game.UO.FileManager.TileData.GetStaticTile(effect.Graphic),
                                false,
                                ref playerScreePos,
                                cotZ,
                                out _
                            )
                        )
                        {
                            continue;
                        }

                        if (screenY < _minPixel.Y || screenY > _maxPixel.Y)
                        {
                            continue;
                        }

                        if (effect.IsMoving) // TODO: check for typeof(MovingEffect) ?
                        { }

                        //PushToRenderList(obj, ref _renderList, ref _renderListStaticsHead, ref _renderListStaticsCount, false);

                        PushToRenderList(
                            obj,
                            _renderListEffects,
                            false
                        );
                        break;
                }
            }

            return false;
        }

        private void GetViewPort()
        {
            int oldDrawOffsetX = _offset.X;
            int oldDrawOffsetY = _offset.Y;
            Point old_scaled_offset = _last_scaled_offset;

            float zoom = Camera.Zoom;

            int winGamePosX = 0;
            int winGamePosY = 0;
            int winGameWidth = Camera.Bounds.Width;
            int winGameHeight = Camera.Bounds.Height;

            int winGameCenterX = winGamePosX + (winGameWidth >> 1);
            int winGameCenterY = winGamePosY + (winGameHeight >> 1) + (_world.Player.Z << 2);
            winGameCenterX -= (int)_world.Player.Offset.X;
            winGameCenterY -= (int)(_world.Player.Offset.Y - _world.Player.Offset.Z);

            int tileOffX = _world.Player.X - ProfileManager.CurrentProfile.PlayerOffset.X;
            int tileOffY = _world.Player.Y - ProfileManager.CurrentProfile.PlayerOffset.Y;

            int winDrawOffsetX = (tileOffX - tileOffY) * 22 - winGameCenterX;
            int winDrawOffsetY = (tileOffX + tileOffY) * 22 - winGameCenterY;

            int winGameScaledOffsetX;
            int winGameScaledOffsetY;
            int winGameScaledWidth;
            int winGameScaledHeight;

            if (zoom != 1f)
            {
                float left = winGamePosX;
                float right = winGameWidth + left;
                float top = winGamePosY;
                float bottom = winGameHeight + top;
                float newRight = right * zoom;
                float newBottom = bottom * zoom;

                winGameScaledOffsetX = (int)(left * zoom - (newRight - right));
                winGameScaledOffsetY = (int)(top * zoom - (newBottom - bottom));
                winGameScaledWidth = (int)(newRight - winGameScaledOffsetX);
                winGameScaledHeight = (int)(newBottom - winGameScaledOffsetY);
            }
            else
            {
                winGameScaledOffsetX = 0;
                winGameScaledOffsetY = 0;
                winGameScaledWidth = 0;
                winGameScaledHeight = 0;
            }

            // +1 extra tile in all directions to keep edge objects from popping out
            int size = (int)(Math.Max(winGameWidth / 44f + 1, winGameHeight / 44f + 1) * zoom) + 1;

            if (Camera.Offset.X != 0 || Camera.Offset.Y != 0)
            {
                tileOffX += (int)(zoom * (Camera.Offset.X + Camera.Offset.Y) / 44);
                tileOffY += (int)(zoom * (Camera.Offset.Y - Camera.Offset.X) / 44);
            }

            int realMinRangeX = Math.Max(0, tileOffX - size);
            int realMinRangeY = Math.Max(0, tileOffY - size);

            int realMaxRangeX = tileOffX + size;
            int realMaxRangeY = tileOffY + size;

            int drawOffset = (int)(44 / zoom);

            Point p = Point.Zero;
            p.X -= drawOffset;
            p.Y -= drawOffset;
            p = Camera.ScreenToWorld(p);
            int minPixelsX = p.X;
            int minPixelsY = p.Y;

            p.X = Camera.Bounds.Width + drawOffset;
            p.Y = Camera.Bounds.Height + drawOffset;
            p = Camera.ScreenToWorld(p);
            int maxPixelsX = p.X;
            int maxPixelsY = p.Y;

            if (
                UpdateDrawPosition
                || oldDrawOffsetX != winDrawOffsetX
                || oldDrawOffsetY != winDrawOffsetY
                || old_scaled_offset.X != winGameScaledOffsetX
                || old_scaled_offset.Y != winGameScaledOffsetY
                || _lastCamOffset != Camera.Offset
            )
            {
                UpdateDrawPosition = true;
                _lastCamOffset = Camera.Offset;
                _selectionDirty = true;
            }

            _minTile.X = realMinRangeX;
            _minTile.Y = realMinRangeY;
            _maxTile.X = realMaxRangeX;
            _maxTile.Y = realMaxRangeY;

            _minPixel.X = minPixelsX;
            _minPixel.Y = minPixelsY;
            _maxPixel.X = maxPixelsX;
            _maxPixel.Y = maxPixelsY;

            _offset.X = winDrawOffsetX;
            _offset.Y = winDrawOffsetY;

            _last_scaled_offset.X = winGameScaledOffsetX;
            _last_scaled_offset.Y = winGameScaledOffsetY;

            UpdateMaxDrawZ();
        }

        private struct TreeUnion
        {
            public TreeUnion(ushort start, ushort end)
            {
                Start = start;
                End = end;
            }

            public readonly ushort Start;
            public readonly ushort End;
        }
    }
}
