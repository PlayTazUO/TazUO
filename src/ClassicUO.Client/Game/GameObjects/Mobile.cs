// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Runtime.CompilerServices;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Utility;
using ClassicUO.Utility.Collections;
using Microsoft.Xna.Framework;
using ClassicUO.Assets;

namespace ClassicUO.Game.GameObjects
{
    public partial class Mobile : Entity
    {

        private static readonly byte[,] _animationIdle =
        {
            {
                (byte)LowAnimationGroup.Fidget1,
                (byte)LowAnimationGroup.Fidget2,
                (byte)LowAnimationGroup.Fidget1
            },
            {
                (byte)HighAnimationGroup.Fidget1,
                (byte)HighAnimationGroup.Fidget2,
                (byte)HighAnimationGroup.Fidget1
            },
            {
                (byte)PeopleAnimationGroup.Fidget1,
                (byte)PeopleAnimationGroup.Fidget2,
                (byte)PeopleAnimationGroup.Fidget3
            }
        };

        private bool _isDead;
        private bool _isSA_Poisoned;
        private long _lastAnimationIdleDelay;
        private bool _isAnimationForwardDirection;
        private uint _lastStepArrival;
        private bool _turnSinceLastStep;
        private byte _animationGroup = 0xFF;
        private byte _animationInterval;
        private bool _animationRepeat;
        private ushort _animationRepeateMode = 1;
        private ushort _animationRepeatModeCount = 1;

        // Smooths the per-frame animation offset that anchors overhead text so it doesn't jitter.
        private OverheadAnchorSmoother _textAnimSmoother;

        public Mobile(World world, uint serial) : base(world, serial)
        {
            LastAnimationChangeTime = Time.Ticks;
            CalculateRandomIdleTime();
        }

        public Mobile(World world) : base(world, 0) { }

        private readonly Item[] _equippedLayers = new Item[30];

        /// <summary>Serial bit the death packet sets on a mobile kept alive for its death animation.</summary>
        private const uint DYING_SERIAL_FLAG = 0x80000000;

        private Item _deathCorpse;

        public override void NameUpdated()
        {
            base.NameUpdated();
            _nameText = null;
        }

        public override void OPLUpdated(ItemProperty newProps)
        {
            base.OPLUpdated(newProps);
            _nameText = null;
        }

        public override void PushToBack(LinkedObject item)
        {
            base.PushToBack(item);
            if (item is Item it)
            {
                byte index = (byte)it.Layer;
                if (index > 0 && index < _equippedLayers.Length)
                    _equippedLayers[index] = it;
            }
        }

        public override void Remove(LinkedObject item)
        {
            if (item is Item it)
            {
                byte index = (byte)it.Layer;
                if (index > 0 && index < _equippedLayers.Length && _equippedLayers[index] == it)
                    _equippedLayers[index] = null;
            }
            base.Remove(item);
        }

        /// <summary>
        /// Finds the item equipped on <paramref name="layer"/>. While the death animation plays, an empty
        /// layer other than <see cref="Layer.Mount"/> falls back to the corpse's equipment.
        /// </summary>
        /// <param name="layer">Layer to look up.</param>
        /// <returns>The equipped item, or <c>null</c> when the layer is empty.</returns>
        /// <remarks>
        /// Servers move the equipment into the corpse before sending the death packet, so the dying mobile would
        /// otherwise animate naked while the corpse, which holds the clothes, stays hidden until the animation ends.
        /// The mount layer is excluded: a corpse's mount is not equipped on the dying mobile and must not make it
        /// appear mounted.
        /// </remarks>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public override Item FindItemByLayer(Layer layer)
        {
            byte index = (byte)layer;
            if (index > 0 && index < _equippedLayers.Length)
            {
                Item cached = _equippedLayers[index];

                if (cached != null && !cached.IsDestroyed)
                    return cached;

                return IsDying && layer != Layer.Mount ? GetDeathCorpse()?.FindItemByLayer(layer) : null;
            }
            return null;
        }

        /// <summary>Whether this is the leftover of a dead mobile that is still playing its death animation.</summary>
        public bool IsDying => (Serial & DYING_SERIAL_FLAG) != 0;

        /// <summary>
        /// Whether there is equipment to draw: the mobile's own, or its corpse's while dying.
        /// Use instead of <see cref="LinkedObject.IsEmpty"/> when deciding whether to draw equipment layers.
        /// </summary>
        public bool HasDrawableEquipment => !IsEmpty || (IsDying && GetDeathCorpse() != null);

        /// <summary>
        /// Resolves the corpse linked to this dying mobile. Cached once found; until the corpse arrives from the
        /// server it is looked up again on each call, which only lasts a few frames.
        /// </summary>
        private Item GetDeathCorpse()
        {
            if (_deathCorpse == null || _deathCorpse.IsDestroyed)
                _deathCorpse = World.CorpseManager.GetCorpseObject(Serial);

            return _deathCorpse;
        }

        public Item Backpack => FindItemByLayer(Layer.Backpack);
        public bool IsVisible { get; set; } = true;
        public Deque<Step> Steps { get; } = new Deque<Step>(Constants.MAX_STEP_COUNT);

        // Rolling median of the last few arrival intervals: one jittered or paused packet
        // must not change the pace.
        private unsafe struct CadenceWindow
        {
            public const int CAPACITY = 5;
            private fixed ushort _samples[CAPACITY];
            private byte _count;
            private byte _head;

            public int Median { get; private set; }
            public int Count => _count;

            public void Add(int sample)
            {
                fixed (ushort* ptr = _samples)
                {
                    ptr[_head] = (ushort)sample;

                    if (++_head == CAPACITY) { _head = 0; }
                    if (_count < CAPACITY) { _count++; }

                    Span<ushort> span = stackalloc ushort[_count];
                    new ReadOnlySpan<ushort>(ptr, _count).CopyTo(span);
                    span.Sort();

                    Median = span[(_count - 1) / 2];
                }
            }

            public void Clear() => this = default;
        }

        // Learned server cadence (ms); 0 = unknown, render at the client's own table.
        public int StepInterval { get; private set; }
        private CadenceWindow _cadence;
        private byte _slowSamples;

        public bool IsActuallyMounted =>
            IsMounted
            || SpeedMode == CharacterSpeedType.FastUnmount
            || SpeedMode == CharacterSpeedType.FastUnmountAndCantRun
            || IsFlying;

        private void ResetCadence()
        {
            StepInterval = 0;
            _cadence.Clear();
            _lastStepArrival = 0;
            _turnSinceLastStep = false;
            _slowSamples = 0;
        }

        private void SampleCadence(uint now)
        {
            if (_lastStepArrival == 0)
            {
                _lastStepArrival = now;
                _turnSinceLastStep = false;
                return;
            }

            int elapsed = (int)(now - _lastStepArrival);
            _lastStepArrival = now;

            bool spansTurn = _turnSinceLastStep;
            _turnSinceLastStep = false;

            // A pause longer than any stride: forget the cadence, the next run relearns it.
            if (elapsed > MovementSpeed.STEP_PAUSE_MAX)
            {
                StepInterval = 0;
                _cadence.Clear();
                _slowSamples = 0;
                return;
            }

            // Same-tick bursts and turn-spanning pairs (period + turn latency) are not strides.
            if (elapsed < MovementSpeed.STEP_SAMPLE_MIN || spansTurn)
            {
                _slowSamples = 0;
                return;
            }

            int median = _cadence.Median;

            if (_cadence.Count > 0 && elapsed <= (int)(median * 0.70f))
            {
                // Faster arrivals cannot come from lag: a genuine speed-up, adopt at once.
                _cadence.Clear();
            }
            else if (median > 0 && elapsed >= Math.Max((int)(median * 1.55f), median + 100))
            {
                // One slow arrival is a think pause; two in a row is a slower pace.
                if (++_slowSamples < 2)
                {
                    return;
                }

                _cadence.Clear();
            }

            _slowSamples = 0;
            _cadence.Add(elapsed);
            StepInterval = _cadence.Median;
        }

        public bool IsParalyzed => (Flags & Flags.Frozen) != 0;
        public bool IsYellowHits => (Flags & Flags.YellowBar) != 0;
        public bool IsPoisoned =>
            Client.Game.UO.Version >= ClientVersion.CV_7000
                ? _isSA_Poisoned
                : (Flags & Flags.Poisoned) != 0;
        public bool IgnoreCharacters => (Flags & Flags.IgnoreMobiles) != 0;

        public bool IsDead
        {
            get =>
                Graphic == 0x0192
                || Graphic == 0x0193
                || (Graphic >= 0x025F && Graphic <= 0x0260)
                || Graphic == 0x2B6
                || Graphic == 0x02B7
                || _isDead;
            set => _isDead = value;
        }

        public bool IsFlying =>
            Client.Game.UO.Version >= ClientVersion.CV_7000 && (Flags & Flags.Flying) != 0;

        public bool IsFlyingAnimationEnabled =>
            IsFlying && (!IsGargoyle || !(_profile ?? Profile.DefaultPreviewProfile).DisableGargoyleFlyingAnimation);

        public virtual bool InWarMode
        {
            get => (Flags & Flags.WarMode) != 0;
            set { }
        }

        /// <summary>The mount item equipped on this mobile, or <c>null</c> when unmounted.</summary>
        public Item Mount => FindItemByLayer(Layer.Mount);
        public bool IsHuman { get; private set; }
        public bool IsGargoyle { get; private set; }
        /// <summary>
        /// This is only set for the main player character. This is not an indicator for other players.
        /// </summary>
        public bool IsPlayer;

        public bool IsMounted
        {
            get
            {
                Item it = Mount;

                if (it != null && !IsDead && !IsDrivingBoat && it.GetGraphicForAnimation() != 0xFFFF)
                {
                    return true;
                }

                return false;
            }
        }

        public bool InParty { get; set; }

        public bool IsDrivingBoat
        {
            get
            {
                Item it = Mount;

                return it != null && it.Graphic == 0x3E96;
            }
        }

        public virtual bool IsWalking => LastStepTime > Time.Ticks - Constants.WALKING_DELAY;

        #region Python API accessors - Added for Python API
        public bool IsAttackable => (Flags & Flags.YellowBar) == 0;
        public int HitsDiff => HitsMax - Hits;
        public int StamDiff => StaminaMax - Stamina;
        public int ManaDiff => ManaMax - Mana;
        #endregion

        public byte AnimationFrameCount;
        public bool AnimationFromServer;
        public bool IsFemale;
        public bool IsRenamable;
        public bool IsRunning;
        public long LastStepSoundTime;

        public NotorietyFlag NotorietyFlag
        {
            get;
            set
            {
                field = value;
                EventSink.InvokeNotorietyChange(Serial, value);
                if (ProfileManager.CurrentProfile?.OutlineMobilesNotoriety == true && OutlineColor == null)
                    OutlineColor = Notoriety.GetColor(value);
            }
        }

        public RaceType Race;
        public CharacterSpeedType SpeedMode = CharacterSpeedType.Normal;
        public ushort Stamina;
        public ushort StaminaMax;
        public ushort Mana;
        public ushort ManaMax;
        public int StepSoundOffset;
        public string Title = string.Empty;
        public float Scale = 1f;

        public static Mobile Create(World world, uint serial)
        {
            var mobile = new Mobile(world); // _pool.GetOne();
            mobile.Serial = serial;

            return mobile;
        }

        public override void OnGraphicSet(ushort newGraphic)
        {
            base.OnGraphicSet(newGraphic);
            IsHuman = HumanGraphicCheck();
            IsGargoyle = GargoyleGraphicCheck();
        }

        public Item GetSecureTradeBox()
        {
            for (LinkedObject i = Items; i != null; i = i.Next)
            {
                var it = (Item)i;

                if (it.Graphic == 0x1E5E && it.Layer == 0)
                {
                    return it;
                }
            }

            return null;
        }

        public void SetSAPoison(bool value) => _isSA_Poisoned = value;

        /// <summary>
        /// Enables auto follow mode with this mobile as the target.
        /// </summary>
        /// <param name="showMessage">Whether to display the "Now following" overhead message.</param>
        public void Follow(bool showMessage = true)
        {
            if (ProfileManager.CurrentProfile == null)
                return;

            if (showMessage)
            {
                World.MessageManager.HandleMessage
                (
                    World.Player,
                    TazLang.Get("now_following"),
                    string.Empty,
                    0,
                    MessageType.Regular,
                    3,
                    TextType.CLIENT
                );
            }

            ProfileManager.CurrentProfile.FollowingMode = true;
            ProfileManager.CurrentProfile.FollowingTarget = Serial;
        }

        private void CalculateRandomIdleTime()
        {
            const int TIME = 30000;
            _lastAnimationIdleDelay = Time.Ticks + (TIME + RandomHelper.GetValue(0, TIME));
        }

        public override void Update()
        {
            if (IsDestroyed)
            {
                return;
            }

            base.Update();

            if (_lastAnimationIdleDelay < Time.Ticks)
            {
                SetIdleAnimation();
            }

            ProcessAnimation(true);
        }

        /// <summary>
        /// The part of <see cref="GameObject.Offset" /> contributed by the boat this mobile is riding.
        /// Kept separate from the walk offset so boat glide and walk interpolation add up instead of overwriting each other.
        /// </summary>
        public Vector3 BoatOffset { get; private set; }

        /// <summary>
        /// Replaces the boat glide component of <see cref="Offset" />, preserving the walk component.
        /// </summary>
        /// <param name="boatOffset">The new boat glide offset.</param>
        public void SetBoatOffset(Vector3 boatOffset)
        {
            Offset += boatOffset - BoatOffset;
            BoatOffset = boatOffset;
        }

        /// <summary>
        /// True while this mobile has pending walk steps whose world positions must move with a boat.
        /// </summary>
        public virtual bool WalkedRecently => Steps.Count != 0;

        /// <summary>
        /// Moves this mobile and its pending walk steps by a boat step delta without interrupting the walk.
        /// </summary>
        /// <param name="deltaX">Horizontal world delta applied to the boat.</param>
        /// <param name="deltaY">Vertical world delta applied to the boat.</param>
        /// <param name="deltaZ">Elevation delta applied to the boat.</param>
        public virtual void MoveWithBoat(int deltaX, int deltaY, int deltaZ)
        {
            SetBoatOffset(Vector3.Zero);

            for (int i = 0; i < Steps.Count; i++)
            {
                ref Step step = ref Steps.GetAt(i);
                step.X += deltaX;
                step.Y += deltaY;
                step.Z = (sbyte)(step.Z + deltaZ);
            }

            SetInWorldTile((ushort)(X + deltaX), (ushort)(Y + deltaY), (sbyte)(Z + deltaZ));
        }

        public void ClearSteps()
        {
            Steps.Clear();
            Offset = Vector3.Zero;
            BoatOffset = Vector3.Zero;
            ResetCadence();
        }

        public bool EnqueueStep(int x, int y, sbyte z, Direction direction, bool run)
        {
            if (Steps.Count >= Constants.MAX_STEP_COUNT)
            {
                return false;
            }

            GetEndPosition(out int endX, out int endY, out sbyte endZ, out Direction endDir);

            if (endX == x && endY == y && endZ == z && endDir == direction)
            {
                return true;
            }

            if (Steps.Count == 0)
            {
                if (!IsWalking)
                {
                    SetAnimation(0xFF);
                }

                LastStepTime = Time.Ticks;
            }

            Direction moveDir = DirectionHelper.CalculateDirection(endX, endY, x, y);
            var step = new Step { Arrival = Time.Ticks };

            if (Serial != World.Player)
            {
                if (moveDir == Direction.NONE)
                {
                    // A facing-turn neither defines the cadence nor restarts the clock.
                    _turnSinceLastStep = true;
                }
                else
                {
                    SampleCadence(Time.Ticks);
                }
            }

            if (moveDir != Direction.NONE)
            {
                if (moveDir != endDir)
                {
                    step.X = endX;
                    step.Y = endY;
                    step.Z = endZ;
                    step.Direction = (byte)moveDir;
                    step.Run = run;
                    Steps.AddToBack(step);
                }

                step.X = x;
                step.Y = y;
                step.Z = z;
                step.Direction = (byte)moveDir;
                step.Run = run;
                Steps.AddToBack(step);
            }

            if (moveDir != direction)
            {
                step.X = x;
                step.Y = y;
                step.Z = z;
                step.Direction = (byte)direction;
                step.Run = run;
                Steps.AddToBack(step);
            }

            return true;
        }

        internal void GetEndPosition(out int x, out int y, out sbyte z, out Direction dir)
        {
            if (Steps.Count == 0)
            {
                x = X;
                y = Y;
                z = Z;
                dir = Direction;
            }
            else
            {
                ref Step step = ref Steps.Back();
                x = step.X;
                y = step.Y;
                z = step.Z;
                dir = (Direction)step.Direction;
            }
        }

        public void SetAnimation(
            byte id,
            byte interval = 0,
            byte frameCount = 0,
            ushort repeatCount = 0,
            bool repeat = false,
            bool forward = false,
            bool fromServer = false
        )
        {
            _animationGroup = id;
            AnimIndex = (byte)(forward ? 0 : frameCount);
            _animationInterval = interval;
            AnimationFrameCount = (byte)(forward ? 0 : frameCount);
            _animationRepeateMode = repeatCount;
            _animationRepeatModeCount = repeatCount;
            _animationRepeat = repeat;
            _isAnimationForwardDirection = forward;
            AnimationFromServer = fromServer;
            LastAnimationChangeTime = Time.Ticks;

            CalculateRandomIdleTime();
        }

        public void SetIdleAnimation()
        {
            CalculateRandomIdleTime();

            if (!IsMounted && !InWarMode && ExecuteAnimation)
            {
                AnimIndex = 0;
                AnimationFrameCount = 0;
                _animationInterval = 1;
                _animationRepeateMode = 1;
                _animationRepeatModeCount = 1;
                _isAnimationForwardDirection = true;
                _animationRepeat = false;
                AnimationFromServer = true;

                ushort graphic = GetGraphicForAnimation();

                Renderer.Animations.Animations animations = Client.Game.UO.Animations;
                if (graphic >= animations.MaxAnimationCount)
                {
                    return;
                }

                //byte action = 0;
                //ushort hue = 0;

                //Client.Game.UO.Animations.ReplaceAnimationValues(
                //    ref graphic,
                //    ref action,
                //    ref hue,
                //    out var useUOP
                //);

                AnimationGroupsType type = animations.GetAnimType(graphic);
                AnimationFlags  flags = animations.GetAnimFlags(graphic);
                AnimationGroups animGroup = AnimationGroups.None;

                bool isLowExtended = false;

                if ((flags & AnimationFlags.CalculateOffsetLowGroupExtended) != 0)
                {
                    isLowExtended = true;
                    type = AnimationGroupsType.Monster;
                }
                else if ((flags & AnimationFlags.CalculateOffsetByLowGroup) != 0)
                {
                    type = AnimationGroupsType.Animal;
                }

                switch (type)
                {
                    case AnimationGroupsType.SeaMonster:
                    case AnimationGroupsType.Monster:
                        animGroup = AnimationGroups.High;

                        break;

                    case AnimationGroupsType.Animal:
                        animGroup = AnimationGroups.Low;

                        break;

                    case AnimationGroupsType.Human:
                    case AnimationGroupsType.Equipment:
                        animGroup = AnimationGroups.People;

                        break;
                }

                if (animGroup == 0)
                {
                    return;
                }

                if ((flags & AnimationFlags.UseUopAnimation) != 0)
                {
                    if (animGroup != AnimationGroups.People)
                    {
                        if (InWarMode)
                        {
                            _animationGroup = 28;
                        }
                        else
                        {
                            _animationGroup = 26;
                        }

                        return;
                    }

                    if (IsGargoyle && IsFlyingAnimationEnabled)
                    {
                        if (RandomHelper.GetValue(0, 2) != 0)
                        {
                            _animationGroup = 66;
                        }
                        else
                        {
                            _animationGroup = 67;
                        }

                        return;
                    }
                }

                int first_value = RandomHelper.GetValue(0, 2);

                byte original_value = _animationGroup;

                _animationGroup = _animationIdle[(byte)animGroup - 1, first_value];

                if (isLowExtended && _animationGroup == 18)
                {
                    if (
                        !animations.AnimationExists(graphic, 18)
                        && animations.AnimationExists(graphic, 17)
                    )
                    {
                        _animationGroup = GetReplacedObjectAnimation(graphic, 17);
                    }
                    else
                    {
                        _animationGroup = 1;
                    }
                }

                if (!animations.AnimationExists(graphic, _animationGroup))
                {
                    if (first_value == 0)
                    {
                        first_value = 1;
                    }
                    else
                    {
                        first_value = 0;
                    }

                    _animationGroup = _animationIdle[(byte)animGroup - 1, first_value];

                    if (!animations.AnimationExists(graphic, _animationGroup))
                    {
                        SetAnimation(original_value);
                    }
                }
            }
        }

        private bool NoIterateAnimIndex() => !ExecuteAnimation
                || (LastStepTime > Time.Ticks - Constants.WALKING_DELAY && Steps.Count == 0);

        private void ProcessFootstepsSound()
        {
            if (
                (ProfileManager.GlobalSettings == null || ProfileManager.GlobalSettings.EnableFootstepsSound)
                && IsHuman
                && !IsHidden
                && !IsDead
                && !IsFlying
            )
            {
                if (Steps.Count != 0 && LastStepSoundTime < Time.Ticks)
                {
                    ref Step step = ref Steps.Back();

                    int incID = StepSoundOffset;
                    int soundID = 0x012B;
                    int delaySound = 400;

                    if (IsMounted)
                    {
                        if (step.Run)
                        {
                            soundID = 0x0129;
                            delaySound = 150;
                        }
                        else
                        {
                            incID = 0;
                            delaySound = 350;
                        }
                    }

                    delaySound = delaySound * 13 / 10;

                    soundID += incID;

                    StepSoundOffset = (incID + 1) % 2;

                    Client.Game.Audio.PlaySoundWithDistance(World, soundID, step.X, step.Y);
                    LastStepSoundTime = Time.Ticks + delaySound;
                }
            }
        }

        public override void ProcessAnimation(bool evalutate = false)
        {
            ProcessSteps(out byte dir, evalutate);
            ProcessFootstepsSound();

            if (LastAnimationChangeTime >= Time.Ticks || NoIterateAnimIndex())
            {
                return;
            }

            Renderer.Animations.Animations animations = Client.Game.UO.Animations;

            ushort id = GetGraphicForAnimation();
            byte action = GetGroupForAnimation(this, id, true);

            bool mirror = false;
            animations.GetAnimDirection(ref dir, ref mirror);
            int currentDelay = Constants.CHARACTER_ANIMATION_DELAY;

            if (id < animations.MaxAnimationCount && dir < 5)
            {
                Span<Renderer.SpriteInfo> frames = animations.GetAnimationFrames(
                    id,
                    action,
                    dir,
                    out _,
                    out _
                );

                if (frames.Length != 0)
                {
                    int fc = frames.Length;

                    int frameIndex =
                        AnimIndex
                        + (AnimationFromServer && !_isAnimationForwardDirection ? -1 : 1);

                    if (AnimationFromServer)
                    {
                        currentDelay += currentDelay * (_animationInterval + 1);

                        if (AnimationFrameCount == 0)
                        {
                            AnimationFrameCount = (byte)fc;
                        }
                        else
                        {
                            fc = AnimationFrameCount;
                        }

                        if (_isAnimationForwardDirection && frameIndex >= fc)
                        {
                            frameIndex = 0;
                        }
                        else if (!_isAnimationForwardDirection && frameIndex < 0)
                        {
                            if (fc == 0)
                            {
                                frameIndex = 0;
                            }
                            else
                            {
                                frameIndex = (byte)(frames.Length - 1);
                            }
                        }
                        else
                        {
                            goto SKIP;
                        }

                        if (_animationRepeateMode == 0) // play animation infinite time
                        {
                            goto SKIP;
                        }

                        if (--_animationRepeateMode > 0) // play animation n times
                        {
                            goto SKIP;
                        }

                        if (_animationRepeat)
                        {
                            _animationRepeatModeCount = _animationRepeateMode;

                            _animationRepeat = false;
                        }
                        else
                        {
                            SetAnimation(0xFF);
                        }

                    SKIP:
                        ;
                    }
                    else
                    {
                        if (frameIndex >= fc)
                        {
                            frameIndex = 0;

                            if ((Serial & 0x80000000) != 0)
                            {
                                World.CorpseManager.Remove(0, Serial);
                                World.RemoveMobile(Serial);
                            }
                        }
                    }

                    AnimIndex = (byte)(frameIndex % frames.Length);
                }
                else if ((Serial & 0x80000000) != 0)
                {
                    World.CorpseManager.Remove(0, Serial);
                    World.RemoveMobile(Serial);
                }
            }
            else if ((Serial & 0x80000000) != 0)
            {
                World.CorpseManager.Remove(0, Serial);
                World.RemoveMobile(Serial);
            }

            LastAnimationChangeTime = Time.Ticks + currentDelay;
        }

        // A real move waiting behind the in-flight step; facing-turns share a tile and do not count.
        private bool HasMoveQueuedBehind()
        {
            int prevX = Steps[0].X;
            int prevY = Steps[0].Y;

            for (int i = 1; i < Steps.Count; i++)
            {
                Step s = Steps[i];

                if (s.X != prevX || s.Y != prevY)
                {
                    return true;
                }
            }

            return false;
        }

        public void ProcessSteps(out byte dir, bool evalutate = false)
        {
            dir = (byte)Direction;
            dir &= 7;

            if (Steps.Count != 0 && !IsDestroyed)
            {
                ref Step step = ref Steps.Front();
                dir = (byte)(step.Direction & 7);

                if (evalutate)
                {
                    if (AnimationFromServer)
                    {
                        SetAnimation(0xFF);
                    }

                    int delay = (int)Time.Ticks - (int)LastStepTime;
                    bool actuallyMounted = IsActuallyMounted;
                    bool run = step.Run;

                    // The duration is fixed when the step reaches the front of the queue; a
                    // later packet must never move an in-flight sprite.
                    if (step.Duration == 0)
                    {
                        int nominal = MovementSpeed.TimeToCompleteMovement(run, actuallyMounted);

                        if (Serial == World.Player || StepInterval <= 0)
                        {
                            step.Duration = nominal;
                        }
                        else
                        {
                            // Render at the server's pace up to the cap; slower paces keep the
                            // step-then-stand look.
                            int cap = (int)(MovementSpeed.TimeToCompleteMovement(false, actuallyMounted) * MovementSpeed.RENDER_CAP_WALK_MULTIPLIER);
                            int cadence = Math.Min(StepInterval, cap);

                            // On time means ending when the next packet is due: the cadence less
                            // how late this step's clock started after its packet arrived (the
                            // clock starts at arrival when the queue was empty, else at the previous
                            // step's end). A move already queued behind it is a full period of
                            // deficit. Never faster than double speed.
                            int late = Math.Max((int)LastStepTime - (int)step.Arrival, 0);
                            int deficit = late + (HasMoveQueuedBehind() ? cadence : 0);
                            step.Duration = Math.Max(Math.Max(cadence - deficit, cadence / 2), MovementSpeed.STEP_DELAY_MIN);
                        }
                    }

                    int maxDelay = Math.Max(step.Duration - (int)Client.Game.FrameDelay[1], 1);

                    bool removeStep = delay >= maxDelay;
                    bool directionChange = false;

                    if (X != step.X || Y != step.Y)
                    {
                        bool badStep = false;

                        if (Offset.X == BoatOffset.X && Offset.Y == BoatOffset.Y)
                        {
                            int absX = Math.Abs(X - step.X);
                            int absY = Math.Abs(Y - step.Y);

                            badStep = absX > 1 || absY > 1 || absX + absY == 0;

                            if (!badStep)
                            {
                                absX = X;
                                absY = Y;

                               Pathfinder.GetNewXY((byte)(step.Direction & 7), ref absX, ref absY);

                                badStep = absX != step.X || absY != step.Y;
                            }
                        }

                        if (badStep)
                        {
                            removeStep = true;
                        }
                        else
                        {
                            float steps = maxDelay / (float)Constants.CHARACTER_ANIMATION_DELAY;
                            float x = delay / (float)Constants.CHARACTER_ANIMATION_DELAY;
                            float y = x;
                            if (steps > 0)
                            {
                                Offset.Z = (sbyte)((step.Z - Z) * x * (4.0f / steps)) + BoatOffset.Z;
                                MovementSpeed.GetPixelOffset(step.Direction, ref x, ref y, steps);
                            }
                            Offset.X = (sbyte)x + BoatOffset.X;
                            Offset.Y = (sbyte)y + BoatOffset.Y;
                        }
                    }
                    else
                    {
                        directionChange = true;
                        removeStep = true;
                    }

                    if (removeStep)
                    {
                        if (Serial == World.Player)
                        {
                            //if (Position.X != step.X || Position.Y != step.Y || Position.Z != step.Z)
                            //{
                            //}

                            if (Z - step.Z >= 22)
                            {
                                // oUCH!!!!
                                AddMessage(MessageType.Label, TazLang.Get("ouch"), TextType.CLIENT);
                            }

                            if (
                                World.Player.Walker.StepInfos[
                                    World.Player.Walker.CurrentWalkSequence
                                ].Accepted
                            )
                            {
                                int sequence = World.Player.Walker.CurrentWalkSequence + 1;

                                if (sequence < World.Player.Walker.StepsCount)
                                {
                                    int count = World.Player.Walker.StepsCount - sequence;

                                    // Use Array.Copy for more efficient struct copying
                                    Array.Copy(
                                        World.Player.Walker.StepInfos,
                                        sequence,
                                        World.Player.Walker.StepInfos,
                                        sequence - 1,
                                        count
                                    );
                                }

                                World.Player.Walker.StepsCount--;
                            }
                            else
                            {
                                World.Player.Walker.CurrentWalkSequence++;
                            }
                        }

                        X = (ushort)step.X;
                        Y = (ushort)step.Y;
                        Z = step.Z;

                        if (World.InGame && Serial == World.Player)
                        {
                            World.Player.CloseRangedGumps();
                        }

                        Direction = (Direction)step.Direction;
                        IsRunning = step.Run;
                        Offset = BoatOffset;

                        if (Steps.Count != 0)
                        {
                            Steps.RemoveFromFront();
                        }

                        CalculateRandomIdleTime();

                        if (directionChange)
                        {
                            LastStepTime = Time.Ticks;
                            ProcessSteps(out dir, evalutate);

                            return;
                        }

                        UpdateScreenPosition();

                        if (TNext != null || TPrevious != null)
                        {
                            AddToTile();
                        }

                        World.BoatMovingManager.RefreshDeckOffset(this);
                        LastStepTime = Time.Ticks;
                    }

                    UpdateTextCoordsV();
                }
            }
        }

        public bool TryGetSittingInfo(out AnimationsLoader.SittingInfoData data)
        {
            ushort result = 0;

            if (
                IsHuman
                && !IsMounted
                && !IsFlying
                && !TestStepNoChangeDirection(this, GetGroupForAnimation(this, isParent: true))
            )
            {
                GameObject start = this;

                while (start?.TPrevious != null)
                {
                    start = start.TPrevious;
                }

                while (start != null && result == 0)
                {
                    if (
                        (start is Item || start is Static || start is Multi)
                        && Math.Abs(Z - start.Z) <= 1
                    )
                    {
                        if (ChairTable.Table.TryGetValue(start.Graphic, out data))
                        {
                            return true;
                        }
                    }

                    start = (GameObject)start.TNext;
                }
            }

            data = AnimationsLoader.SittingInfoData.Empty;
            return false;
        }

        public override void UpdateTextCoordsV()
        {
            if (TextContainer == null)
            {
                return;
            }

            var last = (TextObject)TextContainer.Items;

            while (last?.Next != null)
            {
                last = (TextObject)last.Next;
            }

            if (last == null)
            {
                return;
            }

            int offY = NameOverheadGump.CurrentHeight + NameOverheadTextExtraHeight;

            bool health = ProfileManager.CurrentProfile.ShowMobilesHP;
            int alwaysHP = ProfileManager.CurrentProfile.MobileHPShowWhen;
            int mode = ProfileManager.CurrentProfile.MobileHPType;

            bool hitsShown = health
                && HitsTexture != null
                && mode != 1
                && (alwaysHP >= 1 && Hits != HitsMax || alwaysHP == 0);

            if (TryGetOverheadTextBottom(hitsShown, out int textBottomY))
            {
                // The bottom already clears the nameplate, so no space is reserved for it. Reserving it and moving the
                // anchor down to compensate only cancels out at zoom 1: overheads drawn unscaled rebuild their anchor
                // from that offset and slide onto the nameplate when zoomed in.
                PlaceTexts(last, new Point(RealScreenPosition.X + (int)Offset.X + 22, textBottomY), 0);

                return;
            }

            Point p = RealScreenPosition;

            if (IsGargoyle && IsFlyingAnimationEnabled)
            {
                p.Y -= 22;
            }
            else if (!IsMounted)
            {
                p.Y += 22;
            }

            Client.Game.UO.Animations.GetAnimationDimensions(
                AnimIndex,
                GetGraphicForAnimation(),
                /*(byte) m.GetDirectionForAnimation()*/
                0,
                /*Mobile.GetGroupForAnimation(m, isParent:true)*/
                0,
                IsMounted,
                /*(byte) m.AnimIndex*/
                0,
                out _,
                out int centerY,
                out _,
                out int height
            );

            // height/centerY change every animation frame and bounce the text; smooth the anchor so it glides instead of jumping.
            int targetAnimOffset = height + centerY + 8;
            int smoothedAnimOffset = _textAnimSmoother.Step(targetAnimOffset);

            p.X += (int)Offset.X + 22;
            p.Y += (int)(Offset.Y - Offset.Z - smoothedAnimOffset);
            // Removed Camera.WorldToScreen() - text is now transformed by worldRTMatrix during rendering

            if (ObjectHandlesStatus == ObjectHandlesStatus.DISPLAYING)
            {
                p.Y -= Constants.OBJECT_HANDLES_GUMP_HEIGHT;
            }

            if (hitsShown)
            {
                p.Y -= HitsTexture.Height;
            }

            PlaceTexts(last, p, offY);
        }

        /// <summary>
        /// Stacks the overhead texts upward from <paramref name="anchor"/>, newest at the bottom.
        /// </summary>
        /// <param name="last">Newest text; earlier ones are reached through <c>Previous</c>.</param>
        /// <param name="anchor">World point the texts are centered on and stacked up from.</param>
        /// <param name="offY">Space already taken above the anchor before the first text.</param>
        private void PlaceTexts(TextObject last, Point anchor, int offY)
        {
            for (; last != null; last = (TextObject)last.Previous)
            {
                if (last.TextBox != null && !last.TextBox.IsDisposed)
                {
                    if (offY == 0 && last.Time < Time.Ticks)
                    {
                        continue;
                    }

                    last.OffsetY = offY;
                    offY += last.TextBox.Height;

                    last.RealScreenPosition.X = anchor.X - (last.TextBox.Width >> 1);
                    last.RealScreenPosition.Y = anchor.Y - offY;
                }
            }

            FixTextCoordinatesInScreen();
        }

        public override void CheckGraphicChange(byte animIndex = 0)
        {
            switch (Graphic)
            {
                case 0x0190:
                case 0x0192:
                    {
                        IsFemale = false;
                        Race = RaceType.HUMAN;

                        break;
                    }

                case 0x0191:
                case 0x0193:
                    {
                        IsFemale = true;
                        Race = RaceType.HUMAN;

                        break;
                    }

                case 0x025D:
                case 0x025F:
                    {
                        IsFemale = false;
                        Race = RaceType.ELF;

                        break;
                    }

                case 0x025E:
                case 0x0260:
                    {
                        IsFemale = true;
                        Race = RaceType.ELF;

                        break;
                    }

                case 0x029A:
                case 0x02B6:
                    {
                        IsFemale = false;
                        Race = RaceType.GARGOYLE;

                        break;
                    }

                case 0x029B:
                case 0x02B7:
                    {
                        IsFemale = true;
                        Race = RaceType.GARGOYLE;

                        break;
                    }
            }
        }

        private bool HumanGraphicCheck() =>
            Graphic >= 0x0190 && Graphic <= 0x0193
            || Graphic >= 0x00B7 && Graphic <= 0x00BA
            || Graphic >= 0x025D && Graphic <= 0x0260
            || Graphic == 0x029A
            || Graphic == 0x029B
            || Graphic == 0x02B6
            || Graphic == 0x02B7
            || Graphic == 0x03DB
            || Graphic == 0x03DF
            || Graphic == 0x03E2
            || Graphic == 0x02E8
            || Graphic == 0x02E9
            || Graphic == 0x04E5;

        private bool GargoyleGraphicCheck() =>
            Client.Game.UO.Version >= ClientVersion.CV_7000
            && (Graphic == 666 || Graphic == 667 || Graphic == 0x02B7 || Graphic == 0x02B6);

        public override void Destroy()
        {
            uint serial = Serial & 0x3FFFFFFF;

            ClearSteps();
            World?.BoatMovingManager?.RemoveEntity(serial);
            Array.Clear(_equippedLayers, 0, _equippedLayers.Length);
            _deathCorpse = null;

            base.Destroy();

            if (!(this is PlayerMobile))
            {
                UIManager.ForEach<PaperDollGump>(g => g.Dispose(), serial);
                UIManager.ForEach<ModernPaperdoll>(g => g.Dispose(), serial);

                //_pool.ReturnOne(this);
            }

            _nameText?.Dispose();
        }

        public struct Step
        {
            public int X,
                Y;
            public sbyte Z;
            public byte Direction;
            public bool Run;
            public uint Arrival;
            public int Duration;
        }
    }
}
