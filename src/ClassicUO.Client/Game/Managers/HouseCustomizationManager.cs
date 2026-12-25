// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Input;
using ClassicUO.Network;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.Managers
{
    public struct CustomBuildObject
    {
        public CustomBuildObject(ushort graphic)
        {
            Graphic = graphic;
            X = Y = Z = 0;
        }

        public ushort Graphic;
        public int X, Y, Z;
    }

    public sealed class HouseCustomizationManager
    {
        private const int FLOOR_HEIGHT = 20;

        public readonly List<CustomHouseWallCategory> Walls = new List<CustomHouseWallCategory>();
        public readonly List<CustomHouseFloor> Floors = new List<CustomHouseFloor>();
        public readonly List<CustomHouseDoor> Doors = new List<CustomHouseDoor>();
        public readonly List<CustomHouseMiscCategory> Miscs = new List<CustomHouseMiscCategory>();
        public readonly List<CustomHouseStair> Stairs = new List<CustomHouseStair>();
        public readonly List<CustomHouseTeleport> Teleports = new List<CustomHouseTeleport>();
        public readonly List<CustomHouseRoofCategory> Roofs = new List<CustomHouseRoofCategory>();
        public readonly List<CustomHousePlaceInfo> ObjectsInfo = new List<CustomHousePlaceInfo>();

        public IHouseCustomizationView View { get; internal set; }

        // The component tables above are immutable once parsed, so graphic lookups are memoized.
        // GenerateFloorPlace and the customization gump classify every component, and an uncached
        // lookup linearly scans the whole table (including misses), which dominates house load time.
        private readonly Dictionary<ushort, (int, int)> _wallLookup = new Dictionary<ushort, (int, int)>();
        private readonly Dictionary<ushort, (int, int)> _floorLookup = new Dictionary<ushort, (int, int)>();
        private readonly Dictionary<ushort, (int, int)> _doorLookup = new Dictionary<ushort, (int, int)>();
        private readonly Dictionary<ushort, (int, int)> _miscLookup = new Dictionary<ushort, (int, int)>();
        private readonly Dictionary<ushort, (int, int)> _stairLookup = new Dictionary<ushort, (int, int)>();
        private readonly Dictionary<ushort, (int, int)> _teleportLookup = new Dictionary<ushort, (int, int)>();
        private readonly Dictionary<ushort, (int, int)> _roofLookup = new Dictionary<ushort, (int, int)>();
        private readonly Dictionary<ushort, (int, int)> _placeInfoLookup = new Dictionary<ushort, (int, int)>();

        private readonly World _world;
        private Rectangle _bounds;

        /// <summary>
        /// Returns the buildable plot, dropping the entrance step row from the targeting bounds.
        /// </summary>
        /// <param name="bounds">Targeting bounds including the entrance row.</param>
        /// <returns>The buildable plot rectangle.</returns>
        internal static Rectangle GetPlot(Rectangle bounds) =>
            new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height - 1);

        /// <summary>
        /// Returns whether a tile lies inside the plot, optionally excluding its north and west edge lines.
        /// </summary>
        /// <param name="plot">Buildable plot returned by <see cref="GetPlot"/>.</param>
        /// <param name="x">Tile X coordinate.</param>
        /// <param name="y">Tile Y coordinate.</param>
        /// <param name="interiorOnly">True to require the tile to be strictly inside the north and west edges.</param>
        /// <returns>True when the tile is allowed.</returns>
        internal static bool InsidePlot(Rectangle plot, int x, int y, bool interiorOnly) =>
            plot.Contains(x, y) && (!interiorOnly || (x > plot.X && y > plot.Y));

        /// <summary>
        /// Maps a piece's relative Z to its zero-based story index, accounting for lowered roofs.
        /// </summary>
        /// <param name="relativeZ">Piece Z relative to the first story base.</param>
        /// <param name="roof">True when the ceiling offsets roofs three units below their story.</param>
        /// <returns>The zero-based story index.</returns>
        internal static int DesignLevel(int relativeZ, bool roof) =>
            Math.Max(0, (relativeZ + (roof ? 3 : 0)) / 20);

        public HouseCustomizationManager(World world, uint serial)
        {
            _world = world;
            Serial = serial;

            UOFileManager fileManager = Client.Game.UO.FileManager;
            // TODO: don't load the file txt every time the housemanager get initialized
            ParseFileWithCategory<CustomHouseWall, CustomHouseWallCategory>(Walls, fileManager.GetUOFilePath("walls.txt"));

            ParseFile(Floors, fileManager.GetUOFilePath("floors.txt"));
            ParseFile(Doors, fileManager.GetUOFilePath("doors.txt"));

            ParseFileWithCategory<CustomHouseMisc, CustomHouseMiscCategory>(Miscs, fileManager.GetUOFilePath("misc.txt"));

            ParseFile(Stairs, fileManager.GetUOFilePath("stairs.txt"));
            ParseFile(Teleports, fileManager.GetUOFilePath("teleprts.txt"));

            ParseFileWithCategory<CustomHouseRoof, CustomHouseRoofCategory>(Roofs, fileManager.GetUOFilePath("roof.txt"));

            ParseFile(ObjectsInfo, fileManager.GetUOFilePath("suppinfo.txt"));
            //


            InitializeHouse();
        }

        public int Category = -1, MaxPage = 1, CurrentFloor = 1, FloorCount = 4, RoofZ = 1, MinHouseZ = -120, Components, Fixtures, MaxComponets, MaxFixtures;
        public bool Erasing, SeekTile, ShowWindow, CombinedStair;


        public readonly int[] FloorVisionState = new int[4];


        private ushort _selectedGraphic;
        private CustomHousePlaceInfo _selectedInfo;

        public ushort SelectedGraphic
        {
            get => _selectedGraphic;
            set
            {
                _selectedGraphic = value;
                _selectedInfo = GetPlaceInfo(value);
            }
        }

        public readonly uint Serial;
        public Point StartPos, EndPos;
        public CUSTOM_HOUSE_GUMP_STATE State = CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL;

        private void InitializeHouse()
        {
            Item foundation = _world.Items.Get(Serial);

            if (foundation == null)
            {
                return;
            }

            MinHouseZ = foundation.Z + 7;

            if (foundation.MultiInfo.HasValue)
            {
                Rectangle multi = foundation.MultiInfo.Value;

                StartPos.X = foundation.X + multi.X + 1;
                StartPos.Y = foundation.Y + multi.Y + 1;
                EndPos.X = foundation.X + multi.Width + 1;
                EndPos.Y = foundation.Y + multi.Height + 1;
            }

            int width = Math.Abs(EndPos.X - StartPos.X);
            int height = Math.Abs(EndPos.Y - StartPos.Y);

            _bounds = new Rectangle(StartPos.X - 1, StartPos.Y - 1, width + 1, height + 2);

            if (width >= 13 || height >= 13)
            {
                FloorCount = 4;
            }
            else
            {
                FloorCount = 3;
            }

            int plotWidth = width + 1;
            int plotHeight = height + 1;
            int componentsOnFloor = (plotWidth - 1) * (plotHeight - 1);

            MaxComponets = FloorCount * (componentsOnFloor + 2 * (plotWidth + plotHeight) - 4) - (int) (FloorCount * componentsOnFloor * -0.25) + 2 * plotWidth + 3 * plotHeight - 5;

            MaxFixtures = MaxComponets / FLOOR_HEIGHT;
        }

        /// <summary>
        /// Generates the visual state and validates the placement of all components in the custom house.
        /// This includes identifying floors, stairs, roofs, and fixtures, and updating their rendering state based on visibility settings.
        /// </summary>
        public void GenerateFloorPlace()
        {
            Item foundationItem = _world.Items.Get(Serial);

            if (foundationItem == null || !_world.HouseManager.TryGetHouse(Serial, out House house))
            {
                return;
            }

            // Clear previously generated internal components
            house.ClearCustomHouseComponents(CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_GENERIC_INTERNAL);

            foreach (Multi item in house.Components)
            {
                if (!item.IsCustom)
                {
                    continue;
                }

                int currentFloor = -1;
                int floorZ = foundationItem.Z + 7;
                int itemZ = item.Z;

                bool ignore = false;

                // Determine which floor the item belongs to
                for (int i = 0; i < 4; i++)
                {
                    int offset = 0 /*i != 0 ? 0 : 7*/;

                    if (itemZ >= floorZ - offset && itemZ < floorZ + FLOOR_HEIGHT)
                    {
                        currentFloor = i;

                        break;
                    }

                    floorZ += FLOOR_HEIGHT;
                }

                if (currentFloor == -1)
                {
                    ignore = true;
                    currentFloor = 0;
                    //continue;
                }

                (int floorCheck1, int floorCheck2) = SeekFloor(item.Graphic);

                CUSTOM_HOUSE_MULTI_OBJECT_FLAGS state = item.State;

                // Identify if the item is a floor and update its vision state
                if (floorCheck1 != -1 && floorCheck2 != -1)
                {
                    state |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_FLOOR;

                    if (FloorVisionState[currentFloor] == (int) CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_HIDE_FLOOR)
                    {
                        state |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_IGNORE_IN_RENDER;
                    }
                    else if (FloorVisionState[currentFloor] == (int) CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_TRANSPARENT_FLOOR
                             || FloorVisionState[currentFloor] == (int) CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_TRANSLUCENT_FLOOR)
                    {
                        state |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_TRANSPARENT;
                    }
                }
                else
                {
                    // Identify other component types (stairs, roofs, fixtures)
                    (int stairCheck1, int stairCheck2) = SeekStair(item.Graphic);

                    if (stairCheck1 != -1 && stairCheck2 != -1)
                    {
                        state |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_STAIR;
                    }
                    else
                    {
                        (int roofCheck1, int roofCheck2) = SeekRoof(item.Graphic);

                        if (roofCheck1 != -1 && roofCheck2 != -1)
                        {
                            state |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_ROOF;
                            int roofLevel = DesignLevel(item.Z - MinHouseZ, true);

                            if (roofLevel < FloorCount)
                            {
                                currentFloor = roofLevel;
                                ignore = false;
                            }
                        }
                        else
                        {
                            (int fixtureCheck1, int fixtureCheck2) = SeekDoor(item.Graphic);

                            if (fixtureCheck1 == -1 || fixtureCheck2 == -1)
                            {
                                (fixtureCheck1, fixtureCheck2) = SeekTeleport(item.Graphic);

                                if (fixtureCheck1 != -1 && fixtureCheck2 != -1)
                                {
                                    state |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_FLOOR;
                                }
                            }
                            else
                            {
                                state |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_FIXTURE;
                            }
                        }
                    }

                    // Apply general vision states for non-floor content
                    if (!ignore)
                    {
                        if (FloorVisionState[currentFloor] == (int) CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_HIDE_CONTENT)
                        {
                            state |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_IGNORE_IN_RENDER;
                        }
                        else if (FloorVisionState[currentFloor] == (int) CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_TRANSPARENT_CONTENT)
                        {
                            state |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_TRANSPARENT;
                        }
                    }
                }

                if (!ignore)
                {
                    if (FloorVisionState[currentFloor] == (int) CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_HIDE_ALL)
                    {
                        state |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_IGNORE_IN_RENDER;
                    }
                }

                item.State = state;
            }

            int z = foundationItem.Z + 7;

            for (int x = StartPos.X + 1; x < EndPos.X; x++)
            {
                for (int y = StartPos.Y + 1; y < EndPos.Y; y++)
                {
                    IEnumerable<Multi> multi = house.GetMultiAt(x, y);

                    if (multi == null)
                    {
                        continue;
                    }

                    Multi floorMulti = null;
                    Multi floorCustomMulti = null;

                    foreach (Multi item in multi)
                    {
                        if (item.Z != z || (item.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_FLOOR) == 0)
                        {
                            continue;
                        }

                        if (item.IsCustom)
                        {
                            floorCustomMulti = item;
                        }
                        else
                        {
                            floorMulti = item;
                        }
                    }

                    if (floorMulti != null && floorCustomMulti == null)
                    {
                        Multi mo = house.Add
                        (
                            floorMulti.Graphic,
                            0,
                            (ushort) (foundationItem.X + (x - foundationItem.X)),
                            (ushort) (foundationItem.Y + (y - foundationItem.Y)),
                            (sbyte) z,
                            true,
                            false
                        );

                        mo.AlphaHue = 0xFF;

                        CUSTOM_HOUSE_MULTI_OBJECT_FLAGS state = CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_FLOOR | CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_GENERIC_INTERNAL;

                        if (FloorVisionState[0] == (int) CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_HIDE_FLOOR)
                        {
                            state |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_IGNORE_IN_RENDER;
                        }
                        else if (FloorVisionState[0] == (int) CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_TRANSPARENT_FLOOR
                                 || FloorVisionState[0] == (int) CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_TRANSLUCENT_FLOOR)
                        {
                            state |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_TRANSPARENT;
                        }

                        mo.State = state;
                    }
                }
            }

            // Recompute per-piece legality on the floor grid and flag any piece
            // that cannot be legally supported in its current position.
            ValidateDesignGrid(house.Components, GetPlot(_bounds), foundationItem.Z + 7, FloorCount,
                Client.Game.UO.FileManager.TileData.StaticData, GetPlaceInfo);

            z = foundationItem.Z + 7 + FLOOR_HEIGHT;

            ushort color = 0x0051;

            for (int i = 1; i < CurrentFloor; i++)
            {
                for (int x = _bounds.X; x < EndPos.X; x++)
                {
                    for (int y = _bounds.Y; y < EndPos.Y; y++)
                    {
                        bool perimeter = x == _bounds.X || y == _bounds.Y;
                        Multi mo = house.Add
                        (
                            0x0496,
                            (ushort)(perimeter ? 0x34 : color),
                            (ushort)(foundationItem.X + (x - foundationItem.X)),
                            (ushort)(foundationItem.Y + (y - foundationItem.Y)),
                            (sbyte) z,
                            true,
                            false
                        );

                        mo.AlphaHue = 0xFF;
                        mo.State = CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_GENERIC_INTERNAL | CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_TRANSPARENT;

                        if (perimeter)
                        {
                            mo.State |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_PERIMETER;
                        }

                        mo.AddToTile();
                    }
                }

                color += 5;
                z += FLOOR_HEIGHT;
            }

        }

        internal static bool ShouldGroupStairs(CUSTOM_HOUSE_BUILD_TYPE type, bool ctrl) =>
            type == CUSTOM_HOUSE_BUILD_TYPE.CHBT_STAIR && !ctrl;

        /// <summary>
        /// Handles the target event when clicking on the world during house customization.
        /// This can either seek a tile graphic, erase an existing component, or build a new one.
        /// </summary>
        /// <param name="place">The game object that was targeted.</param>
        public void OnTargetWorld(GameObject place)
        {
            // Check whether the action is in the house's premises
            if (place == null || !_bounds.Contains(place.X, place.Y))
                return;

            if (SeekTile && place is Multi)
            {
                SeekGraphic(place.Graphic);
                return;
            }

            // Apply a minor offset for roof tiles
            int zOffset = CurrentFloor == 1 ? -7 : -3;
            if (place.Z < _world.Player.Z + zOffset || place.Z >= _world.Player.Z + FLOOR_HEIGHT)
                return;

            Item foundationItem = _world.Items.Get(Serial);
            if (foundationItem == null || !_world.HouseManager.TryGetHouse(Serial, out House house))
                return;

            if (Erasing && !ProcessErasing(place, house, foundationItem))
                return;

            if (SelectedGraphic != 0)
                ProcessBuilding(place, house, foundationItem, View);

            GenerateFloorPlace();
            View?.RefreshView();
        }

        /// <summary>
        /// Hides or restores other houses while this one is being customized.
        /// </summary>
        /// <param name="visible">True to restore the components of other houses.</param>
        public void SetOtherHousesState(bool visible)
        {
            foreach (Multi multi in _world.HouseManager.Houses.Where(s => s.Serial != Serial)
                                       .SelectMany(s => s.Components))
            {
                if (visible)
                    multi.State &= ~CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_IGNORE_IN_RENDER;
                else
                    multi.State |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_IGNORE_IN_RENDER;
            }
        }

        /// <summary>
        /// Tears down the customization session when its active view is closed.
        /// </summary>
        /// <param name="view">The view asking to close; ignored if it is no longer the active view.</param>
        public void CloseView(IHouseCustomizationView view)
        {
            if (!ReferenceEquals(View, view))
                return;

            View = null;
            SetOtherHousesState(true);

            if (_world.CustomHouseManager == this)
                _world.CustomHouseManager = null;

            AsyncNetClient.Socket.Send_CustomHouseBuildingExit(_world);
            _world.TargetManager.CancelTarget();
        }

        /// <summary>
        /// Processes the erasure of a component at the targeted location.
        /// </summary>
        /// <param name="place">The targeted game object to erase.</param>
        /// <param name="house">The house object containing the component.</param>
        /// <param name="foundationItem">The foundation item of the house.</param>
        /// <returns>True if erasure was processed; otherwise, false.</returns>
        private bool ProcessErasing(GameObject place, House house, Item foundationItem)
        {
            if (place is not Multi)
                return false;

            if (!CanEraseHere(place, out CUSTOM_HOUSE_BUILD_TYPE type))
                return true;

            IEnumerable<Multi> multi = house.GetMultiAt(place.X, place.Y);

            if (multi?.Any() != true)
                return false;

            int z = 7 + (CurrentFloor - 1) * FLOOR_HEIGHT;

            if (type is CUSTOM_HOUSE_BUILD_TYPE.CHBT_STAIR or CUSTOM_HOUSE_BUILD_TYPE.CHBT_ROOF)
            {
                // Adjust Z for stair or roof erasure to match the target's actual Z
                z = place.Z - (foundationItem.Z + z) + z;
            }
            else if (place.Y == EndPos.Y)
            {
                // Servers store components on the far-south row at relative Z 0
                z = 0;
            }

            switch (type)
            {
                case CUSTOM_HOUSE_BUILD_TYPE.CHBT_STAIR:
                    // Ctrl uses the single-item path with the selected stair's relative Z.
                    EraseStair(place, house, foundationItem, z, ShouldGroupStairs(type, Keyboard.Ctrl));
                    break;
                case CUSTOM_HOUSE_BUILD_TYPE.CHBT_ROOF:
                    EraseRoof(place, foundationItem, z);
                    break;
                default:
                    EraseItem(place, foundationItem, z);
                    break;
            }

            return true;
        }

        /// <summary>
        ///     Erases a stair component, potentially deleting the entire stair group if requested.
        /// </summary>
        /// <param name="place">The targeted stair piece.</param>
        /// <param name="house">The house object.</param>
        /// <param name="foundationItem">The foundation item.</param>
        /// <param name="z">The relative Z coordinate for erasure.</param>
        /// <param name="deleteEntireGroup">
        ///     <para>If true, attempts to find and delete all connected stair pieces.</para>
        ///     <para>
        ///         Note that this logic has a "life of its own" and may not always behave the same way.
        ///         Something to improve upon, perhaps.
        ///     </para>
        /// </param>
        private void EraseStair(GameObject place, House house, Item foundationItem, int z, bool deleteEntireGroup = true)
        {
            List<Multi> stairPieces;

            if (deleteEntireGroup)
            {
                int stairFloorBase = GetStairFloorBase(place, foundationItem);
                (List<Multi> sameX, List<Multi> sameY) = CollectPotentialStairPieces(house, place, stairFloorBase);
                stairPieces = FindStairGroup(place, sameX, sameY);
            }
            else
                stairPieces = [];

            DeleteStairPieces(place, foundationItem, stairPieces, z);
        }

        /// <summary>
        /// Calculates the base Z coordinate of the floor containing the targeted stair piece.
        /// </summary>
        /// <param name="place">The stair piece.</param>
        /// <param name="foundationItem">The house foundation item.</param>
        /// <returns>The base Z coordinate of the floor.</returns>
        private int GetStairFloorBase(GameObject place, Item foundationItem)
        {
            int floorBase = foundationItem.Z;
            for (int f = 0; f < FloorCount; f++)
            {
                int fz = floorBase + 7 + f * FLOOR_HEIGHT;
                if (place.Z >= fz && place.Z < fz + FLOOR_HEIGHT)
                    return fz;
            }

            return floorBase;
        }

        /// <summary>
        /// Collects all custom stair pieces on the same floor and X or Y axis as the targeted piece.
        /// </summary>
        /// <param name="house">The house object.</param>
        /// <param name="place">The targeted stair piece.</param>
        /// <param name="stairFloorBase">The base Z coordinate of the floor.</param>
        /// <returns>A tuple containing lists of pieces on the same X and Y axis.</returns>
        private static (List<Multi> sameX, List<Multi> sameY) CollectPotentialStairPieces(House house, GameObject place, int stairFloorBase)
        {
            var sameX = new List<Multi>();
            var sameY = new List<Multi>();

            foreach (Multi comp in house.Components)
            {
                if (comp.IsDestroyed || !comp.IsCustom || (comp.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_STAIR) == 0)
                    continue;

                if (comp.Z < stairFloorBase || comp.Z >= stairFloorBase + FLOOR_HEIGHT)
                    continue;

                if (comp.X == place.X)
                    sameX.Add(comp);

                if (comp.Y == place.Y)
                    sameY.Add(comp);
            }

            return (sameX, sameY);
        }

        /// <summary>
        /// Identifies the group of stair pieces that form a continuous staircase around the targeted piece.
        /// </summary>
        /// <param name="place">The targeted stair piece.</param>
        /// <param name="sameX">Stair pieces on the same X axis.</param>
        /// <param name="sameY">Stair pieces on the same Y axis.</param>
        /// <returns>A list of stair pieces belonging to the same group.</returns>
        private List<Multi> FindStairGroup(GameObject place, List<Multi> sameX, List<Multi> sameY)
        {
            var stairPieces = new List<Multi>();
            int bestStart;

            // Staircases usually span 4 tiles; find which axis they are aligned on
            if (sameX.Count >= sameY.Count && sameX.Count > 0)
            {
                bestStart = FindBestStairWindow(place.Y, sameX, p => p.Y);

                foreach (Multi p in sameX)
                {
                    if (p.Y >= bestStart && p.Y <= bestStart + 3)
                        stairPieces.Add(p);
                }
                return stairPieces;
            }

            if (sameY.Count <= 0)
                return stairPieces;

            bestStart = FindBestStairWindow(place.X, sameY, p => p.X);
            stairPieces.AddRange(sameY.Where(p => p.X >= bestStart && p.X <= bestStart + 3));

            return stairPieces;
        }

        /// <summary>
        /// Finds the best 4-tile window along an axis that contains the most stair pieces, centered around the target coordinate.
        /// </summary>
        /// <param name="targetCoord">The coordinate of the targeted piece.</param>
        /// <param name="pieces">The list of pieces to search.</param>
        /// <param name="getCoord">A function to extract the relevant coordinate from a piece.</param>
        /// <returns>The starting coordinate of the best 4-tile window.</returns>
        private static int FindBestStairWindow(int targetCoord, List<Multi> pieces, Func<Multi, int> getCoord)
        {
            int bestCount = 0;
            int bestStart = targetCoord;

            // Iterate through possible 4-tile windows that could contain the target coordinate
            for (int start = targetCoord - 3; start <= targetCoord; start++)
            {
                int count = 0;

                foreach (Multi p in pieces)
                {
                    int coord = getCoord(p);
                    if (coord >= start && coord <= start + 3)
                        count++;
                }

                if (count > bestCount)
                {
                    bestCount = count;
                    bestStart = start;
                }
            }

            return bestStart;
        }

        /// <summary>
        /// Deletes the specified stair pieces from the house.
        /// </summary>
        /// <param name="place">The targeted stair piece.</param>
        /// <param name="foundationItem">The house foundation item.</param>
        /// <param name="stairPieces">The group of stair pieces to delete.</param>
        /// <param name="z">The relative Z coordinate for erasure.</param>
        private void DeleteStairPieces(GameObject place, Item foundationItem, List<Multi> stairPieces, int z)
        {
            bool isCombined = IsCombinedStaircase(stairPieces);

            if (isCombined)
            {
                int currentFloorOffset = 7 + (CurrentFloor - 1) * FLOOR_HEIGHT;

                foreach (Multi piece in stairPieces)
                {
                    // Calculate relative Z for each piece in the group
                    int pz = piece.Z - (foundationItem.Z + currentFloorOffset) + currentFloorOffset;
                    AsyncNetClient.Socket.Send_CustomHouseDeleteItem(_world, piece.Graphic, piece.X - foundationItem.X, piece.Y - foundationItem.Y, pz);
                    piece.Destroy();
                }
            }
            else
            {
                AsyncNetClient.Socket.Send_CustomHouseDeleteItem(_world, place.Graphic, place.X - foundationItem.X, place.Y - foundationItem.Y, z);
                place.Destroy();
            }
        }

        /// <summary>
        /// Determines if the given stair pieces form a combined (multi-level) staircase.
        /// </summary>
        /// <param name="stairPieces">The list of stair pieces to check.</param>
        /// <returns>True if they form a combined staircase; otherwise, false.</returns>
        private bool IsCombinedStaircase(List<Multi> stairPieces)
        {
            if (stairPieces.Count <= 1)
            {
                return false;
            }

            int firstZ = stairPieces[0].Z;

            for (int i = 1; i < stairPieces.Count; i++)
            {
                if (stairPieces[i].Z != firstZ)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Sends a request to erase a roof component.
        /// </summary>
        /// <param name="place">The roof component to erase.</param>
        /// <param name="foundationItem">The house foundation item.</param>
        /// <param name="z">The relative Z coordinate.</param>
        private void EraseRoof(GameObject place, Item foundationItem, int z)
        {
            AsyncNetClient.Socket.Send_CustomHouseDeleteRoof(_world, place.Graphic, place.X - foundationItem.X, place.Y - foundationItem.Y, z);
            place.Destroy();
        }

        /// <summary>
        /// Sends a request to erase a general item component.
        /// </summary>
        /// <param name="place">The item component to erase.</param>
        /// <param name="foundationItem">The house foundation item.</param>
        /// <param name="z">The relative Z coordinate.</param>
        private void EraseItem(GameObject place, Item foundationItem, int z)
        {
            AsyncNetClient.Socket.Send_CustomHouseDeleteItem(_world, place.Graphic, place.X - foundationItem.X, place.Y - foundationItem.Y, z);
            place.Destroy();
        }

        /// <summary>
        /// Processes building a new component at the targeted location.
        /// </summary>
        /// <param name="place">The targeted game object (used for coordinates).</param>
        /// <param name="house">The house object.</param>
        /// <param name="foundationItem">The house foundation item.</param>
        /// <param name="gump">The active house customization view.</param>
        private void ProcessBuilding(GameObject place, House house, Item foundationItem, IHouseCustomizationView gump)
        {
            var list = new List<CustomBuildObject>();

            if (!CanBuildHere(list, out CUSTOM_HOUSE_BUILD_TYPE type) || list.Count <= 0)
            {
                return;
            }

            int placeX = place.X;
            int placeY = place.Y;

            if (type == CUSTOM_HOUSE_BUILD_TYPE.CHBT_STAIR && CombinedStair)
            {
                BuildCombinedStair(foundationItem, gump, placeX, placeY);
            }
            else
            {
                BuildItem(place, house, foundationItem, list, type);
            }

            int xx = placeX - foundationItem.X;
            int yy = placeY - foundationItem.Y;
            int z = foundationItem.Z + 7 + (CurrentFloor - 1) * FLOOR_HEIGHT;

            if (type == CUSTOM_HOUSE_BUILD_TYPE.CHBT_STAIR && !CombinedStair)
            {
                z = foundationItem.Z;
            }
            else if (placeY == EndPos.Y)
            {
                // Servers store components on the far-south row at relative Z 0
                z = foundationItem.Z;
            }

            AddBuiltObjectsToHouse(house, foundationItem, list, xx, yy, z);
        }

        /// <summary>
        /// Adds a list of built objects to the house's internal component list for rendering.
        /// </summary>
        /// <param name="house">The house object.</param>
        /// <param name="foundationItem">The house foundation item.</param>
        /// <param name="list">The list of objects to add.</param>
        /// <param name="xx">Relative X offset from foundation.</param>
        /// <param name="yy">Relative Y offset from foundation.</param>
        /// <param name="z">Absolute Z base coordinate.</param>
        private void AddBuiltObjectsToHouse(House house, Item foundationItem, List<CustomBuildObject> list, int xx, int yy, int z)
        {
            foreach (CustomBuildObject item in list)
            {
                house.Add
                (
                    item.Graphic,
                    0,
                    (ushort)(foundationItem.X + xx + item.X),
                    (ushort)(foundationItem.Y + yy + item.Y),
                    (sbyte)(z + item.Z),
                    true,
                    false
                );
            }
        }

        /// <summary>
        /// Sends a request to build a combined (multi-tile) staircase.
        /// </summary>
        /// <param name="foundationItem">The house foundation item.</param>
        /// <param name="gump">The active house customization view.</param>
        /// <param name="placeX">The target X coordinate.</param>
        /// <param name="placeY">The target Y coordinate.</param>
        private void BuildCombinedStair(Item foundationItem, IHouseCustomizationView gump, int placeX, int placeY)
        {
            if (gump == null || gump.Page < 0 || gump.Page >= Stairs.Count)
                return;

            CustomHouseStair stair = Stairs[gump.Page];
            ushort graphic = 0;

            if (SelectedGraphic == stair.North)
                graphic = (ushort)stair.MultiNorth;
            else if (SelectedGraphic == stair.East)
                graphic = (ushort)stair.MultiEast;
            else if (SelectedGraphic == stair.South)
                graphic = (ushort)stair.MultiSouth;
            else if (SelectedGraphic == stair.West)
                graphic = (ushort)stair.MultiWest;

            if (graphic != 0)
                AsyncNetClient.Socket.Send_CustomHouseAddStair(_world, graphic, placeX - foundationItem.X, placeY - foundationItem.Y);
        }

        /// <summary>
        /// Builds a single item or non-combined stair piece.
        /// </summary>
        /// <param name="place">The targeted game object.</param>
        /// <param name="house">The house object.</param>
        /// <param name="foundationItem">The house foundation item.</param>
        /// <param name="list">The list of objects to build.</param>
        /// <param name="type">The type of build action.</param>
        private void BuildItem(GameObject place, House house, Item foundationItem, List<CustomBuildObject> list, CUSTOM_HOUSE_BUILD_TYPE type)
        {
            CustomBuildObject item = list[0];
            int x = place.X - foundationItem.X + item.X;
            int y = place.Y - foundationItem.Y + item.Y;
            IEnumerable<Multi> multiAtTarget = house.GetMultiAt(place.X + item.X, place.Y + item.Y);

            if (multiAtTarget?.Any() != true && type != CUSTOM_HOUSE_BUILD_TYPE.CHBT_STAIR && place.Y + item.Y != EndPos.Y)
                return;

            if (!CombinedStair)
                ClearExistingItemsForBuild(multiAtTarget, type);

            SendBuildRequest(item, type, x, y);
        }

        /// <summary>
        /// Clears existing custom items at the target location that would conflict with a new build.
        /// </summary>
        /// <param name="multiAtTarget">The collection of components at the target location.</param>
        /// <param name="type">The type of build action.</param>
        private void ClearExistingItemsForBuild(IEnumerable<Multi> multiAtTarget, CUSTOM_HOUSE_BUILD_TYPE type)
        {
            foreach (Multi multiObject in multiAtTarget)
            {
                if (ShouldClearItem(multiObject, type))
                {
                    multiObject.Destroy();
                }
            }
        }

        /// <summary>
        /// Determines if a specific component should be cleared to make room for a new build of the specified type.
        /// </summary>
        /// <param name="multiObject">The existing component to check.</param>
        /// <param name="type">The type of build action.</param>
        /// <returns>True if the item should be cleared; otherwise, false.</returns>
        private bool ShouldClearItem(Multi multiObject, CUSTOM_HOUSE_BUILD_TYPE type)
        {
            if (!OccupiesStory(multiObject, MinHouseZ, CurrentFloor, false))
                return false;

            return type switch
            {
                CUSTOM_HOUSE_BUILD_TYPE.CHBT_STAIR => (multiObject.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_STAIR) != 0,
                CUSTOM_HOUSE_BUILD_TYPE.CHBT_ROOF => (multiObject.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_ROOF) != 0,
                CUSTOM_HOUSE_BUILD_TYPE.CHBT_FLOOR => (multiObject.State & (CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_FLOOR | CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_FIXTURE)) != 0,
                _ => (multiObject.State & (
                    CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_STAIR |
                    CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_ROOF |
                    CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_FLOOR |
                    CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_DONT_REMOVE)
                ) == 0
            };
        }

        /// <summary>
        /// Sends a network request to build a custom house component.
        /// </summary>
        /// <param name="item">The object to build.</param>
        /// <param name="type">The type of build action.</param>
        /// <param name="x">The relative X coordinate.</param>
        /// <param name="y">The relative Y coordinate.</param>
        private void SendBuildRequest(CustomBuildObject item, CUSTOM_HOUSE_BUILD_TYPE type, int x, int y)
        {
            if (type == CUSTOM_HOUSE_BUILD_TYPE.CHBT_ROOF)
                AsyncNetClient.Socket.Send_CustomHouseAddRoof(_world, item.Graphic, x, y, item.Z);
            else
                AsyncNetClient.Socket.Send_CustomHouseAddItem(_world, item.Graphic, x, y);
        }

        /// <summary>
        /// Seeks a graphic in the available customization lists and updates the UI state if found.
        /// </summary>
        /// <param name="graphic">The graphic to seek.</param>
        private void SeekGraphic(ushort graphic)
        {
            CUSTOM_HOUSE_GUMP_STATE state = 0;
            (int res1, int res2) = ExistsInList(ref state, graphic);

            if (res1 == -1 || res2 == -1)
                return;

            State = state;
            IHouseCustomizationView gump = View;

            if (gump == null)
                return;

            if (State is CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL or CUSTOM_HOUSE_GUMP_STATE.CHGS_ROOF or CUSTOM_HOUSE_GUMP_STATE.CHGS_MISC)
            {
                Category = res1;
                gump.Page = res2;
            }
            else
            {
                Category = -1;
                gump.Page = res1;
            }

            gump.UpdateMaxPage();
            SetTargetMulti();
            SelectedGraphic = graphic;
            gump.RefreshView();
        }

        /// <summary>
        /// Resets the targeting state for custom house building.
        /// </summary>
        public void SetTargetMulti()
        {
            _world.TargetManager.SetTargetingMulti
            (
                0,
                0,
                0,
                0,
                0,
                0
            );

            Erasing = false;
            SeekTile = false;
            SelectedGraphic = 0;
            CombinedStair = false;
        }

        internal static bool OccupiesStory(Multi piece, int baseZ, int story, bool includeAbove)
        {
            if (!piece.IsCustom || piece.IsDestroyed ||
                (piece.State & (CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_GENERIC_INTERNAL |
                                CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_PREVIEW)) != 0)
            {
                return false;
            }

            bool roof = (piece.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_ROOF) != 0;
            int pieceStory = 1 + DesignLevel(piece.Z - baseZ, roof);
            return pieceStory == story || (includeAbove && pieceStory == story + 1);
        }

        /// <summary>
        /// Validates if the currently selected component can be built at the current targeting location.
        /// This method checks for component limits, floor restrictions, and collisions with existing components.
        /// </summary>
        /// <param name="list">A list to be populated with the components to be built.</param>
        /// <param name="type">Outputs the identified build type.</param>
        /// <returns>True if building is allowed; otherwise, false.</returns>
        public bool CanBuildHere(List<CustomBuildObject> list, out CUSTOM_HOUSE_BUILD_TYPE type)
        {
            type = CUSTOM_HOUSE_BUILD_TYPE.CHBT_NORMAL;

            if (SelectedGraphic == 0)
            {
                return false;
            }

            Item foundationItem = _world.Items.Get(Serial);

            if (foundationItem == null || !_world.HouseManager.TryGetHouse(foundationItem, out House house))
                return false;

            bool result = true;

            // Handle combined staircase building logic
            if (CombinedStair)
            {
                if (Components + 10 > MaxComponets || CurrentFloor >= FloorCount)
                {
                    return false;
                }

                (int res1, int res2) = SeekStair(SelectedGraphic);

                if (res1 == -1 || res2 == -1 || res1 >= Stairs.Count)
                {
                    list.Add(new CustomBuildObject()
                    {
                        Graphic = SelectedGraphic,
                        X = 0,
                        Y = 0,
                        Z = 0
                    });

                    return false;
                }

                CustomHouseStair item = Stairs[res1];

                // Add all pieces of the multi-tile staircase to the build list
                if (SelectedGraphic == item.North)
                {
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 0, Y = -3, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 0, Y = -2, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 0, Y = -1, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.North, X = 0, Y = 0, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 0, Y = -3, Z = 5 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 0, Y = -2, Z = 5 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.North, X = 0, Y = -1, Z = 5 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 0, Y = -3, Z = 10 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.North, X = 0, Y = -2, Z = 10 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.North, X = 0, Y = -3, Z = 15 });
                }
                else if (SelectedGraphic == item.East)
                {
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.East, X = 0, Y = 0, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 1, Y = 0, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 2, Y = 0, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 3, Y = 0, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.East, X = 1, Y = 0, Z = 5 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 2, Y = 0, Z = 5 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 3, Y = 0, Z = 5 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.East, X = 2, Y = 0, Z = 10 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 3, Y = 0, Z = 10 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.East, X = 3, Y = 0, Z = 15 });
                }
                else if (SelectedGraphic == item.South)
                {
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.South, X = 0, Y = 0, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 0, Y = 1, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 0, Y = 2, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 0, Y = 3, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.South, X = 0, Y = 1, Z = 5 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 0, Y = 2, Z = 5 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 0, Y = 3, Z = 5 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.South, X = 0, Y = 2, Z = 10 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = 0, Y = 3, Z = 10 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.South, X = 0, Y = 3, Z = 15 });
                }
                else if (SelectedGraphic == item.West)
                {
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = -3, Y = 0, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = -2, Y = 0, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = -1, Y = 0, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.West, X = 0, Y = 0, Z = 0 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = -3, Y = 0, Z = 5 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = -2, Y = 0, Z = 5 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.West, X = -1, Y = 0, Z = 5 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.Block, X = -3, Y = 0, Z = 10 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.West, X = -2, Y = 0, Z = 10 });
                    list.Add(new CustomBuildObject { Graphic = (ushort)item.West, X = -3, Y = 0, Z = 15 });
                }
                else
                {
                    list.Add(new CustomBuildObject { Graphic = SelectedGraphic, X = 0, Y = 0, Z = 0 });
                }

                type = CUSTOM_HOUSE_BUILD_TYPE.CHBT_STAIR;
            }
            else
            {
                // Check if building a door or teleport (fixtures)
                (int fixCheck1, int fixCheck2) = SeekDoor(SelectedGraphic);

                bool isFixture = false;

                if (fixCheck1 == -1 || fixCheck2 == -1)
                {
                    (fixCheck1, fixCheck2) = SeekTeleport(SelectedGraphic);

                    isFixture = fixCheck1 != -1 && fixCheck2 != -1;

                    if (isFixture)
                    {
                        type = CUSTOM_HOUSE_BUILD_TYPE.CHBT_FLOOR;
                    }
                }
                else
                {
                    isFixture = true;
                    type = CUSTOM_HOUSE_BUILD_TYPE.CHBT_NORMAL;
                }

                if (isFixture)
                {
                    if (Fixtures + 1 > MaxFixtures)
                    {
                        result = false;
                    }
                }
                else if (Components + 1 > MaxComponets)
                {
                    result = false;
                }

                if (State == CUSTOM_HOUSE_GUMP_STATE.CHGS_ROOF)
                {
                    list.Add(new CustomBuildObject { Graphic = SelectedGraphic, X = 0, Y = 0, Z = (RoofZ - 2) * 3 });
                    type = CUSTOM_HOUSE_BUILD_TYPE.CHBT_ROOF;
                }
                else
                {
                    if (State == CUSTOM_HOUSE_GUMP_STATE.CHGS_STAIR)
                    {
                        list.Add(new CustomBuildObject { Graphic = SelectedGraphic, X = 0, Y = 1, Z = 0 });
                        type = CUSTOM_HOUSE_BUILD_TYPE.CHBT_STAIR;
                    }
                    else
                    {
                        if (State == CUSTOM_HOUSE_GUMP_STATE.CHGS_FLOOR)
                        {
                            type = CUSTOM_HOUSE_BUILD_TYPE.CHBT_FLOOR;
                        }

                        list.Add(new CustomBuildObject { Graphic = SelectedGraphic, X = 0, Y = 0, Z = 0 });
                    }
                }
            }

            if (SelectedObject.Object is GameObject gobj)
            {
                if (!_bounds.Contains(gobj.X, gobj.Y))
                    return false;

                var plot = GetPlot(_bounds);

                for (int i = 0; i < list.Count; ++i)
                {
                    CustomBuildObject item = list[i];
                    if (type == CUSTOM_HOUSE_BUILD_TYPE.CHBT_STAIR)
                    {
                        if (CombinedStair)
                        {
                            if (item.Z != 0)
                                continue;
                        }
                        else
                        {
                            if (gobj.Y + item.Y < EndPos.Y || gobj.X + item.X == _bounds.X || gobj.Z >= MinHouseZ)
                                return false;

                            if (gobj.Y + item.Y != EndPos.Y)
                            {
                                item.Y = 0;
                                list[0] = item;
                            }
                            continue;
                        }
                    }

                    int tileX = gobj.X + item.X;
                    int tileY = gobj.Y + item.Y;
                    bool interiorOnly = CombinedStair || type == CUSTOM_HOUSE_BUILD_TYPE.CHBT_FLOOR;

                    if (!InsidePlot(plot, tileX, tileY, interiorOnly) ||
                        (!CombinedStair && !AllowsEdge(_selectedInfo, tileX == plot.X, tileY == plot.Y)))
                    {
                        return false;
                    }

                    if (type != CUSTOM_HOUSE_BUILD_TYPE.CHBT_FLOOR)
                    {
                        foreach (Multi multi in house.GetMultiAt(gobj.X + item.X, gobj.Y + item.Y))
                        {
                            if (OccupiesStory(multi, MinHouseZ, CurrentFloor, CombinedStair))
                            {
                                if (type == CUSTOM_HOUSE_BUILD_TYPE.CHBT_STAIR)
                                {
                                    if ((multi.State & (CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_FLOOR | CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_DONT_REMOVE)) == 0)
                                        return false;
                                }
                                else
                                {
                                    if ((multi.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_STAIR) != 0)
                                        return false;
                                }
                            }
                        }
                    }
                }
            }

            return result && SelectedObject.Object is GameObject;
        }

        /// <summary>
        /// Determines if a component can be erased at the targeted location.
        /// </summary>
        /// <param name="place">The game object to check for erasure.</param>
        /// <param name="type">Outputs the identified build type of the component at the location.</param>
        /// <returns>True if erasure is allowed; otherwise, false.</returns>
        public bool CanEraseHere(GameObject place, out CUSTOM_HOUSE_BUILD_TYPE type)
        {
            type = CUSTOM_HOUSE_BUILD_TYPE.CHBT_NORMAL;

            if (place != null && place is Multi multi)
            {
                if (multi.IsCustom && (multi.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_GENERIC_INTERNAL) == 0)
                {
                    if ((multi.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_FLOOR) != 0)
                    {
                        type = CUSTOM_HOUSE_BUILD_TYPE.CHBT_FLOOR;
                    }
                    else if ((multi.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_STAIR) != 0)
                    {
                        type = CUSTOM_HOUSE_BUILD_TYPE.CHBT_STAIR;
                    }
                    else if ((multi.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_ROOF) != 0)
                    {
                        type = CUSTOM_HOUSE_BUILD_TYPE.CHBT_ROOF;
                    }
                    else if (_bounds.Contains(place.X, place.Y) && place.Z >= MinHouseZ)
                    {
                        // it's into the bounds
                    }
                    else
                    {
                        return false;
                    }

                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Checks if a graphic exists in any of the custom house component lists and returns its location.
        /// </summary>
        /// <param name="state">The gump state corresponding to the component type found.</param>
        /// <param name="graphic">The graphic to search for.</param>
        /// <returns>A tuple containing the category index and item index (or page index).</returns>
        public (int, int) ExistsInList(ref CUSTOM_HOUSE_GUMP_STATE state, ushort graphic)
        {
            (int res1, int res2) = SeekWall(graphic);

            if (res1 == -1 || res2 == -1)
            {
                (res1, res2) = SeekFloor(graphic);

                if (res1 == -1 || res2 == -1)
                {
                    (res1, res2) = SeekDoor(graphic);

                    if (res1 == -1 || res2 == -1)
                    {
                        (res1, res2) = SeekMisc(graphic);

                        if (res1 == -1 || res2 == -1)
                        {
                            (res1, res2) = SeekStair(graphic);

                            if (res1 == -1 || res2 == -1)
                            {
                                (res1, res2) = SeekRoof(graphic);

                                if (res1 != -1 && res2 != -1)
                                {
                                    state = CUSTOM_HOUSE_GUMP_STATE.CHGS_ROOF;
                                }
                            }
                            else
                            {
                                state = CUSTOM_HOUSE_GUMP_STATE.CHGS_STAIR;
                            }
                        }
                        else
                        {
                            (int res_1, int res_2) = SeekTeleport(graphic);

                            if (res_1 != -1 && res_2 != -1)
                            {
                                state = CUSTOM_HOUSE_GUMP_STATE.CHGS_FIXTURE;
                                res1 = res_1;
                                res2 = res_2;
                            }
                            else
                            {
                                state = CUSTOM_HOUSE_GUMP_STATE.CHGS_MISC;
                            }
                        }
                    }
                    else
                    {
                        state = CUSTOM_HOUSE_GUMP_STATE.CHGS_DOOR;
                    }
                }
                else
                {
                    state = CUSTOM_HOUSE_GUMP_STATE.CHGS_FLOOR;
                }
            }
            else
            {
                state = CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL;
            }

            return (res1, res2);
        }

        private CustomHousePlaceInfo GetPlaceInfo(ushort graphic)
        {
            if (graphic == 0)
            {
                return null;
            }

            (int i1, int i2) = SeekPlaceInfo(graphic);

            return i1 != -1 && i2 != -1 ? ObjectsInfo[i1] : null;
        }

        // One cell of the floor-plan grid: the piece in each slot plus the legality and
        // support state settled by the validation passes.
        private struct DesignCell
        {
            public ushort Floor;
            public ushort Object;
            public ushort Roof;
            public bool FloorLegal;
            public bool RoofLegal;
            public byte ObjectLegal;   // 0 = not legal; higher values are support ranks

            public bool Visited;       // floor pass has processed this cell
            public bool Support;       // braced by a wall
            public bool FloorSupport;  // reached by a floor run
            public bool RoofSupport;   // reached by a roof run
        }

        // Recompute the legality of every placed piece.
        //
        // The design is laid out on a width x height x floors grid of cells; each cell
        // tracks the floor, wall/object and roof piece on it. Legality is settled one
        // floor at a time through a fixed sequence of sweeps: reset, push support up from
        // the floor below, flow floor/roof support along runs back to a braced cell, then
        // mark floors, roofs and walls legal from the settled support and the per-piece
        // support columns. The settled legal flags are written back onto each Multi.
        /// <summary>
        /// Recomputes <see cref="CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_INCORRECT_PLACE"/> for every placed design piece.
        /// </summary>
        /// <param name="components">House components to validate.</param>
        /// <param name="plot">Buildable plot, excluding the entrance step row.</param>
        /// <param name="baseZ">Absolute Z of the first story.</param>
        /// <param name="levels">Number of buildable stories.</param>
        /// <param name="tiles">Static tile data used to classify each piece.</param>
        /// <param name="getPlaceInfo">Looks up the support info for a graphic, or null when absent.</param>
        internal static void ValidateDesignGrid(List<Multi> components, Rectangle plot, int baseZ, int levels,
            StaticTiles[] tiles, Func<ushort, CustomHousePlaceInfo> getPlaceInfo)
        {
            int ox = plot.X;
            int oy = plot.Y;
            int w = plot.Width;
            int h = plot.Height;

            if (w < 1 || w > 32 || h < 1 || h > 32 || levels < 1 || levels > 4)
            {
                return;
            }

            var grid = new DesignCell[w, h, levels];

            int CanGoW(ushort gfx) { CustomHousePlaceInfo i = getPlaceInfo(gfx); return i == null ? 0 : i.CanGoW; }
            int CanGoN(ushort gfx) { CustomHousePlaceInfo i = getPlaceInfo(gfx); return i == null ? 0 : i.CanGoN; }
            int CanGoNWS(ushort gfx) { CustomHousePlaceInfo i = getPlaceInfo(gfx); return i == null ? 0 : i.CanGoNWS; }
            int DirectSup(ushort gfx) { CustomHousePlaceInfo i = getPlaceInfo(gfx); return i == null ? 0 : i.DirectSupports; }

            bool InGrid(int x, int y) => (uint)x < (uint)w && (uint)y < (uint)h;

            int SlotOf(Multi piece)
            {
                // The housing catalog identifies roofs even when tiledata describes
                // a short surface (e.g. bark roof 9984).
                if ((piece.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_ROOF) != 0)
                {
                    return 2;
                }

                // Out-of-range graphics take the empty-entry path (Height 0) used by TileDataLoader.GetStaticTile.
                if (piece.Graphic >= tiles.Length)
                {
                    return 0;
                }

                ref StaticTiles td = ref tiles[piece.Graphic];

                if (td.Height < 2 || (td.Flags & TileFlag.Surface) != 0)
                {
                    return 0;
                }

                return (td.Flags & TileFlag.Roof) != 0 ? 2 : 1;
            }

            // Does neighbour piece "other" brace "me" from direction (dx,dy)?
            bool AdjPair(ushort me, ushort other, int dx, int dy)
            {
                if (me == 0 || other == 0)
                {
                    return false;
                }

                CustomHousePlaceInfo m = getPlaceInfo(me);
                CustomHousePlaceInfo o = getPlaceInfo(other);

                if (m == null || o == null)
                {
                    return false;
                }

                if (dx < 0)
                {
                    return (m.AdjUW != 0 && o.AdjUE != 0) || (m.AdjLW != 0 && o.AdjLE != 0);
                }

                if (dx > 0)
                {
                    return (m.AdjUE != 0 && o.AdjUW != 0) || (m.AdjLE != 0 && o.AdjLW != 0);
                }

                if (dy < 0)
                {
                    return (m.AdjUN != 0 && o.AdjUS != 0) || (m.AdjLN != 0 && o.AdjLS != 0);
                }

                return (m.AdjUS != 0 && o.AdjUN != 0) || (m.AdjLS != 0 && o.AdjLN != 0);
            }

            // A wall on the plot edge is only allowed there if its can-go columns permit it.
            bool EdgeGuard(int x, int y, int l) =>
                (x != 0 || ((y != 0 || CanGoNWS(grid[0, 0, l].Object) != 0) && CanGoW(grid[0, y, l].Object) != 0))
                && (y != 0 || CanGoN(grid[x, 0, l].Object) != 0);

            // Fill the grid graphics from the placed components.
            foreach (Multi mm in components)
            {
                if (!mm.IsCustom || mm.IsDestroyed || (mm.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_PREVIEW) != 0)
                {
                    continue;
                }

                // Skip the auto-generated floor-plan helpers: they are not real design
                // pieces and would drop phantom floors (and locks) under walls.
                if ((mm.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_GENERIC_INTERNAL) != 0)
                {
                    continue;
                }

                int gx = mm.X - ox;
                int gy = mm.Y - oy;

                if (!InGrid(gx, gy))
                {
                    continue;
                }

                int l = DesignLevel(mm.Z - baseZ, (mm.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_ROOF) != 0);

                if (l >= levels)
                {
                    continue;
                }

                ushort gr = mm.Graphic;

                switch (SlotOf(mm))
                {
                    case 0:
                        // Teleporters (0x181D..0x1828) need support like other
                        // surfaces. They must not disable a wall in the same cell.
                        grid[gx, gy, l].Floor = gr;
                        break;

                    case 2:
                        grid[gx, gy, l].Roof = gr;
                        break;

                    default:
                        grid[gx, gy, l].Object = gr;
                        break;
                }
            }

            int[] dx = { -1, 1, 0, 0 };
            int[] dy = { 0, 0, -1, 1 };

            // Run-length support scan along (dx,dy): walk while the slot piece is present;
            // on reaching a cell already supported, mark every cell along the run supported.
            bool Run(int x, int y, int l, int sx, int sy, bool roof)
            {
                for (int step = 1; step < 0x13; step++)
                {
                    int cx = x + sx * step;
                    int cy = y + sy * step;

                    if (!InGrid(cx, cy))
                    {
                        return false;
                    }

                    ref DesignCell c = ref grid[cx, cy, l];

                    if ((roof ? c.Roof : c.Floor) == 0)
                    {
                        return false;
                    }

                    if (c.Support || (roof ? c.RoofSupport : c.FloorSupport))
                    {
                        for (int k = 1; k <= step; k++)
                        {
                            ref DesignCell run = ref grid[x + sx * k, y + sy * k, l];

                            if (roof)
                            {
                                run.RoofSupport = true;
                            }
                            else
                            {
                                run.FloorSupport = true;
                            }
                        }

                        return true;
                    }
                }

                return false;
            }

            bool FloorRun(int x, int y, int l) =>
                Run(x, y, l, 0, 1, false) | Run(x, y, l, 1, 0, false) | Run(x, y, l, -1, 0, false) | Run(x, y, l, 0, -1, false);

            bool RoofRun(int x, int y, int l) =>
                Run(x, y, l, 0, 1, true) | Run(x, y, l, 1, 0, true) | Run(x, y, l, -1, 0, true) | Run(x, y, l, 0, -1, true);

            // Spread support from a supported piece below into this level's neighbourhood.
            void Spread(int x, int y, int l)
            {
                grid[x, y, l].Support = true;

                ushort below = l >= 1 ? grid[x, y, l - 1].Object : (ushort)0;
                bool handled = false;

                if (InGrid(x + 1, y) && CanGoW(below) != 0)
                {
                    grid[x + 1, y, l].FloorSupport = true;
                    grid[x + 1, y, l].RoofSupport = true;
                    handled = true;
                }

                if (!handled && InGrid(x, y + 1) && CanGoN(below) != 0)
                {
                    grid[x, y + 1, l].FloorSupport = true;
                    grid[x, y + 1, l].RoofSupport = true;
                }

                if (grid[x, y, l].Floor != 0)
                {
                    if (InGrid(x + 1, y)) grid[x + 1, y, l].FloorSupport = true;
                    if (InGrid(x - 1, y)) grid[x - 1, y, l].FloorSupport = true;
                    if (InGrid(x, y + 1)) grid[x, y + 1, l].FloorSupport = true;
                    if (InGrid(x, y - 1)) grid[x, y - 1, l].FloorSupport = true;
                }

                if (grid[x, y, l].Roof != 0)
                {
                    for (int nx = x - 1; nx <= x + 1; nx++)
                    {
                        for (int ny = y - 1; ny <= y + 1; ny++)
                        {
                            if ((nx != x || ny != y) && InGrid(nx, ny))
                            {
                                grid[nx, ny, l].RoofSupport = true;
                            }
                        }
                    }
                }
            }

            for (int l = 0; l < levels; l++)
            {
                // Reset working state; ground cells start braced by the foundation.
                for (int x = 0; x < w; x++)
                {
                    for (int y = 0; y < h; y++)
                    {
                        ref DesignCell c = ref grid[x, y, l];
                        c.Visited = false;
                        c.Support = false;
                        c.FloorSupport = false;
                        c.RoofSupport = false;
                        c.FloorLegal = false;
                        c.RoofLegal = false;
                        c.ObjectLegal = 0;

                        if (l == 0)
                        {
                            c.Support = true;
                            c.FloorSupport = true;
                            c.RoofSupport = true;
                        }
                    }
                }

                // Push support up from a legal supporting wall on the floor below.
                for (int x = 0; x < w; x++)
                {
                    for (int y = 0; y < h; y++)
                    {
                        if (l == 0)
                        {
                            ref DesignCell c = ref grid[x, y, l];
                            c.Visited = true;
                            c.Support = true;
                            c.FloorSupport = true;
                            c.RoofSupport = true;
                        }
                        else
                        {
                            ref DesignCell below = ref grid[x, y, l - 1];

                            if (DirectSup(below.Object) != 0 && below.ObjectLegal != 0)
                            {
                                Spread(x, y, l);
                            }
                        }
                    }
                }

                // Flow floor/roof support along runs until nothing new is reached.
                bool changed;

                do
                {
                    changed = false;

                    for (int x = 0; x < w; x++)
                    {
                        for (int y = 0; y < h; y++)
                        {
                            ref DesignCell c = ref grid[x, y, l];

                            if (l == 0)
                            {
                                c.Visited = true;
                                c.Support = true;
                                c.FloorSupport = true;
                                c.RoofSupport = true;
                            }
                            else if (!c.Visited)
                            {
                                if ((!c.FloorSupport && !c.Support) || c.Floor == 0)
                                {
                                    if (c.RoofSupport && c.Roof != 0)
                                    {
                                        changed |= RoofRun(x, y, l);
                                        c.Visited = true;
                                    }
                                }
                                else
                                {
                                    changed |= FloorRun(x, y, l);

                                    if (c.Roof != 0)
                                    {
                                        changed |= RoofRun(x, y, l);
                                    }

                                    c.Visited = true;
                                }
                            }
                        }
                    }
                }
                while (changed);

                // Floor legal: a floor (not on the plot edge) backed by support.
                for (int x = 1; x < w; x++)
                {
                    for (int y = 1; y < h; y++)
                    {
                        ref DesignCell c = ref grid[x, y, l];

                        if (c.Floor == 0)
                        {
                            continue;
                        }

                        if (l == levels - 1 && c.Floor < tiles.Length)
                        {
                            ref StaticTiles td = ref tiles[c.Floor];

                            if (td.Height >= 2 && (td.Flags & TileFlag.Surface) != 0)
                            {
                                continue;
                            }
                        }

                        if (l == 0 || c.Support || c.FloorSupport)
                        {
                            c.FloorLegal = true;
                        }
                    }
                }

                // Roof legal.
                for (int x = 0; x < w; x++)
                {
                    for (int y = 0; y < h; y++)
                    {
                        ref DesignCell c = ref grid[x, y, l];

                        if (c.Roof != 0 && (l == 0 || c.Support || c.RoofSupport || c.FloorLegal))
                        {
                            c.RoofLegal = true;
                        }
                    }
                }

                // Object/wall legal: braced by support, an underlying floor, or a can-go
                // neighbour floor.
                for (int x = 0; x < w; x++)
                {
                    for (int y = 0; y < h; y++)
                    {
                        if (!EdgeGuard(x, y, l))
                        {
                            continue;
                        }

                        ref DesignCell c = ref grid[x, y, l];
                        CustomHousePlaceInfo objectInfo = getPlaceInfo(c.Object);

                        if (objectInfo == null)
                        {
                            // Keep the ground-story fallback when suppinfo.txt lacks this wall.
                            if (l == 0)
                            {
                                c.ObjectLegal = 1;
                            }

                            continue;
                        }

                        if (objectInfo.Bottom == 0)
                        {
                            continue;
                        }

                        bool ok = c.Support || c.FloorLegal
                            || (objectInfo.CanGoN != 0 && InGrid(x, y + 1) && grid[x, y + 1, l].FloorLegal)
                            || (objectInfo.CanGoW != 0 && InGrid(x + 1, y) && grid[x + 1, y, l].FloorLegal)
                            || (objectInfo.CanGoNWS != 0 && InGrid(x + 1, y + 1) && grid[x + 1, y + 1, l].FloorLegal);

                        if (ok)
                        {
                            c.ObjectLegal = 1;
                        }
                    }
                }

                // Object/wall legal by adjacency to an already-legal lower-rank neighbour.
                for (int x = 0; x < w; x++)
                {
                    for (int y = 0; y < h; y++)
                    {
                        if (!EdgeGuard(x, y, l))
                        {
                            continue;
                        }

                        ref DesignCell c = ref grid[x, y, l];

                        if (c.Object == 0 || c.ObjectLegal != 0)
                        {
                            continue;
                        }

                        const byte rank = 2;

                        for (int d = 0; d < 4; d++)
                        {
                            int nx = x + dx[d];
                            int ny = y + dy[d];

                            if (!InGrid(nx, ny))
                            {
                                continue;
                            }

                            DesignCell n = grid[nx, ny, l];

                            if (n.ObjectLegal != 0 && n.ObjectLegal < rank && AdjPair(c.Object, n.Object, dx[d], dy[d]))
                            {
                                c.ObjectLegal = rank;
                                break;
                            }
                        }
                    }
                }
            }

            // Write the settled legality back onto each piece.
            foreach (Multi mm in components)
            {
                if (!mm.IsCustom || mm.IsDestroyed || (mm.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_PREVIEW) != 0)
                {
                    continue;
                }

                mm.State &= ~(CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_VALIDATED_PLACE | CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_INCORRECT_PLACE);
                mm.State |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_VALIDATED_PLACE;

                if ((mm.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_GENERIC_INTERNAL) != 0)
                {
                    continue;
                }

                int gx = mm.X - ox;
                int gy = mm.Y - oy;

                if (!InGrid(gx, gy))
                {
                    continue;
                }

                int l = DesignLevel(mm.Z - baseZ, (mm.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_ROOF) != 0);

                if (l >= levels)
                {
                    continue;
                }

                ref DesignCell cell = ref grid[gx, gy, l];

                bool legal = SlotOf(mm) switch
                {
                    0 => cell.FloorLegal,
                    2 => cell.RoofLegal,
                    _ => cell.ObjectLegal != 0,
                };

                if (!legal)
                {
                    mm.State |= CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_INCORRECT_PLACE;
                }
            }
        }

        /// <summary>
        /// Refreshes design legality and reports the first advisory support warning, if any.
        /// </summary>
        /// <param name="message">Warning or blocking error to display; null when the design is clean.</param>
        /// <returns>False when missing house data or invalid plot dimensions block the commit.</returns>
        public bool CanRequestCommit(out string message)
        {
            Item foundationItem = _world.Items.Get(Serial);

            if (foundationItem == null || !_world.HouseManager.TryGetHouse(Serial, out House house))
            {
                message = TazLang.Get("house_customization_data_unavailable", "House data is unavailable. Synchronize the design and try again.");
                return false;
            }

            Rectangle plot = GetPlot(_bounds);

            if (plot.Width < 2 || plot.Width > 32 || plot.Height < 2 || plot.Height > 32 || FloorCount < 1 || FloorCount > 4)
            {
                InitializeHouse();
                plot = GetPlot(_bounds);
            }

            if (plot.Width < 2 || plot.Width > 32 || plot.Height < 2 || plot.Height > 32 || FloorCount < 1 || FloorCount > 4)
            {
                message = TazLang.Get("house_customization_invalid_plot", "Invalid plot dimensions. Synchronize the design and try again.");
                return false;
            }

            GenerateFloorPlace();

            message = GetSupportWarning(house.Components, plot, foundationItem.Z, static item =>
            {
                int label = (item.Graphic < 0x4000 ? 1020000 : 1078872) + item.Graphic;
                return Client.Game.UO.FileManager.Clilocs.GetString(label, item.Name ?? string.Empty);
            });

            return true;
        }

        /// <summary>
        /// Builds the advisory warning naming the first piece flagged as unsupported.
        /// </summary>
        /// <param name="components">House components to inspect.</param>
        /// <param name="plot">Buildable plot used to convert coordinates to one-based tile positions.</param>
        /// <param name="foundationZ">Foundation item Z, used to derive the story number.</param>
        /// <param name="getTileName">Resolves a piece's display name.</param>
        /// <returns>The warning text, or null when no piece is flagged.</returns>
        internal static string GetSupportWarning(IEnumerable<Multi> components, Rectangle plot, int foundationZ,
            Func<Multi, string> getTileName)
        {
            // The server owns the working design. Local support checks are advisory.
            foreach (Multi item in components)
            {
                if (!item.IsCustom || item.IsDestroyed ||
                    (item.State & (CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_GENERIC_INTERNAL |
                                   CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_PREVIEW)) != 0 ||
                    (item.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_INCORRECT_PLACE) == 0)
                {
                    continue;
                }

                int story = 1 + DesignLevel(item.Z - foundationZ - 7, (item.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_ROOF) != 0);
                string name = getTileName(item);
                string tile = string.IsNullOrWhiteSpace(name)
                    ? $"0x{item.Graphic:X4}"
                    : $"{StringHelper.GetPluralAdjustedString(name.Trim())} (0x{item.Graphic:X4})";

                return TazLang.GetEx(
                    "house_customization_support_warning",
                    "Check support for {3} on story {0}, tile ({1}, {2}) from the northwest corner. Requesting server confirmation.",
                    new[]
                    {
                        story.ToString(),
                        (item.X - plot.X + 1).ToString(),
                        (item.Y - plot.Y + 1).ToString(),
                        tile
                    }
                );
            }

            return null;
        }

        /// <summary>
        /// Returns whether a perimeter guide tile should be drawn for the active wall selection.
        /// </summary>
        /// <param name="tile">The generated perimeter guide tile.</param>
        /// <returns>True when the guide sits on the active story and an edge the selected wall can use.</returns>
        internal bool ShowPerimeterGuide(Multi tile) =>
            SelectedGraphic != 0 && State == CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL &&
            tile.Z == MinHouseZ + (CurrentFloor - 1) * FLOOR_HEIGHT &&
            AllowsEdge(_selectedInfo, tile.X == _bounds.X, tile.Y == _bounds.Y);

        /// <summary>
        /// Returns whether a wall graphic may sit on the given plot edges.
        /// </summary>
        /// <param name="info">Support info for the selected wall, or null when unrestricted.</param>
        /// <param name="west">Whether the cell is on the west edge.</param>
        /// <param name="north">Whether the cell is on the north edge.</param>
        /// <returns>True when the wall can be placed on those edges.</returns>
        internal static bool AllowsEdge(CustomHousePlaceInfo info, bool west, bool north) =>
            info == null || ((!west || info.CanGoW != 0) && (!north || info.CanGoN != 0) &&
                             (!west || !north || info.CanGoNWS != 0));

        private void ParseFile<T>(List<T> list, string path) where T : CustomHouseObject, new()
        {
            var file = new FileInfo(path);

            if (!file.Exists)
            {
                return;
            }

            using (StreamReader reader = File.OpenText(file.FullName))
            {
                while (!reader.EndOfStream)
                {
                    string line = reader.ReadLine();

                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    var item = new T();

                    if (item.Parse(line))
                    {
                        if (item.FeatureMask == 0 || ((int)_world.ClientLockedFeatures.Flags & item.FeatureMask) != 0)
                        {
                            list.Add(item);
                        }
                    }
                }
            }
        }

        private void ParseFileWithCategory<T, U>(List<U> list, string path) where T : CustomHouseObject, new() where U : CustomHouseObjectCategory<T>, new()
        {
            var file = new FileInfo(path);

            if (!file.Exists)
            {
                return;
            }

            using (StreamReader reader = File.OpenText(file.FullName))
            {
                while (!reader.EndOfStream)
                {
                    string line = reader.ReadLine();

                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    var item = new T();

                    if (item.Parse(line))
                    {
                        if (item.FeatureMask != 0 && ((int)_world.ClientLockedFeatures.Flags & item.FeatureMask) == 0)
                        {
                            continue;
                        }

                        bool found = false;

                        foreach (U c in list)
                        {
                            if (c.Index == item.Category)
                            {
                                c.Items.Add(item);
                                found = true;

                                break;
                            }
                        }


                        if (!found)
                        {
                            var c = new U
                            {
                                Index = item.Category
                            };

                            c.Items.Add(item);
                            list.Add(c);
                        }
                    }
                }
            }
        }


        private (int, int) SeekWall(ushort graphic) =>
            SeekCachedWithCategory<CustomHouseWall, CustomHouseWallCategory>(_wallLookup, Walls, graphic);

        private (int, int) SeekFloor(ushort graphic) =>
            SeekCached(_floorLookup, Floors, graphic);

        private (int, int) SeekDoor(ushort graphic) =>
            SeekCached(_doorLookup, Doors, graphic);

        private (int, int) SeekMisc(ushort graphic) =>
            SeekCachedWithCategory<CustomHouseMisc, CustomHouseMiscCategory>(_miscLookup, Miscs, graphic);

        private (int, int) SeekStair(ushort graphic) =>
            SeekCached(_stairLookup, Stairs, graphic);

        private (int, int) SeekTeleport(ushort graphic) =>
            SeekCached(_teleportLookup, Teleports, graphic);

        private (int, int) SeekRoof(ushort graphic) =>
            SeekCachedWithCategory<CustomHouseRoof, CustomHouseRoofCategory>(_roofLookup, Roofs, graphic);

        private (int, int) SeekPlaceInfo(ushort graphic) =>
            SeekCached(_placeInfoLookup, ObjectsInfo, graphic);

        /// <summary>
        /// Memoizes a flat-table seek (including misses) so repeated per-component classification stays O(1).
        /// </summary>
        private static (int, int) SeekCached<T>(Dictionary<ushort, (int, int)> cache, List<T> list, ushort graphic) where T : CustomHouseObject
        {
            if (cache.TryGetValue(graphic, out (int, int) result))
                return result;

            result = SeekGraphicInCustomHouseObjectList(list, graphic);
            cache[graphic] = result;

            return result;
        }

        /// <summary>
        /// Memoizes a categorized-table seek (including misses) so repeated per-component classification stays O(1).
        /// </summary>
        private static (int, int) SeekCachedWithCategory<T, U>(Dictionary<ushort, (int, int)> cache, List<U> list, ushort graphic) where T : CustomHouseObject where U : CustomHouseObjectCategory<T>
        {
            if (cache.TryGetValue(graphic, out (int, int) result))
                return result;

            result = SeekGraphicInCustomHouseObjectListWithCategory<T, U>(list, graphic);
            cache[graphic] = result;

            return result;
        }

        /// <summary>
        /// Seeks a graphic in a list of custom house object categories.
        /// </summary>
        /// <typeparam name="T">The type of custom house object.</typeparam>
        /// <typeparam name="U">The type of custom house object category.</typeparam>
        /// <param name="list">The list of categories to search.</param>
        /// <param name="graphic">The graphic to search for.</param>
        /// <returns>A tuple containing the category index and item index if found; otherwise, (-1, -1).</returns>
        private static (int, int) SeekGraphicInCustomHouseObjectListWithCategory<T, U>(List<U> list, ushort graphic) where T : CustomHouseObject where U : CustomHouseObjectCategory<T>
        {
            for (int i = 0; i < list.Count; i++)
            {
                U c = list[i];

                for (int j = 0; j < c.Items.Count; j++)
                {
                    int contains = c.Items[j].Contains(graphic);

                    if (contains != -1)
                    {
                        return (i, j);
                    }
                }
            }

            return (-1, -1);
        }

        /// <summary>
        /// Seeks a graphic in a list of custom house objects.
        /// </summary>
        /// <typeparam name="T">The type of custom house object.</typeparam>
        /// <param name="list">The list of objects to search.</param>
        /// <param name="graphic">The graphic to search for.</param>
        /// <returns>A tuple containing the object index and internal index if found; otherwise, (-1, -1).</returns>
        private static (int, int) SeekGraphicInCustomHouseObjectList<T>(List<T> list, ushort graphic) where T : CustomHouseObject
        {
            for (int i = 0; i < list.Count; i++)
            {
                int contains = list[i].Contains(graphic);

                if (contains != -1)
                {
                    return (i, contains);
                }
            }

            return (-1, -1);
        }
    }

    public enum CUSTOM_HOUSE_GUMP_STATE
    {
        CHGS_WALL = 0,
        CHGS_DOOR,
        CHGS_FLOOR,
        CHGS_STAIR,
        CHGS_ROOF,
        CHGS_MISC,
        CHGS_MENU,
        CHGS_FIXTURE
    }

    public enum CUSTOM_HOUSE_FLOOR_VISION_STATE
    {
        CHGVS_NORMAL = 0,
        CHGVS_TRANSPARENT_CONTENT,
        CHGVS_HIDE_CONTENT,
        CHGVS_TRANSPARENT_FLOOR,
        CHGVS_HIDE_FLOOR,
        CHGVS_TRANSLUCENT_FLOOR,
        CHGVS_HIDE_ALL
    }

    public enum CUSTOM_HOUSE_BUILD_TYPE
    {
        CHBT_NORMAL = 0,
        CHBT_ROOF,
        CHBT_FLOOR,
        CHBT_STAIR
    }

    [Flags]
    public enum CUSTOM_HOUSE_MULTI_OBJECT_FLAGS
    {
        CHMOF_GENERIC_INTERNAL = 0x01,
        CHMOF_FLOOR = 0x02,
        CHMOF_STAIR = 0x04,
        CHMOF_ROOF = 0x08,
        CHMOF_FIXTURE = 0x10,
        CHMOF_TRANSPARENT = 0x20,
        CHMOF_IGNORE_IN_RENDER = 0x40,
        CHMOF_VALIDATED_PLACE = 0x80,
        CHMOF_INCORRECT_PLACE = 0x100,

        CHMOF_DONT_REMOVE = 0x200,
        CHMOF_PREVIEW = 0x400,
        CHMOF_PERIMETER = 0x800
    }
}
