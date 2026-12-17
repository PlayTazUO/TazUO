using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.GameObjects;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Game.UI.Gumps.GridHighLight
{
    public class GridHighlightData
    {
        private static GridHighlightData[] allConfigs;
        private readonly GridHighlightSetupEntry _entry;

        private static readonly Queue<uint> _queue = new();
        private static readonly HashSet<uint> _queuedItems = new();
        private static bool hasQueuedItems;

        private readonly Dictionary<string, string> _normalizeCache = new();

        public static GridHighlightData[] AllConfigs
        {
            get
            {
                if (allConfigs != null)
                    return allConfigs;

                List<GridHighlightSetupEntry> setup = GridHighlightsConfig.Current.Highlights;
                allConfigs = setup.Select(entry => new GridHighlightData(entry)).ToArray();
                return allConfigs;
            }
            set => allConfigs = value;
        }

        public bool Enabled
        {
            get => _entry.Enabled;
            set => _entry.Enabled = value;
        }

        public string Name
        {
            get => _entry.Name;
            set => _entry.Name = value;
        }

        public List<string> ItemNames
        {
            get => _entry.ItemNames;
            set => _entry.ItemNames = value;
        }

        public ushort Hue
        {
            get => _entry.Hue;
            set => _entry.Hue = value;
        }

        public Color HighlightColor
        {
            get => _entry.GetHighlightColor();
            set => _entry.SetHighlightColor(value);
        }

        public List<GridHighlightProperty> Properties
        {
            get => _entry.Properties;
            set
            {
                _entry.Properties = value;
                InvalidateCache();
            }
        }

        public bool AcceptExtraProperties
        {
            get => _entry.AcceptExtraProperties;
            set => _entry.AcceptExtraProperties = value;
        }

        public int MinimumProperty
        {
            get => _entry.MinimumProperty;
            set => _entry.MinimumProperty = value;
        }

        public int MaximumProperty
        {
            get => _entry.MaximumProperty;
            set => _entry.MaximumProperty = value;
        }

        public int MinimumMatchingProperty
        {
            get => _entry.MinimumMatchingProperty;
            set => _entry.MinimumMatchingProperty = value;
        }

        public int MaximumMatchingProperty
        {
            get => _entry.MaximumMatchingProperty;
            set => _entry.MaximumMatchingProperty = value;
        }

        public List<string> ExcludeNegatives
        {
            get => _entry.ExcludeNegatives;
            set
            {
                _entry.ExcludeNegatives = value;
                InvalidateCache();
            }
        }

        public bool Overweight
        {
            get => _entry.Overweight;
            set => _entry.Overweight = value;
        }

        public int MinimumWeight
        {
            get => _entry.MinimumWeight;
            set => _entry.MinimumWeight = value;
        }

        public int MaximumWeight
        {
            get => _entry.MaximumWeight;
            set => _entry.MaximumWeight = value;
        }

        public List<string> RequiredRarities
        {
            get => _entry.RequiredRarities;
            set
            {
                _entry.RequiredRarities = value;
                InvalidateCache();
            }
        }

        public GridHighlightSlot EquipmentSlots
        {
            get => _entry.GridHighlightSlot;
            set => _entry.GridHighlightSlot = value;
        }

        public bool LootOnMatch
        {
            get => _entry.LootOnMatch;
            set => _entry.LootOnMatch = value;
        }

        public uint DestinationContainer
        {
            get => _entry.DestinationContainer;
            set
            {
                _entry.DestinationContainer = value;
                _cachedLootEntry = null; // Invalidate cache when container changes
            }
        }

        private AutoLootManager.AutoLootConfigEntry _cachedLootEntry;

        private AutoLootManager.AutoLootConfigEntry GetLootEntry()
        {
            if (DestinationContainer == 0)
                return null;

            if (_cachedLootEntry == null || _cachedLootEntry.DestinationContainer != DestinationContainer)
            {
                _cachedLootEntry = new AutoLootManager.AutoLootConfigEntry
                {
                    DestinationContainer = DestinationContainer
                };
            }

            return _cachedLootEntry;
        }

        private List<string> _cachedNormalizedRulesExcludeNegatives;
        private List<GridHighlightPattern> _cachedRegexRulesExcludeNegatives;
        private HashSet<string> _cachedNormalizedRulesRequiredRarities;
        private List<GridHighlightPattern> _cachedRegexRulesRequiredRarities;
        private HashSet<string> _cachedNormalizedAllRarities;
        private HashSet<string> _cachedNormalizedAllProperties;
        private HashSet<string> _cachedNormalizedAllNegatives;
        private Dictionary<string, (int MinValue, bool IsOptional)> _cachedNormalizedRulesProperties;
        private List<(string Key, GridHighlightPattern Pattern, int MinValue, bool IsOptional)> _cachedRegexRulesProperties;
        private static readonly List<ItemPropertiesData> _reusableItemData = new(3);
        private static readonly List<uint> _reusableRequeueItems = new();
        private bool _cacheValid = false;

        /// <summary>Wraps a configured rule for matching and display.</summary>
        /// <param name="entry">The rule entry to wrap.</param>
        internal GridHighlightData(GridHighlightSetupEntry entry)
        {
            _entry = entry;
        }

        public void Delete()
        {
            GridHighlightsConfig.Current.Highlights.Remove(_entry);
            GridHighlightsConfig.Current.Save();
            allConfigs = null;
        }

        public void Move(bool up)
        {
            List<GridHighlightSetupEntry> list = GridHighlightsConfig.Current.Highlights;
            int index = list.IndexOf(_entry);
            if (index == -1) return; // Not found

            // Prevent moving out of bounds
            if (up && index == 0) return;
            if (!up && index == list.Count - 1) return;

            list.RemoveAt(index);
            list.Insert(up ? index - 1 : index + 1, _entry);
            GridHighlightsConfig.Current.Save();
        }

        public static void Unload()
        {
            allConfigs = null;
            _queue.Clear();
            _queuedItems.Clear();
            hasQueuedItems = false;
        }

        public static void ProcessItemOpl(World world, Item item)
        {
            if (item.HighlightChecked) return;

            ProcessItemOpl(world, item.Serial);
        }


        public static void ProcessItemOpl(World world, uint serial)
        {
            // Only queue items if the server supports tooltips
            if (!world.ClientFeatures.TooltipsEnabled)
                return;

            // Check if already queued to avoid duplicates
            if (!_queuedItems.Add(serial))
                return;

            // Enqueue for processing - validation happens in ProcessQueue
            _queue.Enqueue(serial);
            hasQueuedItems = true;
        }

        /// <summary>Checks queued items with available OPL data and stores every matching rule color.</summary>
        /// <param name="World">The world containing queued items.</param>
        public static void ProcessQueue(World World)
        {
            if (!hasQueuedItems)
                return;

            _reusableItemData.Clear();
            _reusableRequeueItems.Clear();

            for (int i = 0; i < 3 && _queue.Count > 0; i++)
            {
                uint ser = _queue.Dequeue();

                // Check if item still exists
                if (!World.Items.TryGetValue(ser, out Item item))
                {
                    // Item was removed, remove from hashset and skip
                    _queuedItems.Remove(ser);
                    continue;
                }

                // Check if item is still valid for highlighting
                if (item.OnGround || item.IsMulti || item.HighlightChecked)
                {
                    // Item moved to ground or is multi, remove from hashset and skip
                    _queuedItems.Remove(ser);
                    continue;
                }

                // Check if OPL data exists
                if (!World.OPL.TryGetNameAndData(ser, out _, out _))
                {
                    // OPL data not available yet, requeue for later processing
                    _reusableRequeueItems.Add(ser);
                    continue;
                }

                // OPL data exists, remove from hashset and create ItemPropertiesData
                _queuedItems.Remove(ser);
                _reusableItemData.Add(new ItemPropertiesData(World, item));
            }

            // Process items with OPL data
            foreach (ItemPropertiesData data in _reusableItemData)
            {
                data.item.HighlightChecked = true;
                GridHighlightData[] matches = GetMatches(data);
                if (matches.Length > 0)
                {
                    GridHighlightData bestMatch = matches[0];
                    data.item.MatchesHighlightData = true;
                    data.item.HighlightColor = bestMatch.HighlightColor;
                    data.item.HighlightColors = matches.Select(match => match.HighlightColor).ToArray();
                    data.item.HighlightName = bestMatch.Name;

                    GridHighlightData lootMatch = GetAutoLootMatch(matches);
                    if (lootMatch != null)
                    {
                        Item root = World.Items.Get(data.item.RootContainer);
                        if (root != null && root.IsCorpse)
                        {
                            AutoLootManager.Instance.LootItem(data.item, lootMatch.GetLootEntry());
                            data.item.ShouldAutoLoot = true;
                        }
                    }
                }
                else
                {
                    data.item.HighlightColors = Array.Empty<Color>();
                }
            }

            // Requeue items that don't have OPL data yet
            foreach (uint ser in _reusableRequeueItems)
            {
                _queue.Enqueue(ser);
            }

            if (_queue.Count == 0)
            {
                hasQueuedItems = false;
                _queuedItems.Clear(); // Clear hashset when queue is empty
            }
        }

        /// <summary>Gets a rule by index, creating and saving a new rule when the index is invalid.</summary>
        /// <param name="index">The configured rule index.</param>
        /// <returns>The existing or newly created rule.</returns>
        public static GridHighlightData GetGridHighlightData(int index)
        {
            List<GridHighlightSetupEntry> list = GridHighlightsConfig.Current.Highlights;
            GridHighlightData data = index >= 0 && index < list.Count ? new GridHighlightData(list[index]) : null;

            if (data == null)
            {
                var newEntry = new GridHighlightSetupEntry();
                list.Add(newEntry);
                GridHighlightsConfig.Current.Save();
                data = new GridHighlightData(newEntry);
            }

            return data;
        }

        /// <summary>Clears cached highlight results and queues eligible items for matching again.</summary>
        public static void RecheckMatchStatus()
        {
            AllConfigs = null; // Reset configs

            World world = World.Instance;
            if (world == null)
                return;

            // Then re-queue all valid items for OPL processing
            foreach (KeyValuePair<uint, Item> kvp in world.Items)
            {
                Item item = kvp.Value;
                if (item.OnGround || item.IsMulti)
                    continue;

                item.MatchesHighlightData = false;
                item.HighlightName = null;
                item.HighlightColor = Color.Transparent;
                item.HighlightColors = Array.Empty<Color>();
                item.ShouldAutoLoot = false;
                item.HighlightChecked = false;

                ProcessItemOpl(world, kvp.Key);
            }
        }

        public bool IsMatch(ItemPropertiesData itemData) => AcceptExtraProperties
                ? IsMatchFromProperties(itemData)
                : IsMatchFromItemPropertiesData(itemData);

        public bool DoesPropertyMatch(ItemPropertiesData.SinglePropertyData property)
        {
            EnsureCache();

            string nProp = Normalize(property.Name);
            string nOriginal = Normalize(property.OriginalString);

            foreach (KeyValuePair<string, (int MinValue, bool IsOptional)> rule in _cachedNormalizedRulesProperties)
            {
                if (!nProp.Contains(rule.Key, StringComparison.OrdinalIgnoreCase) &&
                    !nOriginal.Contains(rule.Key, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (rule.Value.MinValue == -1 || (property.FirstValue.HasValue && property.FirstValue.Value >= rule.Value.MinValue))
                    return true;
            }

            foreach ((string Key, GridHighlightPattern Pattern, int MinValue, bool IsOptional) rule in _cachedRegexRulesProperties)
            {
                if (!rule.Pattern.MatchesEither(nProp, nOriginal))
                    continue;

                if (rule.MinValue == -1 || (property.FirstValue.HasValue && property.FirstValue.Value >= rule.MinValue))
                    return true;
            }

            // rarities
            return IsRequiredRarity(nProp);
        }

        public void InvalidateCache()
        {
            _cacheValid = false;
            RecheckMatchStatus();
        }

        private void EnsureCache()
        {
            if (_cacheValid) return;

            // All
            _cachedNormalizedAllRarities = new HashSet<string>(
                GridHighlightRules.RarityProperties.Select(Normalize), StringComparer.OrdinalIgnoreCase) ?? new();
            _cachedNormalizedAllProperties = new HashSet<string>(
                GridHighlightRules.Properties
                    .Concat(GridHighlightRules.SlayerProperties)
                    .Concat(GridHighlightRules.SuperSlayerProperties)
                    .Concat(GridHighlightRules.SkillProperties)
                    .Select(Normalize),
                StringComparer.OrdinalIgnoreCase) ?? new();
            _cachedNormalizedAllNegatives = new HashSet<string>(
                GridHighlightRules.NegativeProperties.Select(Normalize), StringComparer.OrdinalIgnoreCase) ?? new();

            // Rules: literal rules go into lookups, '$'-prefixed rules into regex lists. Regex bodies are
            // parsed raw so escapes survive; literals get the same normalization as item property names.
            _cachedNormalizedRulesExcludeNegatives = new List<string>();
            _cachedRegexRulesExcludeNegatives = new List<GridHighlightPattern>();
            PartitionPatterns(ExcludeNegatives, _cachedNormalizedRulesExcludeNegatives, _cachedRegexRulesExcludeNegatives);

            _cachedNormalizedRulesRequiredRarities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _cachedRegexRulesRequiredRarities = new List<GridHighlightPattern>();
            if (RequiredRarities != null)
            {
                foreach (string rarity in RequiredRarities)
                {
                    if (GridHighlightPattern.IsRegex(rarity))
                        _cachedRegexRulesRequiredRarities.Add(GridHighlightPattern.Parse(rarity));
                    else
                        _cachedNormalizedRulesRequiredRarities.Add(Normalize(rarity));
                }
            }

            List<GridHighlightProperty> properties = Properties ?? new List<GridHighlightProperty>();

            _cachedNormalizedRulesProperties = properties
                .Where(p => !GridHighlightPattern.IsRegex(p.Name))
                .GroupBy(p => Normalize(p.Name)) // dedupe if config had repeats
                .ToDictionary(g => g.Key,
                              g =>
                              {
                                  // if duplicates exist, keep the strictest (highest MinValue) and required if any non-optional
                                  int minValue = g.Max(x => x.MinValue);
                                  bool isOptional = g.All(x => x.IsOptional); // any required makes it required
                                  return (minValue, isOptional);
                              },
                              StringComparer.OrdinalIgnoreCase) ?? new();

            _cachedRegexRulesProperties = properties
                .Where(p => GridHighlightPattern.IsRegex(p.Name))
                .GroupBy(p => p.Name, StringComparer.Ordinal) // dedupe identical patterns, same rule as above
                .Select(g => (
                    Key: g.Key,
                    Pattern: GridHighlightPattern.Parse(g.Key),
                    MinValue: g.Max(x => x.MinValue),
                    IsOptional: g.All(x => x.IsOptional)))
                .ToList();

            _cacheValid = true;
        }

        /// <summary>Splits config strings into literal values (normalized) and compiled regexes.</summary>
        private void PartitionPatterns(IEnumerable<string> patterns, List<string> literals, List<GridHighlightPattern> regexes)
        {
            if (patterns == null)
                return;

            foreach (string pattern in patterns)
            {
                GridHighlightPattern parsed = GridHighlightPattern.Parse(pattern);

                if (parsed.IsRegexRule)
                    regexes.Add(parsed);
                else
                    literals.Add(Normalize(pattern));
            }
        }

        /// <summary>Whether <paramref name="normalizedName"/> equals a configured required rarity.</summary>
        private bool IsRequiredRarity(string normalizedName)
        {
            if (_cachedNormalizedRulesRequiredRarities.Contains(normalizedName))
                return true;

            foreach (GridHighlightPattern rarity in _cachedRegexRulesRequiredRarities)
                if (rarity.IsMatch(normalizedName))
                    return true;

            return false;
        }

        /// <summary>Whether <paramref name="normalizedName"/> matches any disqualifying property.</summary>
        private bool IsExcludedProperty(string normalizedName, string normalizedOriginal)
        {
            foreach (string pattern in _cachedNormalizedRulesExcludeNegatives)
                if (normalizedName.Contains(pattern, StringComparison.OrdinalIgnoreCase) ||
                    normalizedOriginal.Contains(pattern, StringComparison.OrdinalIgnoreCase))
                    return true;

            foreach (GridHighlightPattern pattern in _cachedRegexRulesExcludeNegatives)
                if (pattern.MatchesEither(normalizedName, normalizedOriginal))
                    return true;

            return false;
        }

        private bool HasRuleFor(string normalizedName)
        {
            if (_cachedNormalizedRulesProperties.ContainsKey(normalizedName))
                return true;

            foreach ((string Key, GridHighlightPattern Pattern, int MinValue, bool IsOptional) rule in _cachedRegexRulesProperties)
                if (rule.Pattern.IsMatch(normalizedName))
                    return true;

            return false;
        }

        /// <summary>Whether a single item property both matches a rule by name and meets its minimum value.</summary>
        private bool PropertySatisfiesRule(string normalizedName, double value)
        {
            if (_cachedNormalizedRulesProperties.TryGetValue(normalizedName, out (int MinValue, bool IsOptional) rule) &&
                (rule.MinValue == -1 || value >= rule.MinValue))
                return true;

            foreach ((string Key, GridHighlightPattern Pattern, int MinValue, bool IsOptional) regexRule in _cachedRegexRulesProperties)
                if (regexRule.Pattern.IsMatch(normalizedName) && (regexRule.MinValue == -1 || value >= regexRule.MinValue))
                    return true;

            return false;
        }

        /// <summary>Whether a property line counts as an item property: either a known property name or
        /// one this rule claims, so a rule for a custom property still matches it.</summary>
        private bool IsKnownProperty(string normalizedName) =>
            _cachedNormalizedAllProperties.Contains(normalizedName) || HasRuleFor(normalizedName);

        /// <summary>Whether an exact-name item property satisfies the rule's minimum value.</summary>
        private static bool RuleValueMatches(
            Dictionary<string, (string Original, double Value)> itemProperties,
            string normalizedName,
            int minValue) =>
            itemProperties.TryGetValue(normalizedName, out (string Original, double Value) property) &&
            (minValue == -1 || property.Value >= minValue);

        /// <summary>Whether any item property matched by the regex rule satisfies its minimum value.</summary>
        private static bool RuleValueMatches(
            Dictionary<string, (string Original, double Value)> itemProperties,
            GridHighlightPattern pattern,
            int minValue)
        {
            foreach (KeyValuePair<string, (string Original, double Value)> property in itemProperties)
                if (pattern.IsMatch(property.Key) && (minValue == -1 || property.Value.Value >= minValue))
                    return true;

            return false;
        }

        private bool IsMatchFromProperties(ItemPropertiesData itemData)
        {
            EnsureCache();

            if (!IsItemNameMatch(itemData.Name) || (itemData.item != null && !MatchesSlot(itemData.item.ItemData.Layer)))
                return false;

            // --- Preprocess item data once (normalize both Name and OriginalString)
            var normalizedItemProperties = itemData.singlePropertyData
                .GroupBy(p => Normalize(p.Name))
                .ToDictionary(
                    g => g.Key,
                    g => (Original: Normalize(g.First().OriginalString), Value: g.Max(x => x.FirstValue) ?? 0)
                );

            // --- Combined overweight, exclusion, and rarity scan
            bool hasRequiredRarity = _cachedNormalizedRulesRequiredRarities.Count == 0 &&
                                     _cachedRegexRulesRequiredRarities.Count == 0;

            foreach (KeyValuePair<string, (string Original, double Value)> itemProperty in normalizedItemProperties)
            {
                string propertyName = itemProperty.Key;
                string original = itemProperty.Value.Original;

                // weight check
                if (Overweight && !IsWeightInRange(original, MinimumWeight, MaximumWeight))
                    return false;

                // exclusion check
                if (IsExcludedProperty(propertyName, original))
                    return false;

                // rarity check
                if (!hasRequiredRarity && _cachedNormalizedAllRarities.Contains(propertyName) && IsRequiredRarity(propertyName))
                    hasRequiredRarity = true;
            }

            if (!hasRequiredRarity)
                return false;

            // --- Property matching
            var matchedProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var matchedRequiredProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, (int MinValue, bool IsOptional)> rule in _cachedNormalizedRulesProperties)
            {
                if (!RuleValueMatches(normalizedItemProperties, rule.Key, rule.Value.MinValue))
                    continue;

                matchedProperties.Add(rule.Key);
                if (!rule.Value.IsOptional)
                    matchedRequiredProperties.Add(rule.Key);
            }

            foreach ((string Key, GridHighlightPattern Pattern, int MinValue, bool IsOptional) rule in _cachedRegexRulesProperties)
            {
                if (!RuleValueMatches(normalizedItemProperties, rule.Pattern, rule.MinValue))
                    continue;

                matchedProperties.Add(rule.Key);
                if (!rule.IsOptional)
                    matchedRequiredProperties.Add(rule.Key);
            }

            // --- Validate required properties
            foreach (KeyValuePair<string, (int MinValue, bool IsOptional)> rule in _cachedNormalizedRulesProperties)
                if (!rule.Value.IsOptional && !matchedRequiredProperties.Contains(rule.Key))
                    return false;

            foreach ((string Key, GridHighlightPattern Pattern, int MinValue, bool IsOptional) rule in _cachedRegexRulesProperties)
                if (!rule.IsOptional && !matchedRequiredProperties.Contains(rule.Key))
                    return false;

            if (!IsMatchingCount(matchedProperties.Count, MinimumMatchingProperty, MaximumMatchingProperty))
                return false;

            // --- Included property count
            var includedProps = new HashSet<string>(
                normalizedItemProperties.Keys.Where(IsKnownProperty),
                StringComparer.OrdinalIgnoreCase);

            return IsMatchingCount(includedProps.Count, MinimumProperty, MaximumProperty);
        }

        private bool IsMatchFromItemPropertiesData(ItemPropertiesData itemData)
        {
            EnsureCache();

            if (!IsItemNameMatch(itemData.Name))
                return false;

            if (itemData.item != null && !MatchesSlot(itemData.item.ItemData.Layer))
                return false;

            var normalizedItemLines = itemData.singlePropertyData
                .GroupBy(p => Normalize(p.Name))
                .ToDictionary(
                    g => g.Key,
                    g => (Original: Normalize(g.First().OriginalString), Value: g.Max(x => x.FirstValue) ?? 0)
                );

            bool hasRequiredRarities = _cachedNormalizedRulesRequiredRarities.Count > 0 ||
                                       _cachedRegexRulesRequiredRarities.Count > 0;

            bool hasRequiredRarity = !hasRequiredRarities;
            bool hasKnownProperty = false;

            foreach (KeyValuePair<string, (string Original, double Value)> line in normalizedItemLines)
            {
                if (Overweight && !IsWeightInRange(line.Value.Original, MinimumWeight, MaximumWeight))
                    return false;

                if (IsExcludedProperty(line.Key, line.Value.Original))
                    return false;

                if (IsKnownProperty(line.Key))
                    hasKnownProperty = true;

                if (!hasRequiredRarity && IsRequiredRarity(line.Key))
                    hasRequiredRarity = true;
            }

            // Nothing to highlight when the item carries no property this configuration understands.
            if (!hasRequiredRarity || (!hasKnownProperty && !hasRequiredRarities))
                return false;

            var filteredItemLines = normalizedItemLines
                .Where(p => IsKnownProperty(p.Key))
                .ToList();

            var filteredItemProperties = filteredItemLines.ToDictionary(line => line.Key, line => line.Value);

            // No extra properties allowed: every recognized line must satisfy a rule, including its minimum value.
            foreach (KeyValuePair<string, (string Original, double Value)> line in filteredItemLines)
                if (!PropertySatisfiesRule(line.Key, line.Value.Value))
                    return false;

            int matchingPropertiesCount = 0;

            foreach (KeyValuePair<string, (int MinValue, bool IsOptional)> rule in _cachedNormalizedRulesProperties)
            {
                if (!RuleValueMatches(filteredItemProperties, rule.Key, rule.Value.MinValue))
                {
                    if (!rule.Value.IsOptional)
                        return false;

                    continue;
                }

                matchingPropertiesCount++;
            }

            foreach ((string Key, GridHighlightPattern Pattern, int MinValue, bool IsOptional) rule in _cachedRegexRulesProperties)
            {
                if (!RuleValueMatches(filteredItemProperties, rule.Pattern, rule.MinValue))
                {
                    if (!rule.IsOptional)
                        return false;

                    continue;
                }

                matchingPropertiesCount++;
            }

            if (!IsMatchingCount(matchingPropertiesCount, MinimumMatchingProperty, MaximumMatchingProperty))
                return false;

            return IsMatchingCount(filteredItemLines.Count, MinimumProperty, MaximumProperty);
        }

        /// <summary>Returns enabled rules that match an item in configuration order.</summary>
        /// <param name="itemData">The parsed item properties.</param>
        /// <returns>All matching rules, or an empty array for a missing item.</returns>
        public static GridHighlightData[] GetMatches(ItemPropertiesData itemData) =>
            itemData == null
                ? Array.Empty<GridHighlightData>()
                : AllConfigs.Where(config => config.Enabled && config.IsMatch(itemData)).ToArray();

        /// <summary>The first matching rule supplies the primary highlight color.</summary>
        /// <param name="itemData">The parsed item properties.</param>
        /// <returns>The first matching rule, if one exists.</returns>
        public static GridHighlightData GetBestMatch(ItemPropertiesData itemData) => GetMatches(itemData).FirstOrDefault();

        /// <summary>Finds the first matching rule that requests auto loot.</summary>
        /// <param name="matches">Matching rules in configuration order.</param>
        /// <returns>The first loot rule, if one exists.</returns>
        internal static GridHighlightData GetAutoLootMatch(IEnumerable<GridHighlightData> matches) =>
            matches?.FirstOrDefault(match => match.LootOnMatch);

        private bool IsMatchingCount(int count, int minPropertyCount, int maxPropertyCount)
        {
            if (minPropertyCount > 0 && count < minPropertyCount)
            {
                return false;
            }
            if (maxPropertyCount > 0 && count > maxPropertyCount)
            {
                return false;
            }

            return true;
        }

        private string Normalize(string input)
        {
            input ??= string.Empty;

            if (_normalizeCache.TryGetValue(input, out string cached))
                return cached;

            string result = StripHtmlTags(input);
            _normalizeCache[input] = result;
            return result;
        }

        private string CleanItemName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;

            int index = 0;
            // Skip leading digits
            while (index < name.Length && char.IsDigit(name[index])) index++;

            // Skip following whitespace
            while (index < name.Length && char.IsWhiteSpace(name[index])) index++;

            return name.Substring(index).Trim().ToLowerInvariant();
        }

        private string StripHtmlTags(string input)
        {
            if (string.IsNullOrEmpty(input)) return string.Empty;

            char[] output = new char[input.Length];
            int outputIndex = 0;
            bool insideTag = false;

            foreach (char c in input)
            {
                if (c == '<') { insideTag = true; continue; }
                if (c == '>') { insideTag = false; continue; }
                if (!insideTag) output[outputIndex++] = c;
            }

            return new string(output, 0, outputIndex).Trim().ToLowerInvariant().Normalize(NormalizationForm.FormKC);
        }

        private bool IsItemNameMatch(string itemName)
        {
            if (ItemNames == null || ItemNames.Count == 0)
                return true;

            string cleanedUpItemName = CleanItemName(itemName);

            foreach (string name in ItemNames)
            {
                if (string.IsNullOrEmpty(name))
                    continue;

                // '$Name' matches by regex against the cleaned name; anything else must match exactly.
                bool matches = GridHighlightPattern.IsRegex(name)
                    ? GridHighlightPattern.Parse(name).IsMatch(cleanedUpItemName)
                    : string.Equals(cleanedUpItemName, name.Trim(), StringComparison.OrdinalIgnoreCase);

                if (matches)
                    return true;
            }

            return false;
        }

        private static bool IsWeightInRange(string propertyString, int minWeight, int maxWeight)
        {
            // Look for "weight: X stones" pattern
            int weightIndex = propertyString.IndexOf("weight:", StringComparison.OrdinalIgnoreCase);
            if (weightIndex < 0)
                return true; // No weight property found, so it passes the check

            // Extract the weight value
            int startIndex = weightIndex + 7; // length of "weight:"
            int endIndex = propertyString.IndexOf("stone", startIndex, StringComparison.OrdinalIgnoreCase);
            if (endIndex < 0)
                return true; // Malformed weight string, allow it

            string weightStr = propertyString.Substring(startIndex, endIndex - startIndex).Trim();
            if (!int.TryParse(weightStr, out int weight))
            {
                Log.Debug($"FAILED TO PARSE: {weightStr}");
                return true; // Couldn't parse weight, allow it
            }

            // Check if weight is in range
            // If minWeight is 0, no minimum check; if maxWeight is 0, no maximum check
            bool passesMin = minWeight == 0 || weight >= minWeight;
            bool passesMax = maxWeight == 0 || weight <= maxWeight;

            return passesMin && passesMax;
        }

        private bool MatchesSlot(byte layer)
        {
            if (EquipmentSlots.Other)
            {
                return true;
            }

            return layer switch
            {
                (byte)Layer.Talisman => EquipmentSlots.Talisman,
                (byte)Layer.OneHanded => EquipmentSlots.RightHand,
                (byte)Layer.TwoHanded => EquipmentSlots.LeftHand,
                (byte)Layer.Helmet => EquipmentSlots.Head,
                (byte)Layer.Earrings => EquipmentSlots.Earring,
                (byte)Layer.Neck => EquipmentSlots.Neck,
                (byte)Layer.Torso or (byte)Layer.Tunic => EquipmentSlots.Chest,
                (byte)Layer.Shirt => EquipmentSlots.Shirt,
                (byte)Layer.Cloak => EquipmentSlots.Back,
                (byte)Layer.Robe => EquipmentSlots.Robe,
                (byte)Layer.Arms => EquipmentSlots.Arms,
                (byte)Layer.Gloves => EquipmentSlots.Hands,
                (byte)Layer.Bracelet => EquipmentSlots.Bracelet,
                (byte)Layer.Ring => EquipmentSlots.Ring,
                (byte)Layer.Waist => EquipmentSlots.Belt,
                (byte)Layer.Skirt => EquipmentSlots.Skirt,
                (byte)Layer.Legs => EquipmentSlots.Legs,
                (byte)Layer.Pants => EquipmentSlots.Legs,
                (byte)Layer.Shoes => EquipmentSlots.Footwear,

                (byte)Layer.Hair or
                (byte)Layer.Beard or
                (byte)Layer.Face or
                (byte)Layer.Mount or
                (byte)Layer.Backpack or
                (byte)Layer.ShopBuy or
                (byte)Layer.ShopBuyRestock or
                (byte)Layer.ShopSell or
                (byte)Layer.Bank or
                (byte)Layer.Invalid => false,

                _ => true
            };
        }
    }
}
