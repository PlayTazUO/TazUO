// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Network;
using ClassicUO.Utility;
using ClassicUO.Utility.Logging;
using ClassicUO.Assets;
using ClassicUO.Game.UI;

namespace ClassicUO.Game.GameObjects
{
    public class PlayerMobile : Mobile
    {
        private readonly Dictionary<BuffIconType, BuffIcon> _buffIcons = new Dictionary<BuffIconType, BuffIcon>();
        private ushort _lastUnmappedWeaponGraphic;

        public PlayerMobile(World world, uint serial) : base(world, serial)
        {
            Skills = new Skill[Client.Game.UO.FileManager.Skills.SkillsCount];

            for (int i = 0; i < Skills.Length; i++)
            {
                SkillEntry skill = Client.Game.UO.FileManager.Skills.Skills[i];
                Skills[i] = new Skill(skill.Name, skill.Index, skill.HasAction);
            }

            Walker = new WalkerManager(this);
            Pathfinder = new Pathfinder(world);

            EventSink.SkillValueChangedEvent += (s, e) =>
            {
                if (ProfileManager.CurrentProfile.DisplaySkillBarOnChange)
                {
                    SkillProgressBar.QueManager.AddSkill(world, e.Index);
                }
            };

            IsPlayer = true;
        }

        public new bool IsVisible { get; set; } = true;

        public Skill[] Skills { get; }
        public override bool InWarMode { get; set; }
        public IReadOnlyDictionary<BuffIconType, BuffIcon> BuffIcons => _buffIcons;

        public ref Ability PrimaryAbility => ref Abilities[0];
        public ref Ability SecondaryAbility => ref Abilities[1];
        public override bool IsWalking => LastStepTime > Time.Ticks - Constants.PLAYER_WALKING_DELAY;

        public uint LastGumpID { get; set; }

        internal WalkerManager Walker { get; }
        public Pathfinder Pathfinder { get; }


        public readonly Ability[] Abilities = [Ability.Invalid, Ability.Invalid];

        //private bool _lastRun, _lastMount;
        //private int _lastDir = -1, _lastDelta, _lastStepTime;


        public readonly HashSet<uint> AutoOpenedCorpses = new HashSet<uint>();
        public readonly HashSet<uint> ManualOpenedCorpses = new HashSet<uint>();

        public short ColdResistance;
        public short DamageIncrease;
        public short DamageMax;
        public short DamageMin;
        public long DeathScreenTimer;
        public short DefenseChanceIncrease;
        public Lock DexLock;
        public ushort Dexterity;
        public short DexterityIncrease;
        public short EnergyResistance;
        public short EnhancePotions;
        public short FasterCasting;
        public short FasterCastRecovery;
        public short FireResistance;
        public byte Followers;
        public byte FollowersMax;
        public uint Gold;
        public short HitChanceIncrease;
        public short HitPointsIncrease;
        public short HitPointsRegeneration;
        public ushort Intelligence;
        public short IntelligenceIncrease;
        public Lock IntLock;
        public short LowerManaCost;
        public short LowerReagentCost;
        public ushort Luck;
        public short ManaIncrease;
        public short ManaRegeneration;
        public short MaxColdResistence;
        public short MaxDefenseChanceIncrease;
        public short MaxEnergyResistence;
        public short MaxFireResistence;
        public short MaxHitPointsIncrease;
        public short MaxManaIncrease;
        public short MaxPhysicResistence;
        public short MaxPoisonResistence;
        public short MaxStaminaIncrease;
        public short PhysicalResistance;
        public short PoisonResistance;
        public short ReflectPhysicalDamage;
        public short SpellDamageIncrease;
        public short StaminaIncrease;
        public short StaminaRegeneration;
        public short StatsCap;
        public ushort Strength;
        public short StrengthIncrease;
        public Lock StrLock;
        public short SwingSpeedIncrease;
        public uint TithingPoints;
        public ushort Weight;
        public ushort WeightMax;
        /// <summary>
        /// True while a spell is being cast.
        /// </summary>
        public bool IsCasting { get; set; }

        /// <summary>
        /// True while a spell is in recovery phase.
        /// </summary>
        public bool IsRecovering => IsCasting; //May incorporate this again later, for now just reference is casting

        public Item FindBandage(ushort graphic = 0x0E21)
        {
            Item backpack = Backpack;
            Item item = null;

            if (backpack != null)
            {
                item = backpack.FindItem(graphic);
            }

            if (item == null)
                item = FindItemByLayer(Layer.Waist)?.FindItem(graphic);

            return item;
        }

        public Item FindItemByGraphic(ushort graphic)
        {
            Item backpack = Backpack;

            if (backpack != null)
            {
                return FindItemInContainerRecursive(backpack, graphic);
            }

            return null;
        }

        public Item FindItemByCliloc(int cliloc)
        {
            Item backpack = Backpack;

            if (backpack != null)
            {
                return FindItemByClilocInContainerRecursive(backpack, cliloc);
            }

            return null;
        }

        public Item FindItemByGraphicAndHue(ushort graphic, ushort? hue)
        {
            Item backpack = Backpack;

            if (backpack != null)
            {
                return FindItemByGraphicAndHueInContainerRecursive(backpack, graphic, hue);
            }

            return null;
        }

        private Item FindItemInContainerRecursive(Item container, ushort graphic)
        {
            Item found = null;

            if (container != null)
            {
                for (LinkedObject i = container.Items; i != null; i = i.Next)
                {
                    var item = (Item)i;

                    if (item.Graphic == graphic)
                    {
                        return item;
                    }

                    if (!item.IsEmpty)
                    {
                        found = FindItemInContainerRecursive(item, graphic);

                        if (found != null && found.Graphic == graphic)
                        {
                            return found;
                        }
                    }
                }
            }

            return found;
        }

        private Item FindItemByClilocInContainerRecursive(Item container, int cliloc)
        {
            Item found = null;

            if (container != null)
            {
                for (LinkedObject i = container.Items; i != null; i = i.Next)
                {
                    var item = (Item)i;


                    if (cliloc == (item.OPL?.NameCliloc ?? 0))
                    {
                        return item;
                    }

                    if (!item.IsEmpty)
                    {
                        found = FindItemByClilocInContainerRecursive(item, cliloc);

                        if (found != null && cliloc == (found.OPL?.NameCliloc ?? 0))
                        {
                            return found;
                        }
                    }
                }
            }

            return found;
        }

        private Item FindItemByGraphicAndHueInContainerRecursive(Item container, ushort graphic, ushort? hue)
        {
            Item found = null;

            if (container != null)
            {
                for (LinkedObject i = container.Items; i != null; i = i.Next)
                {
                    var item = (Item)i;

                    bool graphicMatches = item.Graphic == graphic;
                    bool hueMatches = !hue.HasValue || item.Hue == hue.Value;

                    if (graphicMatches && hueMatches)
                    {
                        return item;
                    }

                    if (!item.IsEmpty)
                    {
                        found = FindItemByGraphicAndHueInContainerRecursive(item, graphic, hue);

                        if (found != null)
                        {
                            return found;
                        }
                    }
                }
            }

            return found;
        }

        public Item FindPreferredItemByCliloc(System.Span<int> clilocs)
        {
            Item item = null;

            for (int i = 0; i < clilocs.Length; i++)
            {
                item = World.Player.FindItemByCliloc(clilocs[i]);

                if (item != null)
                {
                    break;
                }
            }

            return item;
        }

        public void AddBuff(BuffIconType type, ushort graphic, uint time, string text, string title = "")
        {
            _buffIcons[type] = new BuffIcon(type, graphic, time, text, title);

            if (ProfileManager.CurrentProfile.UseImprovedBuffBar)
                UIManager.ForEach<ImprovedBuffGump>(g => g.AddBuff(new BuffIcon(type, graphic, time, text, title)));

            EventSink.InvokeOnBuffAdded(null, new BuffEventArgs(_buffIcons[type]));
        }

        public bool IsBuffIconExists(BuffIconType graphic) => _buffIcons.ContainsKey(graphic);

        public void RemoveBuff(BuffIconType graphic)
        {
            if (_buffIcons.TryGetValue(graphic, out BuffIcon ev))
            {
                EventSink.InvokeOnBuffRemoved(null, new BuffEventArgs(ev));
                _buffIcons.Remove(graphic);
            }

            if (ProfileManager.CurrentProfile.UseImprovedBuffBar)
                UIManager.ForEach<ImprovedBuffGump>(g => g.RemoveBuff(graphic));
        }

        public void UpdateAbilities()
        {
            Ability oldPrimary = Abilities[0];
            Ability oldSecondary = Abilities[1];

            AbilityData.DefaultItemAbilities.Set(Abilities);

            if ((FindItemByLayer(Layer.OneHanded) ?? FindItemByLayer(Layer.TwoHanded)) is { OriginalGraphic: > 0 } weapon)
            {
                ushort animId = weapon.ItemData.AnimID;
                ushort animGraphic = 0;

                if (Client.Game.UO.FileManager.TileData.StaticData[weapon.OriginalGraphic - 1].AnimID == animId)
                {
                    animGraphic = (ushort)(weapon.OriginalGraphic - 1);
                }
                else if (Client.Game.UO.FileManager.TileData.StaticData[weapon.OriginalGraphic + 1].AnimID == animId)
                {
                    animGraphic = (ushort)(weapon.OriginalGraphic + 1);
                }

                if (AbilityData.GraphicToAbilitiesMap.TryGetValue(weapon.OriginalGraphic, out ItemAbilities abilities) || AbilityData.GraphicToAbilitiesMap.TryGetValue(animGraphic, out abilities))
                {
                    abilities.Set(Abilities);
                }
                else
                {
                    if (_lastUnmappedWeaponGraphic != weapon.OriginalGraphic)
                    {
                        _lastUnmappedWeaponGraphic = weapon.OriginalGraphic;
                        Log.Warn($"Could not update abilities ${weapon.OriginalGraphic} \"${weapon.Name}\" has no GraphicToAbilitiesMap[OriginalGraphic] data");
                    }
                }
            }

            if (Abilities[0] == oldPrimary && Abilities[1] == oldSecondary)
                return;

            UIManager.ForEach<CombatBookGump>(g => g.RequestUpdateContents());
            UIManager.ForEach<UseAbilityButtonGump>(g => g.RequestUpdateContents());
        }

        protected override void OnPositionChanged()
        {
            base.OnPositionChanged();

            Plugin.UpdatePlayerPosition(X, Y, Z);

            // Record movement for script recording (only if position actually changed)
            ClassicUO.LegionScripting.ScriptRecorder.Instance.UpdatePlayerPosition(X, Y, IsRunning);

            TryOpenDoors();
            TryOpenCorpses();

            EventSink.InvokeOnPositionChanged(this, new PositionChangedArgs(new Microsoft.Xna.Framework.Vector3(X, Y, Z)));
        }

        public void TryOpenCorpses()
        {
            // Early return if both auto-open settings are disabled
            if (!ProfileManager.CurrentProfile.AutoOpenCorpses && !ProfileManager.CurrentProfile.AutoOpenOwnCorpse) return;

            // Use the optimized corpse collection instead of iterating all items
            Item[] corpses = World.GetCorpseSnapshot();

            foreach (Item item in corpses)
            {
                if (!item.IsDestroyed && item.Distance <= ProfileManager.CurrentProfile.AutoOpenCorpseRange && !AutoOpenedCorpses.Contains(item.Serial))
                {
                    // Don't reopen corpses the player has already opened when the per-server option is on.
                    if (ProfileManager.ServerSettings is { DoNotReopenCorpses: true }
                        && CorpseManager.IsCorpseOpened(item.Serial))
                        continue;

                    // Check if this is the player's own corpse
                    bool isOwnCorpse = !string.IsNullOrEmpty(item.Name) &&
                                       !string.IsNullOrEmpty(Name) &&
                                       item.Name.Equals($"the remains of {Name}", System.StringComparison.OrdinalIgnoreCase);

                    // Open if it's own corpse and AutoOpenOwnCorpse is enabled, or if AutoOpenCorpses is enabled
                    bool shouldOpen = (isOwnCorpse && ProfileManager.CurrentProfile.AutoOpenOwnCorpse) ||
                                      ProfileManager.CurrentProfile.AutoOpenCorpses;

                    if (shouldOpen)
                    {
                        // Check targeting and hidden restrictions only for auto open corpses (not own corpse)
                        if (!isOwnCorpse || !ProfileManager.CurrentProfile.AutoOpenOwnCorpse)
                        {
                            if ((ProfileManager.CurrentProfile.CorpseOpenOptions == 1 || ProfileManager.CurrentProfile.CorpseOpenOptions == 3) && World.TargetManager.IsTargeting)
                            {
                                continue;
                            }

                            if ((ProfileManager.CurrentProfile.CorpseOpenOptions == 2 || ProfileManager.CurrentProfile.CorpseOpenOptions == 3) && IsHidden)
                            {
                                continue;
                            }
                        }

                        AutoOpenedCorpses.Add(item.Serial);
                        GameActions.QueueOpenCorpse(item.Serial, isOwnCorpse);
                    }
                }
            }
        }

        protected override void OnDirectionChanged()
        {
            base.OnDirectionChanged();
            TryOpenDoors();
        }

        private void TryOpenDoors()
        {
            if (!World.Player.IsDead && ProfileManager.CurrentProfile.AutoOpenDoors
                && (ProfileManager.CurrentProfile.AutoOpenDoorsIfHidden || !IsHidden))
            {
                int x = X, y = Y, z = Z;
                Pathfinder.GetNewXY((byte)Direction, ref x, ref y);

                // Send_OpenDoor toggles the door server-side. Skip already-open doors to avoid
                // closing one the player (or a script) deliberately left open, unless the global
                // auto-close setting is enabled, which uses the door regardless of its state.
                bool closeOpenDoors = ProfileManager.GlobalSettings.AutoCloseDoors;

                // Walk the tile's linked list instead of scanning every item in the world.
                GameObject obj = World.Map.GetTile(x, y, false);

                while (obj?.TPrevious != null)
                {
                    obj = obj.TPrevious;
                }

                for (; obj != null; obj = obj.TNext)
                {
                    if (obj is Item door && door.ItemData.IsDoor && door.Z - 15 <= z && door.Z + 15 >= z
                        && (closeOpenDoors || !DoorData.IsOpenDoor(door.Graphic)))
                    {
                        GameActions.OpenDoor();
                    }
                }
            }
        }

        // Block walking into a door when auto open is off to avoid spamming the server with
        // walk requests that get denied and cause the client to bounce back. Open doors are
        // blocked too because the client's notion of a door's state may not match the server's.
        // While the smooth-door (pathfinding) setting is on, closed doors are exempt since they
        // are opened as part of the approach instead.
        private bool IsBlockedByDoor(int startX, int startY, int x, int y, sbyte z)
        {
            if (TileHasDoor(x, y, z))
            {
                return true;
            }

            // A diagonal step cuts across the corner shared by two tiles, and the server
            // rejects it when either flanking tile blocks. Mirror that here so a door
            // beside the path still stops the diagonal.
            if (startX != x && startY != y)
            {
                return IsFlankingDoorBlocked(startX, y, z) || IsFlankingDoorBlocked(x, startY, z);
            }

            return false;
        }

        private bool TileHasDoor(int x, int y, sbyte z)
        {
            Profile profile = ProfileManager.CurrentProfile;

            if (!profile.BlockDoorMovement || profile.AutoOpenDoors || IsDead)
            {
                return false;
            }

            return FindDoorOnTile(x, y, z, out _);
        }

        // Auto-open only ever touches the tile the player is facing, so a door beside a
        // diagonal path is never handled there. An open door still blocks the corner the
        // server checks, so when auto-close is on, shut it right before the step so the walk
        // can go through; otherwise fall back to the block-walking option.
        private bool IsFlankingDoorBlocked(int x, int y, sbyte z)
        {
            Profile profile = ProfileManager.CurrentProfile;

            if (profile.AutoOpenDoors && !IsDead)
            {
                if (FindDoorOnTile(x, y, z, out Item door))
                {
                    if (ProfileManager.GlobalSettings.AutoCloseDoors && DoorData.IsOpenDoor(door.Graphic))
                    {
                        AsyncNetClient.Socket.Send_DoubleClick(door.Serial);
                        return false;
                    }

                    return profile.BlockDoorMovement;
                }

                return false;
            }

            return TileHasDoor(x, y, z);
        }

        // Walk the tile's linked list instead of scanning every item in the world.
        private bool FindDoorOnTile(int x, int y, sbyte z, out Item door)
        {
            Profile profile = ProfileManager.CurrentProfile;
            door = null;

            GameObject obj = World.Map.GetTile(x, y, false);

            while (obj?.TPrevious != null)
            {
                obj = obj.TPrevious;
            }

            for (; obj != null; obj = obj.TNext)
            {
                if (obj is Item d && d.ItemData.IsDoor && d.Z - 15 <= z && d.Z + 15 >= z
                    && (!profile.SmoothDoors || DoorData.IsOpenDoor(d.Graphic)))
                {
                    door = d;
                    return true;
                }
            }

            return false;
        }

        public override void Destroy()
        {
            if (IsDestroyed)
            {
                return;
            }

            DeathScreenTimer = 0;

            Log.Warn("PlayerMobile disposed!");
            base.Destroy();
        }

        public void CloseBank()
        {
            Item bank = FindItemByLayer(Layer.Bank);

            if (bank != null && bank.Opened)
            {
                if (!bank.IsEmpty)
                {
                    var first = (Item)bank.Items;

                    while (first != null)
                    {
                        var next = (Item)first.Next;

                        World.RemoveItem(first, true);

                        first = next;
                    }

                    bank.Items = null;
                }

                UIManager.ForEach<ContainerGump>(g=> g.Dispose(), bank.Serial);
                UIManager.ForEach<GridContainer>(g=> g.Dispose(), bank.Serial);

                bank.Opened = false;
            }
        }

        public void CloseRangedGumps()
        {
            UIManager.ForEach<ModernPaperdoll>(CloseIfSourceMissing);
            UIManager.ForEach<PaperDollGump>(CloseIfSourceMissing);
            UIManager.ForEach<MapGump>(CloseIfSourceMissing);
            UIManager.ForEach<SpellbookGump>(CloseIfSourceMissing);

            UIManager.ForEach<TradingGump>(CloseIfOutOfTradeRange);
            UIManager.ForEach<ShopGump>(CloseIfOutOfVendorRange);

            UIManager.ForEach<ContainerGump>(CloseIfOutOfContainerRange);
            UIManager.ForEach<GridContainer>(CloseIfOutOfContainerRange);
        }

        private static void CloseIfSourceMissing(Gump gump)
        {
            if (gump.World.Get(gump.LocalSerial) == null)
            {
                gump.Dispose();
            }
        }

        private static void CloseIfOutOfTradeRange(TradingGump gump)
        {
            // SecureTrading admits a trade by ID1/ID2, not the window's LocalSerial. Only
            // dispose when a resolved admitted container is actually out of range; an
            // unresolved serial is unknown and must not trigger a trade cancellation.
            if (TryGetGumpEntityDistance(gump.World, gump.ID1, out int distance) && distance > Constants.MIN_VIEW_RANGE)
            {
                gump.Dispose();
                return;
            }

            if (TryGetGumpEntityDistance(gump.World, gump.ID2, out distance) && distance > Constants.MIN_VIEW_RANGE)
            {
                gump.Dispose();
            }
        }

        private static void CloseIfOutOfVendorRange(Gump gump)
        {
            if (!TryGetGumpEntityDistance(gump.World, gump.LocalSerial, out int distance) || distance > Constants.MIN_VIEW_RANGE)
            {
                gump.Dispose();
            }
        }

        private static void CloseIfOutOfContainerRange(Gump gump)
        {
            if (ProfileManager.CurrentProfile?.KeepContainersOpenOutOfRange == true)
            {
                return;
            }

            if (!TryGetGumpEntityDistance(gump.World, gump.LocalSerial, out int distance) || distance > Constants.MAX_CONTAINER_OPENED_ON_GROUND_RANGE)
            {
                gump.Dispose();
            }
        }

        /// <summary>
        /// Resolves the distance used to decide whether a ranged gump is still in view.
        /// </summary>
        /// <param name="world">World the gump's entity belongs to.</param>
        /// <param name="serial">Serial the gump belongs to.</param>
        /// <param name="distance">Entity distance when resolved.</param>
        /// <returns><c>true</c> when the serial resolves to a world entity with a known position.</returns>
        private static bool TryGetGumpEntityDistance(World world, uint serial, out int distance)
        {
            Entity entity = world.Get(serial);

            if (entity == null)
            {
                distance = int.MaxValue;
                return false;
            }

            if (SerialHelper.IsItem(entity.Serial))
            {
                Entity top = world.Get(((Item)entity).RootContainer);

                if (top == null)
                {
                    distance = int.MaxValue;
                    return false;
                }

                distance = top.Distance;
                return true;
            }

            distance = entity.Distance;
            return true;
        }


        //public override void Update()
        //{
        //    base.Update();

        //    //const int TIME_TURN_TO_LASTTARGET = 2000;

        //    //if (TargetManager.LastAttack != 0 &&
        //    //    InWarMode &&
        //    //    Walker.LastStepRequestTime + TIME_TURN_TO_LASTTARGET < Time.Ticks)
        //    //{
        //    //    Mobile enemy = World.Mobiles.Get(TargetManager.LastAttack);

        //    //    if (enemy != null && enemy.Distance <= 1)
        //    //    {
        //    //        Direction pdir = DirectionHelper.GetDirectionAB(World.Player.X,
        //    //                                                        World.Player.Y,
        //    //                                                        enemy.X,
        //    //                                                        enemy.Y);

        //    //        if (Direction != pdir)
        //    //            Walk(pdir, false);
        //    //    }
        //    //}
        //}

        // ############# DO NOT DELETE IT! #############
        //protected override bool NoIterateAnimIndex()
        //{
        //    return false;
        //}
        // #############################################

        /// <inheritdoc />
        public override bool WalkedRecently =>
            base.WalkedRecently
            || Walker.StepsCount > Walker.CurrentWalkSequence
            || Walker.UnacceptedPacketsCount != 0;

        /// <inheritdoc />
        public override void MoveWithBoat(int deltaX, int deltaY, int deltaZ)
        {
            Walker.MoveSteps(deltaX, deltaY, deltaZ);
            base.MoveWithBoat(deltaX, deltaY, deltaZ);
        }

        public bool Walk(Direction direction, bool run)
        {
            if (!ProfileManager.CurrentProfile.AutoAvoidObstacules
                || Pathfinder.AutoWalking)
            {
                return WalkNotAvoid(direction, run);
            }
            else
            {
                if (Walker.WalkingFailed || Walker.LastStepRequestTime > Time.Ticks || Walker.StepsCount >= Constants.MAX_STEP_COUNT || Client.Game.UO.Version >= ClientVersion.CV_60142 && IsParalyzed || SpeedMode == CharacterSpeedType.CantWalkOrRun)
                {
                    return false;
                }

                run |= ProfileManager.CurrentProfile.AlwaysRun;

                if (SpeedMode >= CharacterSpeedType.CantRun || Stamina <= 1 && !IsDead || IsHidden && !IsDead && ProfileManager.CurrentProfile.AlwaysRunUnlessHidden)
                {
                    run = false;
                }

                int x = X;
                int y = Y;
                sbyte z = Z;
                Direction oldDirection = Direction;

                bool emptyStack = Steps.Count == 0;

                if (!emptyStack)
                {
                    ref Step walkStep = ref Steps.Back();
                    x = walkStep.X;
                    y = walkStep.Y;
                    z = walkStep.Z;
                    oldDirection = (Direction)walkStep.Direction;
                }

                int startX = x;
                int startY = y;
                sbyte startZ = z;
                sbyte oldZ = z;
                ushort walkTime = ProfileManager.ServerSettings.TurnDelay;


                if (IsCardinalDirection(direction))
                {
                    if (IsObstacle(direction, x, y, z))
                    {
                        Direction newDir = TryToAvoid(direction, x, y, z);

                        if (!IsObstacle(newDir, x, y, z))
                        {
                            direction = newDir;
                            World.Player.ClearSteps();

                            World.Player.SetInWorldTile((ushort)x, (ushort)y, z);
                        }
                        else
                        {
                            return false;
                        }
                    }
                }

                if ((oldDirection & Direction.Mask) == (direction & Direction.Mask))
                {


                    Direction newDir = direction;
                    int newX = x;
                    int newY = y;
                    sbyte newZ = z;

                    if (!Pathfinder.CanWalk(ref newDir, ref newX, ref newY, ref newZ))
                    {
                        return false;
                    }

                    if ((direction & Direction.Mask) != newDir)
                    {
                        direction = newDir;
                    }
                    else
                    {
                        direction = newDir;
                        x = newX;
                        y = newY;
                        z = newZ;

                        walkTime = (ushort)MovementSpeed.TimeToCompleteMovement(run, IsMounted || SpeedMode == CharacterSpeedType.FastUnmount || SpeedMode == CharacterSpeedType.FastUnmountAndCantRun || IsFlying);
                    }
                }
                else
                {
                    Direction newDir = direction;
                    int newX = x;
                    int newY = y;
                    sbyte newZ = z;

                    if (!Pathfinder.CanWalk(ref newDir, ref newX, ref newY, ref newZ))
                    {
                        if ((oldDirection & Direction.Mask) == newDir)
                        {
                            return false;
                        }
                    }

                    if ((oldDirection & Direction.Mask) == newDir)
                    {
                        x = newX;
                        y = newY;
                        z = newZ;

                        walkTime = (ushort)MovementSpeed.TimeToCompleteMovement(run, IsMounted || SpeedMode == CharacterSpeedType.FastUnmount || SpeedMode == CharacterSpeedType.FastUnmountAndCantRun || IsFlying);
                    }

                    direction = newDir;
                }

                if (IsBlockedByDoor(startX, startY, x, y, z) && (x != startX || y != startY || z != startZ))
                {
                    return false;
                }

                CloseBank();

                if (emptyStack)
                {
                    if (!IsWalking)
                    {
                        SetAnimation(0xFF);
                    }

                    LastStepTime = Time.Ticks;
                }
                if (Walker.StepsCount == -1)
                {
                    Walker.StepsCount = 1;
                }


                int item = Walker.StepsCount;

                ref StepInfo step = ref Walker.StepInfos[item];
                step.Sequence = Walker.WalkSequence;
                step.Accepted = false;
                step.Running = run;
                step.OldDirection = (byte)(oldDirection & Direction.Mask);
                step.Direction = (byte)direction;
                step.Timer = Time.Ticks;
                step.X = (ushort)x;
                step.Y = (ushort)y;
                step.Z = z;
                step.NoRotation = step.OldDirection == (byte)direction && oldZ - z >= 11;

                Walker.StepsCount++;

                Steps.AddToBack
                (
                    new Step
                    {
                        X = x,
                        Y = y,
                        Z = z,
                        Direction = (byte)direction,
                        Run = run
                    }
                );

                AsyncNetClient.Socket.Send_WalkRequest(direction, Walker.WalkSequence, run, Walker.FastWalkStack.GetValue());

                if (Walker.WalkSequence == 0xFF)
                {
                    Walker.WalkSequence = 1;
                }
                else
                {
                    Walker.WalkSequence++;
                }

                Walker.UnacceptedPacketsCount++;

                AddToTile();

                int nowDelta = 0;

                Walker.LastStepRequestTime = Time.Ticks + walkTime - nowDelta;
                GetGroupForAnimation(this, 0, true);

                return true;
            }

        }

        bool IsCardinalDirection(Direction direction) => direction == Direction.North || direction == Direction.South ||
                   direction == Direction.East || direction == Direction.West;

        bool IsObstacle(Direction direction, int x, int y, sbyte z)
        {
            // Use local copies to avoid modifying the caller's x,y values
            int testX = x;
            int testY = y;
            return !Pathfinder.CanWalk(ref direction, ref testX, ref testY, ref z);
        }

        Direction TryToAvoid(Direction direction, int x, int y, sbyte z)
        {
            switch (direction)
            {
                case Direction.North:
                    return IsObstacle(Direction.East, x, y, z) ? Direction.West : Direction.East;
                case Direction.South:
                    return IsObstacle(Direction.East, x, y, z) ? Direction.West : Direction.East;
                case Direction.East:
                    return IsObstacle(Direction.North, x, y, z) ? Direction.South : Direction.North;
                case Direction.West:
                    return IsObstacle(Direction.North, x, y, z) ? Direction.South : Direction.North;
                default:
                    return direction;
            }
        }

        public bool WalkNotAvoid(Direction direction, bool run)
        {
            if (Walker.WalkingFailed || Walker.LastStepRequestTime > Time.Ticks || Walker.StepsCount >= Constants.MAX_STEP_COUNT || Client.Game.UO.Version >= ClientVersion.CV_60142 && IsParalyzed || SpeedMode == CharacterSpeedType.CantWalkOrRun)
            {
                return false;
            }

            run |= ProfileManager.CurrentProfile.AlwaysRun;

            if (SpeedMode >= CharacterSpeedType.CantRun || Stamina <= 1 && !IsDead || IsHidden && !IsDead && ProfileManager.CurrentProfile.AlwaysRunUnlessHidden)
            {
                run = false;
            }

            int x = X;
            int y = Y;
            sbyte z = Z;
            Direction oldDirection = Direction;

            bool emptyStack = Steps.Count == 0;

            if (!emptyStack)
            {
                ref Step walkStep = ref Steps.Back();
                x = walkStep.X;
                y = walkStep.Y;
                z = walkStep.Z;
                oldDirection = (Direction)walkStep.Direction;
            }

            int startX = x;
            int startY = y;
            sbyte startZ = z;
            sbyte oldZ = z;
            ushort walkTime = ProfileManager.ServerSettings.TurnDelay;

            if ((oldDirection & Direction.Mask) == (direction & Direction.Mask))
            {
                Direction newDir = direction;
                int newX = x;
                int newY = y;
                sbyte newZ = z;

                if (!Pathfinder.CanWalk(ref newDir, ref newX, ref newY, ref newZ))
                {
                    return false;
                }

                if ((direction & Direction.Mask) != newDir)
                {
                    direction = newDir;
                }
                else
                {
                    direction = newDir;
                    x = newX;
                    y = newY;
                    z = newZ;

                    walkTime = (ushort)MovementSpeed.TimeToCompleteMovement(run, IsMounted || SpeedMode == CharacterSpeedType.FastUnmount || SpeedMode == CharacterSpeedType.FastUnmountAndCantRun || IsFlying);
                }
            }
            else
            {
                Direction newDir = direction;
                int newX = x;
                int newY = y;
                sbyte newZ = z;

                if (!Pathfinder.CanWalk(ref newDir, ref newX, ref newY, ref newZ))
                {
                    if ((oldDirection & Direction.Mask) == newDir)
                    {
                        return false;
                    }
                }

                if ((oldDirection & Direction.Mask) == newDir)
                {
                    x = newX;
                    y = newY;
                    z = newZ;

                    walkTime = (ushort)MovementSpeed.TimeToCompleteMovement(run, IsMounted || SpeedMode == CharacterSpeedType.FastUnmount || SpeedMode == CharacterSpeedType.FastUnmountAndCantRun || IsFlying);
                }

                direction = newDir;
            }

            if (IsBlockedByDoor(startX, startY, x, y, z) && (x != startX || y != startY || z != startZ))
            {
                return false;
            }

            CloseBank();

            if (emptyStack)
            {
                if (!IsWalking)
                {
                    SetAnimation(0xFF);
                }

                LastStepTime = Time.Ticks;
            }

            ref StepInfo step = ref Walker.StepInfos[Walker.StepsCount];
            step.Sequence = Walker.WalkSequence;
            step.Accepted = false;
            step.Running = run;
            step.OldDirection = (byte)(oldDirection & Direction.Mask);
            step.Direction = (byte)direction;
            step.Timer = Time.Ticks;
            step.X = (ushort)x;
            step.Y = (ushort)y;
            step.Z = z;
            step.NoRotation = step.OldDirection == (byte)direction && oldZ - z >= 11;

            Walker.StepsCount++;

            Steps.AddToBack
            (
                new Step
                {
                    X = x,
                    Y = y,
                    Z = z,
                    Direction = (byte)direction,
                    Run = run
                }
            );


            AsyncNetClient.Socket.Send_WalkRequest(direction, Walker.WalkSequence, run, Walker.FastWalkStack.GetValue());


            if (Walker.WalkSequence == 0xFF)
            {
                Walker.WalkSequence = 1;
            }
            else
            {
                Walker.WalkSequence++;
            }

            Walker.UnacceptedPacketsCount++;

            AddToTile();

            int nowDelta = 0;

            //if (_lastDir == (int) direction && _lastMount == IsMounted && _lastRun == run)
            //{
            //    nowDelta = (int) (Time.Ticks - _lastStepTime - walkTime + _lastDelta);

            //    if (Math.Abs(nowDelta) > 70)
            //        nowDelta = 0;
            //    _lastDelta = nowDelta;
            //}
            //else
            //    _lastDelta = 0;

            //_lastStepTime = (int) Time.Ticks;
            //_lastRun = run;
            //_lastMount = IsMounted;
            //_lastDir = (int) direction;


            Walker.LastStepRequestTime = Time.Ticks + walkTime - nowDelta;
            GetGroupForAnimation(this, 0, true);

            return true;
        }

        public Item[] GetEquippedItems()
        {
            List<Item> items = new();

            for (LinkedObject i = Items; i != null; i = i.Next)
            {
                var it = (Item) i;

                if (!it.IsDestroyed)
                {
                    items.Add(it);
                }
            }

            return items.ToArray();
        }
    }
}
