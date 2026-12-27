// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using ClassicUO.IO.Audio;
using ClassicUO.Game.Data;
using ClassicUO.Game.Effects;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Map;
using ClassicUO.Game.UI.Gumps;
using Microsoft.Xna.Framework;
using MathHelper = ClassicUO.Utility.MathHelper;
using ClassicUO.Configuration;
using ClassicUO.Game.Scenes;
using ClassicUO.Utility.Logging;
using ClassicUO.Assets;
using ClassicUO.Game.UI;
using ClassicUO.Network;

namespace ClassicUO.Game
{
    public sealed class World
    {
        public static World Instance { get; private set; }
        public static HashSet<EnhancedPacketDisabledFeaturesEnum> DisabledFeatures = new();
        private readonly EffectManager _effectManager;
        private readonly List<uint> _toRemove = new List<uint>();
        private uint _timeToDelete;

        public World()
        {
            Instance = this;
            WMapManager = new WorldMapEntityManager(this);
            CorpseManager = new CorpseManager(this);
            Party = new PartyManager(this);
            HouseManager = new HouseManager(this);
            WorldTextManager = new WorldTextManager(this);
            _effectManager = new EffectManager(this);
            MessageManager = new MessageManager(this);
            ContainerManager = new ContainerManager(this);
            IgnoreManager = new IgnoreManager(this);
            SkillsGroupManager = new SkillsGroupManager(this);
            ChatManager = new ChatManager(this);
            AuraManager = new AuraManager(this);
            TargetManager = new TargetManager(this);
            DelayedObjectClickManager = new DelayedObjectClickManager(this);
            BoatMovingManager = new BoatMovingManager(this);
            NameOverHeadManager = new NameOverHeadManager(this);
            Macros = new MacroManager(this);
            CommandManager = new CommandManager(this);
            Weather = new Weather(this);
            RippleEffect = new RippleEffect(this);
            SplashEffect = new SplashEffect();
            InfoBars = new InfoBarManager(this);
            DurabilityManager = new DurabilityManager(this);
            OPL = new ObjectPropertiesListManager(this);
            CoolDownBarManager = new CoolDownBarManager(this);

            ProfileManager.CurrentProfileChanged += OnCurrentProfileChanged;
            ApplyWeatherFromProfile();
        }

        private void OnCurrentProfileChanged(object sender, EventArgs e) => ApplyWeatherFromProfile();

        private void ApplyWeatherFromProfile()
        {
            bool wantsEnhanced = ProfileManager.CurrentProfile?.EnableEnhancedWeather == true;
            bool hasEnhanced = Weather is EnhancedWeather;

            if (wantsEnhanced != hasEnhanced)
            {
                SwitchWeather(wantsEnhanced);
            }
        }

        public Point RangeSize;

        public PlayerMobile Player
        {
            get;
            private set
            {
                field = value;
                UIManager.InGame = Map != null && field != null;
            }
        }

        public HouseCustomizationManager CustomHouseManager;

        public WorldMapEntityManager WMapManager { get; }

        public ActiveSpellIconsManager ActiveSpellIcons = new ActiveSpellIconsManager();

        public uint LastObject, ObjectToRemove;

        public ObjectPropertiesListManager OPL { get; }
        public DurabilityManager DurabilityManager { get; }

        public CorpseManager CorpseManager { get; }

        public PartyManager Party { get; }

        public HouseManager HouseManager { get; }

        public MessageManager MessageManager { get; }

        public ContainerManager ContainerManager { get; }

        public IgnoreManager IgnoreManager { get; }

        public SkillsGroupManager SkillsGroupManager { get; }

        public ChatManager ChatManager { get; }

        public AuraManager AuraManager { get; }

        public TargetManager TargetManager { get; }

        public DelayedObjectClickManager DelayedObjectClickManager { get; }

        public BoatMovingManager BoatMovingManager { get; }

        public NameOverHeadManager NameOverHeadManager { get; }

        public MacroManager Macros { get; }

        public CommandManager CommandManager { get; }

        public WeatherBase Weather { get; private set; }

        internal RippleEffect RippleEffect { get; }

        internal SplashEffect SplashEffect { get; }

        public void SwitchWeather(bool enhanced)
        {
            Weather?.Reset();
            RippleEffect?.Reset();
            SplashEffect?.Reset();
            Weather = enhanced ? new EnhancedWeather(this) : new Weather(this);
        }

        public InfoBarManager InfoBars { get; }

        public Dictionary<uint, Item> Items { get; } = new Dictionary<uint, Item>();

        public Dictionary<uint, Mobile> Mobiles { get; } = new Dictionary<uint, Mobile>();

        // Pre-grows the item dictionary in large steps once a spawn burst is detected, reducing repeated rehashes.
        private const int ITEM_BURST_GROW_THRESHOLD = 128;
        private const int ITEM_BURST_GROW_STEP = 2048;
        private int _itemsCreatedSinceLastGrow;

        // Separate collection for corpses to optimize iteration in TryOpenCorpses
        private readonly HashSet<Item> _corpses = new HashSet<Item>();
        private readonly object _corpsesLock = new object();

        public Map.Map Map
        {
            get;
            private set
            {
                field = value;
                UIManager.InGame = Player != null && field != null;
            }
        }

        public byte ClientViewRange { get; set; } = Constants.MAX_VIEW_RANGE;

        public bool SkillsRequested { get; set; }

        public Season Season { get; private set; } = Season.Summer;
        public Season OldSeason { get; set; } = Season.Summer;
        public Season RealSeason { get; set; } = Season.Summer;

        public int OldMusicIndex { get; set; }

        public WorldTextManager WorldTextManager { get; }

        public JournalManager Journal { get; } = new JournalManager();

        public CoolDownBarManager CoolDownBarManager { get; }


        // The map the server last asked for. Login sends it before the dynamic map definitions, so a map
        // past MAPS_COUNT is first built as map 0 and only switched to once its files are loaded.
        private int _requestedMapIndex = -1;

        /// <summary>Whether the current map only stands in for the requested one, so it should not be drawn.</summary>
        public bool IsAwaitingRequestedMap => InGame && Map.Index != _requestedMapIndex;

        /// <summary>Whether the requested map's files are now loaded, so <see cref="ReloadCurrentMap" /> will switch to it.</summary>
        public bool HasLoadableRequestedMap =>
            IsAwaitingRequestedMap && Client.Game.UO.FileManager.Maps.GetMapFile(_requestedMapIndex) != null;

        public int MapIndex
        {
            get => Map?.Index ?? -1;
            set
            {
                // The server can repeat the map change at login. On a stand-in, rebuilding it would drop
                // every entity received since, and the server does not send them again.
                if (Map != null && value == _requestedMapIndex)
                    return;

                _requestedMapIndex = value;

                if (MapIndex == value)
                    return;

                int? prevIdx = Map?.Index;
                SwitchMap(value, true);

                // Against what was actually built, not against the requested index. The server sends
                // a map change as a single byte, so anything from MAPS_COUNT up is a value no early
                // return catches but SwitchMap clamps to 0 - which on map 0 is a rebuild that did not
                // change map and must not be announced as one.
                int? newIdx = Map?.Index;

                if (newIdx != prevIdx)
                    EventSink.InvokeOnMapChanged(prevIdx, newIdx);
            }
        }

        /// <summary>
        /// Rebuilds the current map in place, for when its files changed under the client - map
        /// patches arriving during login. Drops the world's entities like any map change, and leaves
        /// the player unlinked from the rebuilt chunks until the next movement update places it.
        /// <para>
        /// Raises no <see cref="EventSink.OnMapChanged" />: the player is on the same map before and
        /// after. For a rebuild that migrates the existing entities across instead of dropping them,
        /// see <see cref="ReloadCurrentMap" />.
        /// </para>
        /// </summary>
        public void ReloadPatchedMap()
        {
            if (MapIndex < 0)
                return;

            SwitchMap(MapIndex, false);
        }

        /// <summary>
        /// Tears down the current map and builds <paramref name="index" /> in its place. Raises
        /// nothing - whether that counts as a map change is the caller's to say, which is the whole
        /// reason this is not the <see cref="MapIndex" /> setter.
        /// </summary>
        /// <param name="index">Map to build, or negative to tear the current one down and build
        /// nothing in its place. An index past the last map is clamped: the server sends it as a
        /// single byte, and an out-of-range one would throw when the map is constructed.</param>
        /// <param name="carryPlayer">Whether to re-link the player onto the rebuilt map and drop its
        /// queued steps. Off leaves it unlinked until the next movement update.</param>
        private void SwitchMap(int index, bool carryPlayer)
        {
            InternalMapChangeClear(true);

            // Teardown, not a switch - and deliberately ahead of the cursor and web-server work
            // below, neither of which has a map to describe.
            if (index < 0)
            {
                Map?.Destroy();
                Map = null;

                return;
            }

            if (index >= MapLoader.MAPS_COUNT)
                index = 0;

            if (carryPlayer && Map != null)
            {
                Map.Destroy();

                ushort x = Player.X;
                ushort y = Player.Y;
                sbyte z = Player.Z;

                Map = null;
                BuildMap(index);

                Player.SetInWorldTile(x, y, z);
                Player.ClearSteps();
            }
            else
            {
                Map?.Destroy();
                Map = null;

                BuildMap(index);
            }

            // force cursor update when switching map
            if (Client.Game.UO.GameCursor != null)
                Client.Game.UO.GameCursor.Graphic = 0xFFFF;

            // Notify web server of map change
            if (MapWebServerManager.Instance.IsRunning)
            {
                Log.Info($"Map changed to {index}, notifying web server");
                MapWebServerManager.Instance.RegenerateMapPng();
            }
        }

        /// <summary>Loads a map's files and builds it into <see cref="Map" />.</summary>
        /// <param name="index">Map to build. Must already be in range.</param>
        private void BuildMap(int index)
        {
            bool unlockFel = ClientFeatures.Flags.HasFlag(CharacterListFlags.CLF_UNLOCK_FELUCCA_AREAS);
            Client.Game.UO.FileManager.Maps.LoadMap(index, unlockFel);
            Map = new Map.Map(this, index);
        }

        public bool InGame => Player != null && Map != null;

        /// <summary>
        /// Rebuilds the current map, keeping its entities, after the map definitions changed. Switches to the
        /// requested map instead when <see cref="HasLoadableRequestedMap" /> is set.
        /// </summary>
        public void ReloadCurrentMap()
        {
            if (Map == null)
                return;

            int previousIndex = Map.Index;
            int index = HasLoadableRequestedMap ? _requestedMapIndex : previousIndex;

            if (index < 0 || index >= MapLoader.MAPS_COUNT)
                index = 0;

            ushort x = Player.X;
            ushort y = Player.Y;
            sbyte z = Player.Z;

            UnlinkEntitiesFromMap();

            Map.Destroy();
            Map = null;

            Client.Game.UO.FileManager.Maps.LoadMap(index, ClientFeatures.Flags.HasFlag(CharacterListFlags.CLF_UNLOCK_FELUCCA_AREAS));
            Map = new Map.Map(this, index);

            Player.SetInWorldTile(x, y, z);
            Player.ClearSteps();

            RelinkEntitiesToMap();

            if (Client.Game.UO.GameCursor != null)
            {
                Client.Game.UO.GameCursor.Graphic = 0xFFFF;
            }

            if (index != previousIndex)
            {
                EventSink.InvokeOnMapChanged(previousIndex, index);

                if (MapWebServerManager.Instance.IsRunning)
                    MapWebServerManager.Instance.RegenerateMapPng();
            }
        }

        public IsometricLight Light { get; } = new IsometricLight
        {
            Overall = 0,
            Personal = 0,
            RealOverall = 0,
            RealPersonal = 0
        };

        public LockedFeatures ClientLockedFeatures { get; } = new LockedFeatures();

        public ClientFeatures ClientFeatures { get; } = new ClientFeatures();

        public string ServerName { get; set; } = "_";

        /// <summary>
        /// Adds a corpse to the corpse collection for faster iteration.
        /// Thread-safe.
        /// </summary>
        public void AddCorpse(Item item)
        {
            if (item != null && !item.IsDestroyed)
            {
                lock (_corpsesLock)
                {
                    _corpses.Add(item);
                }

                // Reapply the looted hue if this corpse was previously looted and hued.
                AutoLootManager.ApplyLootedHueIfNeeded(item);
            }
        }

        /// <summary>
        /// Removes a corpse from the corpse collection.
        /// Thread-safe.
        /// </summary>
        public void RemoveCorpse(Item item)
        {
            if (item != null)
            {
                lock (_corpsesLock)
                {
                    _corpses.Remove(item);
                }
            }
        }

        /// <summary>
        /// Gets a snapshot of corpses for iteration.
        /// Thread-safe.
        /// </summary>
        public Item[] GetCorpseSnapshot()
        {
            lock (_corpsesLock)
            {
                return _corpses.ToArray();
            }
        }

        public void CreatePlayer(uint serial)
        {
            if (ProfileManager.CurrentProfile == null)
            {
                string lastChar = LastCharacterManager.GetLastCharacter(LoginScene.Account, ServerName);
                ProfileManager.Load(ServerName, LoginScene.Account, lastChar, serial);
            }

            if (Player != null)
            {
                Clear();
            }

            Player = new PlayerMobile(this, serial);
            Mobiles.Add(Player);
            EventSink.InvokeOnPlayerCreated();
            Log.Trace($"Player [0x{serial:X8}] created");
        }

        public void ChangeSeason(Season season, int music = -1)
        {
            Season = season;

            try
            {
                foreach (Chunk chunk in Map.GetUsedChunks())
                {
                    for (int x = 0; x < 8; x++)
                    {
                        for (int y = 0; y < 8; y++)
                        {
                            for (GameObject obj = chunk?.GetHeadObject(x, y); obj != null; obj = obj.TNext)
                            {
                                obj.UpdateGraphicBySeason();
                            }
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Log.Error("Failed to change season: " + e);
            }

            if (music == -1)
                return;

            UOMusic currentMusic = Client.Game.Audio.GetCurrentMusic();
            if (currentMusic == null || currentMusic.Index == Client.Game.Audio.LoginMusicIndex)
            {
                Client.Game.Audio.PlayMusic(music, false);
            }
        }


        /*[MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool CheckToRemove(Entity obj, int distance)
        {
            if (Player == null || obj.Serial == Player.Serial)
                return false;

            return Math.Max(Math.Abs(obj.X - RangeSize.X), Math.Abs(obj.Y - RangeSize.Y)) > distance;
        }
        */

        /// <summary>Cancel the deferred removal of <paramref name="serial"/> once the server places it again.</summary>
        /// <param name="serial">Item serial the server has confirmed at a new location.</param>
        public void ClearObjectToRemove(uint serial)
        {
            if (ObjectToRemove == serial)
                ObjectToRemove = 0;
        }

        public void Update()
        {
            // Process asynchronously loaded map chunks once per frame
            // instead of on every GetChunk call for better performance
            Map?.ProcessLoadedChunks();

            if (Player != null)
            {
                if (SerialHelper.IsValid(ObjectToRemove))
                {
                    Item rem = Items.Get(ObjectToRemove);
                    ObjectToRemove = 0;

                    if (rem != null)
                    {
                        Entity container = Get(rem.Container);

                        RemoveItem(rem, true);

                        if (rem.Layer == Layer.OneHanded || rem.Layer == Layer.TwoHanded)
                        {
                            Player.UpdateAbilities();
                        }

                        if (container != null)
                        {
                            if (SerialHelper.IsMobile(container.Serial))
                            {
                                UIManager.GetGump<PaperDollGump>(container.Serial)?.RequestUpdateContents();
                                UIManager.GetGump<ModernPaperdoll>(container.Serial)?.RequestUpdateContents();
                            }
                            else if (SerialHelper.IsItem(container.Serial))
                            {
                                UIManager.GetGump<ContainerGump>(container.Serial)?.RequestUpdateContents();
                                #region GridContainer
                                UIManager.GetGump<GridContainer>(container.Serial)?.RequestUpdateContents();
                                #endregion

                                if (container.Graphic == 0x2006)
                                {
                                    UIManager.GetGump<GridLootGump>(container)?.RequestUpdateContents();
                                    UIManager.GetGump<NearbyLootGump>(container)?.RequestUpdateContents();
                                }
                            }
                        }
                    }
                }

                bool do_delete = _timeToDelete < Time.Ticks;

                if (do_delete)
                {
                    _timeToDelete = Time.Ticks + 50;
                }

                foreach (Mobile mob in Mobiles.Values)
                {
                    mob.Update();

                    if (do_delete && mob.Distance > ClientViewRange /*CheckToRemove(mob, ClientViewRange)*/)
                    {
                        RemoveMobile(mob);
                    }

                    if (mob.IsDestroyed)
                    {
                        _toRemove.Add(mob.Serial);
                    }
                    else
                    {
                        if (mob.NotorietyFlag == NotorietyFlag.Ally)
                        {
                            WMapManager.AddOrUpdate
                            (
                                mob.Serial,
                                mob.X,
                                mob.Y,
                                MathHelper.PercentageOf(mob.Hits, mob.HitsMax),
                                MapIndex,
                                true,
                                mob.Name
                            );
                        }
                        else if (Party.Leader != 0 && Party.Contains(mob))
                        {
                            WMapManager.AddOrUpdate
                            (
                                mob.Serial,
                                mob.X,
                                mob.Y,
                                MathHelper.PercentageOf(mob.Hits, mob.HitsMax),
                                MapIndex,
                                false,
                                mob.Name
                            );
                        }
                    }
                }

                if (_toRemove.Count != 0)
                {
                    for (int i = 0; i < _toRemove.Count; i++)
                    {
                        Mobiles.Remove(_toRemove[i]);
                    }

                    _toRemove.Clear();
                }

                foreach (Item item in Items.Values)
                {
                    item.Update();

                    if (do_delete && item.OnGround && item.Distance > ClientViewRange /*CheckToRemove(item, ClientViewRange)*/)
                    {
                        if (item.IsMulti)
                        {
                            if (HouseManager.TryToRemove(item, ClientViewRange))
                            {
                                RemoveItem(item);
                            }
                        }
                        else
                        {
                            RemoveItem(item);
                        }
                    }

                    if (item.IsDestroyed)
                    {
                        _toRemove.Add(item.Serial);
                    }
                }

                if (_toRemove.Count != 0)
                {
                    for (int i = 0; i < _toRemove.Count; i++)
                    {
                        Items.Remove(_toRemove[i]);
                    }

                    _toRemove.Clear();
                }

                _effectManager.Update();
                WorldTextManager.Update();
                WMapManager.RemoveUnupdatedWEntity();
            }
        }

        public bool Contains(uint serial)
        {
            if (SerialHelper.IsItem(serial))
            {
                return Items.Contains(serial);
            }

            return SerialHelper.IsMobile(serial) && Mobiles.Contains(serial);
        }

        public GameObject GetStaticOrMulti(ushort graphic, ushort x, ushort y, sbyte z)
        {
            if (Map is null)
            {
                Log.Error("World.GetStaticOrMulti called without a valid map.");
                return null;
            }

            if (Map.GetTile(x, y) is not Land land)
            {
                return null;
            }

            GameObject i = land.TNext;
            while (i is not null)
            {
                if (i is Static s)
                {
                    if (s.Graphic == graphic && s.X == x && s.Y == y && s.Z == z)
                        return s;
                }
                else if (i is Multi m)
                {
                    if (m.Graphic == graphic && m.X == x && m.Y == y && m.Z == z)
                        return m;
                }

                i = i.TNext;
            }

            return null;
        }

        public Entity Get(uint serial)
        {
            Entity ent;

            if (SerialHelper.IsMobile(serial))
            {
                ent = Mobiles.Get(serial);

                if (ent == null)
                {
                    ent = Items.Get(serial);
                }
            }
            else
            {
                ent = Items.Get(serial);

                if (ent == null)
                {
                    ent = Mobiles.Get(serial);
                }
            }

            if (ent != null && ent.IsDestroyed)
            {
                ent = null;
            }

            return ent;
        }

        public Item GetOrCreateItem(uint serial) => GetOrCreateItem(serial, out _);

        public Item GetOrCreateItem(uint serial, out bool created)
        {
            // Single hash lookup instead of Get + Add; also pre-grows capacity during spawn bursts.
            ref Item slot = ref CollectionsMarshal.GetValueRefOrAddDefault(Items, serial, out bool exists);

            if (exists && !slot.IsDestroyed)
            {
                created = false;
                return slot;
            }

            created = true;
            slot = Item.Create(this, serial);
            OPL.AttachDetachedProperty(slot);

            if (++_itemsCreatedSinceLastGrow >= ITEM_BURST_GROW_THRESHOLD)
            {
                _itemsCreatedSinceLastGrow = 0;
                Items.EnsureCapacity(Items.Count + ITEM_BURST_GROW_STEP);
            }

            return slot;
        }

        public Mobile GetOrCreateMobile(uint serial) => GetOrCreateMobile(serial, out _);

        public Mobile GetOrCreateMobile(uint serial, out bool created)
        {
            ref Mobile slot = ref CollectionsMarshal.GetValueRefOrAddDefault(Mobiles, serial, out bool exists);

            if (exists && !slot.IsDestroyed)
            {
                created = false;
                return slot;
            }

            created = true;
            slot = Mobile.Create(this, serial);
            OPL.AttachDetachedProperty(slot);
            return slot;
        }

        public void RemoveItemFromContainer(uint serial)
        {
            Item it = Items.Get(serial);

            if (it != null)
            {
                RemoveItemFromContainer(it);
            }
        }

        public void RemoveItemFromContainer(Item obj)
        {
            uint containerSerial = obj.Container;

            // if entity is running the "dying" animation we have to reset container too.
            // SerialHelper.IsValid(containerSerial) is not ideal in this case
            if (containerSerial != 0xFFFF_FFFF)
            {
                if (SerialHelper.IsMobile(containerSerial))
                {
                    UIManager.GetGump<PaperDollGump>(containerSerial)?.RequestUpdateContents();
                    UIManager.GetGump<ModernPaperdoll>(containerSerial)?.RequestUpdateContents();
                }
                else if (SerialHelper.IsItem(containerSerial))
                {
                    UIManager.GetGump<ContainerGump>(containerSerial)?.RequestUpdateContents();
                    #region GridContainer
                    UIManager.GetGump<GridContainer>(containerSerial)?.RequestUpdateContents();
                    #endregion

                    UIManager.GetGump<NearbyLootGump>(containerSerial)?.RequestUpdateContents();
                }

                Entity container = Get(containerSerial);

                if (container != null)
                {
                    container.Remove(obj);
                }

                obj.Container = 0xFFFF_FFFF;
            }

            obj.Next = null;
            obj.Previous = null;
            obj.RemoveFromTile();
        }

        public bool RemoveItem(uint serial, bool forceRemove = false)
        {
            Item item = Items.Get(serial);

            if (item == null || item.IsDestroyed)
            {
                return false;
            }

            LinkedObject first = item.Items;
            RemoveItemFromContainer(item);

            while (first != null)
            {
                LinkedObject next = first.Next;

                RemoveItem(first as Item, forceRemove);

                first = next;
            }

            OPL.Remove(serial);
            DurabilityManager?.RemoveItem(serial);
            item.Destroy();

            if (forceRemove)
            {
                Items.Remove(serial);
            }

            return true;
        }

        public bool RemoveMobile(uint serial, bool forceRemove = false)
        {
            Mobile mobile = Mobiles.Get(serial);

            if (mobile == null || mobile.IsDestroyed)
            {
                HealthbarCollectorGump.MobileDestroyed(serial);
                return false;
            }

            LinkedObject first = mobile.Items;

            while (first != null)
            {
                LinkedObject next = first.Next;

                RemoveItem(first as Item, forceRemove);

                first = next;
            }

            OPL.Remove(serial);
            DurabilityManager?.RemoveMobile(serial);
            mobile.Destroy();

            if (forceRemove)
            {
                Mobiles.Remove(serial);
            }

            HealthbarCollectorGump.MobileDestroyed(serial);

            return true;
        }

        public void SpawnEffect
        (
            GraphicEffectType type,
            uint source,
            uint target,
            ushort graphic,
            ushort hue,
            ushort srcX,
            ushort srcY,
            sbyte srcZ,
            ushort targetX,
            ushort targetY,
            sbyte targetZ,
            byte speed,
            int duration,
            bool fixedDir,
            bool doesExplode,
            bool hasparticles,
            GraphicEffectBlendMode blendmode
        ) => _effectManager.CreateEffect
            (
                type,
                source,
                target,
                graphic,
                hue,
                srcX,
                srcY,
                srcZ,
                targetX,
                targetY,
                targetZ,
                speed,
                duration,
                fixedDir,
                doesExplode,
                hasparticles,
                blendmode
            );

        public uint FindNearest(ScanTypeObject scanType)
        {
            int distance = int.MaxValue;
            uint serial = 0;

            if (scanType == ScanTypeObject.Objects)
            {
                foreach (Item item in Items.Values)
                {
                    if (item.IsMulti || item.IsDestroyed || !item.OnGround)
                    {
                        continue;
                    }

                    if (item.Distance < distance)
                    {
                        distance = item.Distance;
                        serial = item.Serial;
                    }
                }
            }
            else
            {
                foreach (Mobile mobile in Mobiles.Values)
                {
                    if (mobile.IsDestroyed || mobile == Player)
                    {
                        continue;
                    }

                    switch (scanType)
                    {
                        case ScanTypeObject.Party:
                            if (!Party.Contains(mobile))
                            {
                                continue;
                            }
                            break;
                        case ScanTypeObject.Followers:
                            if (!(mobile.IsRenamable && mobile.NotorietyFlag != NotorietyFlag.Invulnerable && mobile.NotorietyFlag != NotorietyFlag.Enemy))
                            {
                                continue;
                            }
                            break;
                        case ScanTypeObject.Hostile:
                            if (mobile.NotorietyFlag == NotorietyFlag.Ally || mobile.NotorietyFlag == NotorietyFlag.Innocent || mobile.NotorietyFlag == NotorietyFlag.Invulnerable)
                            {
                                continue;
                            }
                            if (FriendsListManager.Instance.IsFriend(mobile.Serial))
                            {
                                continue;
                            }
                            break;
                        case ScanTypeObject.Friend:
                            if (!FriendsListManager.Instance.IsFriend(mobile.Serial))
                            {
                                continue;
                            }
                            break;
                        case ScanTypeObject.Objects:
                            /* This was handled separately above */
                            continue;
                    }

                    if (mobile.Distance < distance)
                    {
                        distance = mobile.Distance;
                        serial = mobile.Serial;
                    }
                }
            }

            return serial;
        }

        public uint FindNext(ScanTypeObject scanType, uint lastSerial, bool reverse)
        {
            bool found = false;

            if (scanType == ScanTypeObject.Objects)
            {
                IEnumerable<Item> items = reverse ? Items.Values.Reverse() : Items.Values;
                foreach (Item item in items)
                {
                    if (item.IsMulti || item.IsDestroyed || !item.OnGround)
                    {
                        continue;
                    }

                    if (lastSerial == 0)
                    {
                        return item.Serial;
                    }
                    else if (item.Serial == lastSerial)
                    {
                        found = true;
                    }
                    else if (found)
                    {
                        return item.Serial;
                    }
                }
            }
            else
            {
                IEnumerable<Mobile> mobiles = reverse ? Mobiles.Values.Reverse() : Mobiles.Values;
                foreach (Mobile mobile in mobiles)
                {
                    if (mobile.IsDestroyed || mobile == Player)
                    {
                        continue;
                    }

                    switch (scanType)
                    {
                        case ScanTypeObject.Party:
                            if (!Party.Contains(mobile))
                            {
                                continue;
                            }
                            break;
                        case ScanTypeObject.Followers:
                            if (!(mobile.IsRenamable && mobile.NotorietyFlag != NotorietyFlag.Invulnerable && mobile.NotorietyFlag != NotorietyFlag.Enemy))
                            {
                                continue;
                            }
                            break;
                        case ScanTypeObject.Hostile:
                            if (mobile.NotorietyFlag == NotorietyFlag.Ally || mobile.NotorietyFlag == NotorietyFlag.Innocent || mobile.NotorietyFlag == NotorietyFlag.Invulnerable)
                            {
                                continue;
                            }
                            if (FriendsListManager.Instance.IsFriend(mobile.Serial))
                            {
                                continue;
                            }
                            break;
                        case ScanTypeObject.Friend:
                            if (!FriendsListManager.Instance.IsFriend(mobile.Serial))
                            {
                                continue;
                            }
                            break;
                        case ScanTypeObject.Objects:
                            /* This was handled separately above */
                            continue;
                    }

                    if (lastSerial == 0)
                    {
                        return mobile.Serial;
                    }
                    else if (mobile.Serial == lastSerial)
                    {
                        found = true;
                    }
                    else if (found)
                    {
                        return mobile.Serial;
                    }
                }
            }

            if (lastSerial != 0)
            {
                /* If we get here, it means we didn't find anything but we started with a serial number. That means
                 * if we restart the search from the beginning it may find something again. */
                return FindNext(scanType, 0, reverse);
            }

            return 0;
        }


        public void Clear()
        {
            foreach (Mobile mobile in Mobiles.Values)
            {
                RemoveMobile(mobile);
            }

            foreach (Item item in Items.Values)
            {
                RemoveItem(item);
            }

            UIManager.GetGump<BaseHealthBarGump>(Player?.Serial)?.Dispose();

            ObjectToRemove = 0;
            ItemMoveManager.Instance.Reset();
            LastObject = 0;
            Items.Clear();
            Mobiles.Clear();
            lock (_corpsesLock)
            {
                _corpses.Clear();
            }
            Player?.Destroy();
            Player = null;
            Map?.Destroy();
            Map = null;
            Light.Overall = Light.RealOverall = 0;
            Light.Personal = Light.RealPersonal = 0;
            ClientLockedFeatures.SetFlags(0);
            Party?.Clear();
            TargetManager.LastAttack = 0;
            MessageManager.PromptData = default;
            _effectManager.Clear();
            _toRemove.Clear();
            CorpseManager.Clear();
            OPL.Clear();
            DurabilityManager?.Clear();
            WMapManager.Clear();
            HouseManager?.Clear();

            Season = Season.Summer;
            OldSeason = Season.Summer;

            Journal.Clear();
            WorldTextManager.Clear();
            ActiveSpellIcons.Clear();

            SkillsRequested = false;
            DisabledFeatures.Clear();
        }

        private void UnlinkEntitiesFromMap()
        {
            foreach (Mobile mobile in Mobiles.Values)
            {
                mobile.RemoveFromTile();
            }

            foreach (Item item in Items.Values)
            {
                if (item.OnGround)
                {
                    item.RemoveFromTile();
                }
            }

            foreach (House house in HouseManager.Houses)
            {
                foreach (Multi component in house.Components)
                {
                    component.RemoveFromTile();
                }
            }
        }

        private void RelinkEntitiesToMap()
        {
            foreach (Mobile mobile in Mobiles.Values)
            {
                if (mobile != Player)
                {
                    mobile.SetInWorldTile(mobile.X, mobile.Y, mobile.Z);
                }
            }

            foreach (Item item in Items.Values)
            {
                if (item.OnGround)
                {
                    item.SetInWorldTile(item.X, item.Y, item.Z);
                }
            }

            foreach (House house in HouseManager.Houses)
            {
                house.Generate(true);
            }
        }

        private void InternalMapChangeClear(bool noplayer)
        {
            if (!noplayer)
            {
                Map.Destroy();
                Map = null;
                Player.Destroy();
                Player = null;
            }

            foreach (Item item in Items.Values)
            {
                if (noplayer && Player != null && !Player.IsDestroyed)
                {
                    if (item.RootContainer == Player)
                    {
                        continue;
                    }
                }

                if (item.OnGround && item.IsMulti)
                {
                    HouseManager.Remove(item.Serial);
                }

                _toRemove.Add(item);
            }

            foreach (uint serial in _toRemove)
            {
                RemoveItem(serial, true);
            }

            _toRemove.Clear();

            foreach (Mobile mob in Mobiles.Values)
            {
                if (noplayer && Player != null && !Player.IsDestroyed)
                {
                    if (mob == Player)
                    {
                        continue;
                    }
                }

                _toRemove.Add(mob);
            }

            foreach (uint serial in _toRemove)
            {
                RemoveMobile(serial, true);
            }

            _toRemove.Clear();
        }
    }
}
