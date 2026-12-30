using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using Timer = System.Timers.Timer;

namespace ClassicUO.Game.Managers.SpellVisualRange
{
    using Utility.Logging;

    public class SpellVisualRangeManager
    {
        public static SpellVisualRangeManager Instance => instance ??= new SpellVisualRangeManager();

        public Vector2 LastCursorTileLoc { get; set; } = Vector2.Zero;
        public DateTime LastSpellTime { get; private set; } = DateTime.Now;
        public Dictionary<int, SpellRangeInfo> SpellRangeCache => spellRangeCache;

        private SpellVisualRangeConfig config;
        private string overridePath = Path.Combine(ProfileManager.ProfilePath ?? "", "SpellVisualRange.json");

        private Dictionary<int, SpellRangeInfo> spellRangeCache = new();
        private Dictionary<int, SpellRangeInfo> spellRangeOverrideCache = new();
        private Dictionary<string, SpellRangeInfo> spellRangePowerWordCache = new();

        private bool loaded = false;
        private static SpellVisualRangeManager instance;

        private bool isCasting { get; set; } = false;
        private SpellRangeInfo currentSpell { get; set; }
        private bool frozenBySpell = false;
        private bool asyncPreTargetActive = false;
        private DateTime asyncPreTargetDeadline = DateTime.MinValue;

        // Set once the server's target cursor has been seen for the current cast, so a spell that
        // expects a cursor can hold its cast state through the packet round trip but still clear once
        // that cursor closes. Reset on every cast start/end.
        private bool sawTargetCursor = false;

        /// <summary>
        /// Monotonic tick of the last time the server reported a cast failure (a <see cref="stopAtClilocs"/>
        /// message: concentration disturbed, insufficient mana/reagents, frozen, etc.). Consumers can compare
        /// this against when they issued a cast to know it genuinely failed — vs. a benign casting-flag drop —
        /// and react immediately instead of waiting out a timeout.
        /// </summary>
        public long LastCastFailedTick { get; private set; }

        /// <summary>
        /// An instance of a cast timer bar. May be null, depending on profile settings
        /// </summary>
        private static CastTimerProgressBar _castTimerBar;

        //Taken from Dust client
        private static readonly int[] stopAtClilocs = new int[]
        {
            500641,     // Your concentration is disturbed, thus ruining thy spell.
            502625,     // Insufficient mana. You must have at least ~1_MANA_REQUIREMENT~ Mana to use this spell.
            502630,     // More reagents are needed for this spell.
            500946,     // You cannot cast this in town!
            500015,     // You do not have that spell
            502643,     // You can not cast a spell while frozen.
            1061091,    // You cannot cast that spell in this form.
            502644,     // You have not yet recovered from casting a spell.
            1072060,    // You cannot cast a spell while calmed.
        };

        private World World;

        private SpellVisualRangeManager()
        {
            World = Client.Game.UO.World;
            Load();
        }

        // Cast starts and failures mutate the same casting state, so they must be applied in the
        // order the server sent them: a start handed off to a worker thread (the previous Task.Run)
        // could land after the failure for that same cast and re-apply its freeze. Both transitions
        // go through the main-thread FIFO queue, keeping them serialized on the main thread.
        private static void DispatchCastTransition(Action transition) =>
            MainThreadQueue.EnqueueAction(transition);

        private void OnRawMessageReceived(object sender, MessageEventArgs e) =>
            DispatchCastTransition(() =>
            {
                if (loaded && e.Parent != null && ReferenceEquals(e.Parent, World.Player))
                    if (spellRangePowerWordCache.TryGetValue(e.Text.Trim(), out SpellRangeInfo spell))
                    {
                        // With client-side cast begin the same cast is already tracked; keep its original
                        // start time and avoid a second begin event when the server echoes the power words.
                        if (!isCasting || currentSpell?.ID != spell.ID) SetCasting(spell);
                    }
            });

        public void OnClilocReceived(int cliloc)
        {
            if (!stopAtClilocs.Contains(cliloc))
                return;

            DispatchCastTransition(() =>
            {
                // Record the failure regardless of our isCasting flag: a damage packet may have
                // already cleared isCasting before this disrupt cliloc arrives (packet ordering),
                // and consumers still need to know the cast just failed.
                LastCastFailedTick = ClassicUO.Time.Ticks;
                if (isCasting) ClearCasting(true);
                else StopAsyncPreTarget();
            });
        }

        private void SetCasting(SpellRangeInfo spell)
        {
            if (World?.Player == null) return;

            StopAsyncPreTarget();

            LastSpellTime = DateTime.Now;
            currentSpell = spell;
            isCasting = true;
            sawTargetCursor = false;

            if (currentSpell != null && currentSpell.FreezeCharacterWhileCasting)
            {
                frozenBySpell = true;
                World.Player.Flags |= Flags.Frozen;
            }

            World.Player.IsCasting = true;

            if (ShouldStartAsyncPreTarget(spell))
            {
                World.TargetManager.ShowPreTargetCursor(GetSpellTargetType(spell));
                asyncPreTargetActive = true;
                asyncPreTargetDeadline = LastSpellTime + TimeSpan.FromSeconds(spell.MaxDuration);
            }

            EventSink.InvokeSpellCastBegin(spell.ID);
        }

        private bool ShouldStartAsyncPreTarget(SpellRangeInfo spell)
        {
            Profile profile = ProfileManager.CurrentProfile;
            if (profile == null || !profile.EnableSpellIndicators || !profile.AsyncSpellTargeting) return false;
            if (spell == null || !spell.ExpectTargetCursor) return false;
            return World?.TargetManager != null && !World.TargetManager.IsTargeting;
        }

        private static TargetType GetSpellTargetType(SpellRangeInfo spell)
        {
            SpellDefinition definition = SpellDefinition.FullIndexGetSpell(spell.ID);
            return definition != null && definition != SpellDefinition.EmptySpell ? definition.TargetType : TargetType.Neutral;
        }

        public void ClearCasting(bool clearPreTargeting = false)
        {
            if (clearPreTargeting) StopAsyncPreTarget();

            isCasting = false;
            currentSpell = null;
            LastSpellTime = DateTime.MinValue;
            sawTargetCursor = false;

            if (World?.Player != null)
            {
                // Only release the freeze this manager applied: Flags.Frozen also models server-side
                // paralysis, so clearing it unconditionally silently un-paralyzes the player.
                if (frozenBySpell) World.Player.Flags &= ~Flags.Frozen;
                World.Player.IsCasting = false;
            }

            frozenBySpell = false;

            EventSink.InvokeSpellCastEnd();
        }

        public SpellRangeInfo GetCurrentSpell() => currentSpell;

        /// <summary>
        /// Records that the server's target request arrived for the current cast
        /// </summary>
        public void OnServerTargetCursorReceived()
        {
            if (isCasting) sawTargetCursor = true;
        }

        private void StopAsyncPreTarget()
        {
            World?.TargetManager?.ClearPreTargeting();
            asyncPreTargetActive = false;
            asyncPreTargetDeadline = DateTime.MinValue;
        }

        /// <summary>
        /// Reconciles the client-side async pre-target cursor with the current cast, expires it when the
        /// spell's configured max duration passes, and completes casts whose server cursor was consumed
        /// </summary>
        public void Update()
        {
            if (!loaded) return;

            if (asyncPreTargetActive)
            {
                bool preTargetPending = World.TargetManager.IsPreTargeting || World.TargetManager.HasPreTargetSelection;

                if (!preTargetPending)
                {
                    // The server cursor superseded it or the player cancelled the cursor.
                    asyncPreTargetActive = false;
                    asyncPreTargetDeadline = DateTime.MinValue;
                }
                else if (DateTime.Now >= asyncPreTargetDeadline)
                {
                    StopAsyncPreTarget();
                    if (isCasting) ClearCasting();
                }
            }

            if (isCasting)
            {
                SpellRangeInfo spell = currentSpell;
                if (spell != null && sawTargetCursor && !(World.TargetManager.IsTargeting && !World.TargetManager.IsPreTargeting))
                    IsCastingWithoutTarget(spell);
            }
        }

        /// <summary>
        /// Starts tracking a cast as soon as the client sends the cast packet, rather than waiting for the
        /// server's power-word message. Does nothing when the option is disabled or the spell has no
        /// indicator entry.
        /// </summary>
        /// <param name="spellIndex">The spell ID sent to the server.</param>
        public void BeginCastingFromClient(int spellIndex)
        {
            if (!loaded || ProfileManager.CurrentProfile?.BeginSpellIndicatorOnCast != true) return;

            if (spellRangeCache.TryGetValue(spellIndex, out SpellRangeInfo spell)) SetCasting(spell);
        }

        #region Load and unload

        public void OnSceneLoad()
        {
            EventSink.RawMessageReceived += OnRawMessageReceived;

            // Register a settings listener so we can dynamically enable/disable the spell progress bar
            ProfileManager.CurrentProfilePropertyChanged += UpdateSpellProgressBarPresence;
            UpdateSpellProgressBarPresence(null, new PropertyChangedEventArgs(nameof(Profile.EnableSpellIndicators)));
        }

        public void OnSceneUnload()
        {
            EventSink.RawMessageReceived -= OnRawMessageReceived;

            // Remove settings listener. Leave gump destruction to UI Mgr. disposal.
            ProfileManager.CurrentProfilePropertyChanged -= UpdateSpellProgressBarPresence;

            instance = null;

        }
        #endregion

        /// <summary>
        /// Adds/removes the spell progress bar, depending on current configuration
        /// </summary>
        /// <param name="sender">The event's source; Effectivly always null</param>
        /// <param name="e">The event args. Used to ignore irrelevant updates</param>
        private void UpdateSpellProgressBarPresence(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(Profile.EnableSpellIndicators))
                return;

            if (ProfileManager.CurrentProfile?.EnableSpellIndicators != true)
            {
                _castTimerBar?.Dispose();
                _castTimerBar = null;
                return;
            }

            if (_castTimerBar is { IsDisposed: false })
                return;

            _castTimerBar = new CastTimerProgressBar(World);
            UIManager.Add(_castTimerBar, false);
        }

        public bool IsTargetingAfterCasting()
        {
            if (!loaded || !isCasting || ProfileManager.CurrentProfile == null || !ProfileManager.CurrentProfile.EnableSpellIndicators) return false;

            // currentSpell is mutated from background threads (cast begin/end messages), so snapshot it
            // once: the earlier null-check and the derefs below must not race with ClearCasting.
            SpellRangeInfo spell = currentSpell;
            if (spell == null) return false;

            if (World.TargetManager.IsTargeting && !World.TargetManager.IsPreTargeting)
            {
                sawTargetCursor = true;

                return LastSpellTime + TimeSpan.FromSeconds(spell.MaxDuration) > DateTime.Now;
            }

            if ((spell.ShowCastRangeDuringCasting || World.TargetManager.IsPreTargeting) && IsCastingWithoutTarget(spell)
                && LastSpellTime + TimeSpan.FromSeconds(spell.MaxDuration) > DateTime.Now)
                return true;

            return false;
        }

        /// <summary>
        /// Whether the cursor indicator — the <see cref="SpellRangeInfo.CursorSize" /> area, or the line
        /// through the cursor for <see cref="SpellRangeInfo.IsLinear" /> spells — should tint this frame.
        /// It is independent of the range indicator: it shows from the start of the cast until the target
        /// cursor closes or the cast is cleared, regardless of <see cref="SpellRangeInfo.ShowCastRangeDuringCasting" />.
        /// </summary>
        public bool IsCursorIndicatorActive()
        {
            if (!loaded || !isCasting || ProfileManager.CurrentProfile == null || !ProfileManager.CurrentProfile.EnableSpellIndicators) return false;

            SpellRangeInfo spell = currentSpell;
            if (spell == null || spell.CursorSize <= 0) return false;

            if (World.TargetManager.IsTargeting && !World.TargetManager.IsPreTargeting) sawTargetCursor = true;

            return LastSpellTime + TimeSpan.FromSeconds(spell.MaxDuration) > DateTime.Now;
        }

        /// <summary>
        /// Whether either indicator is active. Callers use this to skip the per-tile hue work when nothing
        /// is shown; <see cref="ProcessHueForTile" /> decides which indicator applies to a given tile.
        /// </summary>
        public bool ShouldShowSpellIndicators() => IsTargetingAfterCasting() || IsCursorIndicatorActive();

        public bool IsCastingWithoutTarget()
        {
            if (!loaded || !isCasting || (World.TargetManager.IsTargeting && !World.TargetManager.IsPreTargeting) || ProfileManager.CurrentProfile == null || !ProfileManager.CurrentProfile.EnableSpellIndicators) return false;

            SpellRangeInfo spell = currentSpell;
            return spell != null && spell.CastTime > 0 && IsCastingWithoutTarget(spell);
        }

        private bool IsCastingWithoutTarget(SpellRangeInfo spell)
        {
            // The server sends the target cursor a round trip after the cast animation ends. Without the
            // bridge for spells that expect a cursor, this per-frame poll clears the cast during that gap
            // and the indicator vanishes the instant the cursor arrives. Once the cursor has been seen the
            // normal cast-time check resumes, so the state still clears when that cursor closes.
            if (LastSpellTime + TimeSpan.FromSeconds(spell.MaxDuration) > DateTime.Now
                && (LastSpellTime + TimeSpan.FromSeconds(spell.CastTime) > DateTime.Now
                    || (spell.ExpectTargetCursor && !sawTargetCursor)))
                return true;

            // The cast window elapsed and no target cursor is pending. No packet marks a *successful*
            // cast, so this poll is the only place it ends; ClearCasting also drops
            // PlayerMobile.IsCasting, which otherwise stayed true until the next cast or HP change.
            ClearCasting(true);
            return false;
        }

        public ushort ProcessHueForTile(ushort hue, GameObject o)
        {
            if (!loaded) return hue;

            // Snapshot once: casts begin/end on other threads and must not race the derefs below.
            SpellRangeInfo spell = currentSpell;
            if (spell == null) return hue;

            // Range indicator: full cast-range tint while targeting (or opted into during the cast).
            if (IsTargetingAfterCasting() && spell.CastRange > 0 && o.Distance <= spell.CastRange) hue = spell.Hue;

            // Cursor indicator: separate lifetime from the range indicator.
            if (IsCursorIndicatorActive() && o.DistanceFrom(LastCursorTileLoc) < spell.CursorSize)
            {
                if (spell.IsLinear)
                {
                    if (GetDirection(new Vector2(World.Player.X, World.Player.Y), LastCursorTileLoc) == SpellDirection.EastWest)
                    { //X
                        if (o.Y == LastCursorTileLoc.Y) hue = spell.CursorHue;
                    }
                    else
                    { //Y
                        if (o.X == LastCursorTileLoc.X) hue = spell.CursorHue;
                    }
                }
                else
                    hue = spell.CursorHue;
            }

            return hue;
        }

        private static SpellDirection GetDirection(Vector2 from, Vector2 to)
        {
            int dx = (int)(from.X - to.X);
            int dy = (int)(from.Y - to.Y);
            int rx = (dx - dy) * 44;
            int ry = (dx + dy) * 44;

            if (rx >= 0 && ry >= 0)
                return SpellDirection.SouthNorth;
            else if (rx >= 0)
                return SpellDirection.EastWest;
            else if (ry >= 0)
                return SpellDirection.EastWest;
            else
                return SpellDirection.SouthNorth;
        }

        #region Save and load
        private Timer saveTimer;
        private readonly object saveLock = new();
        private volatile bool hasPendingChanges = false;
        private void Load()
        {
            spellRangeCache.Clear();
            Task.Factory.StartNew(() =>
            {
                config = SpellVisualRangeConfig.Load();

                if (config.Spells.Count > 0)
                {
                    foreach (SpellRangeInfo entry in config.Spells) spellRangeCache[entry.ID] = entry;
                    AfterLoad();
                    loaded = true;
                    return;
                }

                // No saved config yet - seed from the legacy array file, then the embedded defaults, and persist.
                if (!TryLoadLegacyFile() && !TryLoadEmbeddedDefaults())
                    CreateAndLoadDataFile();

                AfterLoad();
                loaded = true;
                PersistCache();
            });
        }

        /// <summary>Migrates the old bare-array save file (Data/Profiles/SpellVisualRange.json) into the cache.</summary>
        private bool TryLoadLegacyFile()
        {
            string legacyPath = Path.Combine(CUOEnviroment.ExecutablePath ?? "", "Data", "Profiles", "SpellVisualRange.json");

            if (!File.Exists(legacyPath))
                return false;

            try
            {
                SpellRangeInfo[] fileData = JsonSerializer.Deserialize(File.ReadAllText(legacyPath), SpellRangeInfoJsonContext.Default.SpellRangeInfoArray);

                if (fileData == null || fileData.Length == 0)
                    return false;

                foreach (SpellRangeInfo entry in fileData) spellRangeCache[entry.ID] = entry;
                return true;
            }
            catch (Exception e)
            {
                Log.Error(e.ToString());
                return false;
            }
        }

        /// <summary>Seeds the cache from the embedded default indicator config.</summary>
        private bool TryLoadEmbeddedDefaults()
        {
            try
            {
                Assembly assembly = GetType().Assembly;
                using Stream stream = assembly.GetManifestResourceStream("ClassicUO.Game.Managers.DefaultSpellIndicatorConfig.json");
                using var reader = new StreamReader(stream);

                SpellRangeInfo[] fileData = JsonSerializer.Deserialize(reader.ReadToEnd(), SpellRangeInfoJsonContext.Default.SpellRangeInfoArray);

                if (fileData == null || fileData.Length == 0)
                    return false;

                foreach (SpellRangeInfo entry in fileData) spellRangeCache[entry.ID] = entry;
                return true;
            }
            catch (Exception e)
            {
                Log.Error(e.ToString());
                return false;
            }
        }

        private void LoadOverrides()
        {
            spellRangeOverrideCache.Clear();

            if (File.Exists(overridePath))
                try
                {
                    string data = File.ReadAllText(overridePath);
                    SpellRangeInfo[] fileData = JsonSerializer.Deserialize(data, SpellRangeInfoJsonContext.Default.SpellRangeInfoArray);

                    foreach (SpellRangeInfo entry in fileData) spellRangeOverrideCache.Add(entry.ID, entry);

                    foreach (SpellRangeInfo entry in spellRangeOverrideCache.Values)
                    {
                        if (string.IsNullOrEmpty(entry.PowerWords))
                        {
                            var spellD = SpellDefinition.FullIndexGetSpell(entry.ID);
                            if (spellD == SpellDefinition.EmptySpell) SpellDefinition.TryGetSpellFromName(entry.Name, out spellD);

                            if (spellD != SpellDefinition.EmptySpell) entry.PowerWords = spellD.PowerWords;
                        }
                        if (!string.IsNullOrEmpty(entry.PowerWords))
                        {
                            if (spellRangePowerWordCache.ContainsKey(entry.PowerWords))
                                spellRangePowerWordCache[entry.PowerWords] = entry;
                            else
                                spellRangePowerWordCache.Add(entry.PowerWords, entry);
                        }
                    }
                }
                catch (Exception e)
                {
                    Console.WriteLine(e.ToString());
                }
        }

        public bool LoadFromString(string json)
        {
            try
            {
                SpellRangeInfo[] fileData = JsonSerializer.Deserialize(json, SpellRangeInfoJsonContext.Default.SpellRangeInfoArray);

                loaded = false;
                spellRangeCache.Clear();

                foreach (SpellRangeInfo entry in fileData) spellRangeCache.Add(entry.ID, entry);
                AfterLoad();
                LoadOverrides();
                loaded = true;
                return true;
            }
            catch (Exception ex)
            {
                loaded = true;
                Console.WriteLine(ex.ToString());
                return false;
            }
        }

        private void AfterLoad()
        {
            spellRangePowerWordCache.Clear();
            foreach (SpellRangeInfo entry in spellRangeCache.Values)
            {
                if (string.IsNullOrEmpty(entry.PowerWords))
                {
                    var spellD = SpellDefinition.FullIndexGetSpell(entry.ID);

                    if (spellD is null) continue;

                    if (spellD == SpellDefinition.EmptySpell) SpellDefinition.TryGetSpellFromName(entry.Name, out spellD);

                    if (spellD != null &&  spellD != SpellDefinition.EmptySpell) entry.PowerWords = spellD.PowerWords;
                }
                if (!string.IsNullOrEmpty(entry.PowerWords)) spellRangePowerWordCache.Add(entry.PowerWords, entry);
            }
            LoadOverrides();
        }

        private void CreateAndLoadDataFile()
        {
            foreach (KeyValuePair<int, SpellDefinition> entry in SpellsMagery.GetAllSpells) spellRangeCache.TryAdd(entry.Value.ID, SpellRangeInfo.FromSpellDef(entry.Value));
            foreach (KeyValuePair<int, SpellDefinition> entry in SpellsNecromancy.GetAllSpells) spellRangeCache.TryAdd(entry.Value.ID, SpellRangeInfo.FromSpellDef(entry.Value));
            foreach (KeyValuePair<int, SpellDefinition> entry in SpellsChivalry.GetAllSpells) spellRangeCache.TryAdd(entry.Value.ID, SpellRangeInfo.FromSpellDef(entry.Value));
            foreach (KeyValuePair<int, SpellDefinition> entry in SpellsBushido.GetAllSpells) spellRangeCache.TryAdd(entry.Value.ID, SpellRangeInfo.FromSpellDef(entry.Value));
            foreach (KeyValuePair<int, SpellDefinition> entry in SpellsNinjitsu.GetAllSpells) spellRangeCache.TryAdd(entry.Value.ID, SpellRangeInfo.FromSpellDef(entry.Value));
            foreach (KeyValuePair<int, SpellDefinition> entry in SpellsSpellweaving.GetAllSpells) spellRangeCache.TryAdd(entry.Value.ID, SpellRangeInfo.FromSpellDef(entry.Value));
            foreach (KeyValuePair<int, SpellDefinition> entry in SpellsMysticism.GetAllSpells) spellRangeCache.TryAdd(entry.Value.ID, SpellRangeInfo.FromSpellDef(entry.Value));
            foreach (KeyValuePair<int, SpellDefinition> entry in SpellsMastery.GetAllSpells) spellRangeCache.TryAdd(entry.Value.ID, SpellRangeInfo.FromSpellDef(entry.Value));
        }

        public void DelayedSave()
        {
            lock (saveLock)
            {
                hasPendingChanges = true;

                // Cancel existing timer if it's running
                saveTimer?.Dispose();

                saveTimer = new Timer();
                saveTimer.Interval = 500;
                saveTimer.Elapsed += (_,_) => { PerformSave(); };
                saveTimer.Start();
            }
        }

        private void PerformSave()
        {
            lock (saveLock)
            {
                if (!hasPendingChanges)
                    return;

                hasPendingChanges = false;
            }

            PersistCache();
        }

        /// <summary>Writes the current cache to disk via the JsonSave base class (atomic + rotating backups).</summary>
        private void PersistCache()
        {
            config ??= new SpellVisualRangeConfig();
            config.Spells = spellRangeCache.Values.ToList();
            config.Save();
        }

        public void Save()
        {
            lock (saveLock)
            {
                saveTimer?.Dispose();
                if (hasPendingChanges) PerformSave();
            }
        }
        #endregion

        private enum SpellDirection
        {
            EastWest,
            SouthNorth
        }
    }
}
