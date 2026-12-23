using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Network.PacketHandlers.Helpers;
using ClassicUO.Utility;

namespace ClassicUO.Game.Managers
{
    public sealed class ObjectPropertiesListManager
    {
        private readonly Dictionary<uint, ItemProperty> _itemsProperties = new Dictionary<uint, ItemProperty>();
        private readonly Dictionary<uint, PendingUpdate> _pendingUpdates = new Dictionary<uint, PendingUpdate>();
        private readonly World _world;
        private int _lastPendingID;

        public ObjectPropertiesListManager(World world)
        {
            _world = world;
        }

        public void Add(uint serial, uint revision, string name, string data, int namecliloc, int[] clilocs = null, double? weight = null)
        {
            if (!_itemsProperties.TryGetValue(serial, out ItemProperty prop))
            {
                prop = new ItemProperty();
                _itemsProperties[serial] = prop;
            }

            _pendingUpdates.Remove(serial);

            prop.Serial = serial;
            prop.Revision = revision;
            prop.Name = name;
            prop.Data = data;
            prop.NameCliloc = namecliloc;
            prop.Clilocs = clilocs;
            prop.Weight = weight;

            EventSink.InvokeOPLOnReceive(null, new OPLEventArgs(serial, name, data));

            Entity ent = _world.Get(serial);
            ent?.OPLUpdated(prop);

            if (ent is Item item)
            {
                item.OPLName = name;
                item.OPLData = data;
                item.OPLWeight = weight;
                ItemDatabaseManager.Instance.AddOrUpdateItem(item, _world);
            }
        }

        /// <summary>
        /// Registers a received property list that is still being processed off the main thread, so it is not
        /// requested again meanwhile. Any earlier pending update of the same object is superseded.
        /// </summary>
        /// <param name="serial">The serial of the object</param>
        /// <param name="revision">The revision being processed</param>
        /// <returns>The ID to hand to <see cref="TryCompleteUpdate"/> once processing ends, failed or not</returns>
        internal int BeginUpdate(uint serial, uint revision)
        {
            int id = ++_lastPendingID;
            _pendingUpdates[serial] = new PendingUpdate(id, revision);

            return id;
        }

        /// <summary>
        /// Ends an update started with <see cref="BeginUpdate"/>.
        /// </summary>
        /// <param name="serial">The serial of the object</param>
        /// <param name="id">The ID <see cref="BeginUpdate"/> returned</param>
        /// <returns>
        /// <see langword="false"/> when the result is stale and must be dropped: a newer list arrived, or the object
        /// or the whole world was removed in the meantime.
        /// </returns>
        internal bool TryCompleteUpdate(uint serial, int id)
        {
            if (!_pendingUpdates.TryGetValue(serial, out PendingUpdate pending) || pending.ID != id)
                return false;

            _pendingUpdates.Remove(serial);

            return true;
        }

        public bool Contains(uint serial)
        {
            if (ProfileManager.CurrentProfile != null && ProfileManager.CurrentProfile.ForceTooltipsOnOldClients)
                ForcedTooltipManager.RequestName(_world, serial);

            if (_itemsProperties.TryGetValue(serial, out ItemProperty p))
                return true; //p.Revision != 0;  <-- revision == 0 can contain the name.

            // Already received, just not processed yet
            if (_pendingUpdates.ContainsKey(serial))
                return false;

            // if we don't have the OPL of this item, let's request it to the server.
            // Original client seems asking for OPL when character is not running.
            // We'll ask OPL when mouse is over an object.
            SharedStore.AddMegaCliLocRequest(serial);

            return false;
        }

        public bool IsRevisionEquals(uint serial, uint revision)
        {
            uint knownRevision;

            // A list still being processed is newer than the stored one
            if (_pendingUpdates.TryGetValue(serial, out PendingUpdate pending))
                knownRevision = pending.Revision;
            else if (_itemsProperties.TryGetValue(serial, out ItemProperty prop))
                knownRevision = prop.Revision;
            else
                return false;

            return (revision & ~0x40000000) == knownRevision || // remove the mask
                   revision == knownRevision;                   // if mask removing didn't work, try a simple compare.
        }

        public bool TryGetRevision(uint serial, out uint revision)
        {
            if (_itemsProperties.TryGetValue(serial, out ItemProperty p))
            {
                revision = p.Revision;

                return true;
            }

            revision = 0;

            return false;
        }

        public bool TryGetNameAndData(uint serial, out string name, out string data)
        {
            if (_itemsProperties.TryGetValue(serial, out ItemProperty p))
            {
                name = p.Name;
                data = p.Data;

                return true;
            }

            name = data = null;

            return false;
        }

        public int[] GetClilocs(uint serial)
        {
            if (_itemsProperties.TryGetValue(serial, out ItemProperty p) && p.Clilocs != null)
                return p.Clilocs;

            return [];
        }

        /// <summary>
        /// Checks whether the item, given by serial, has the given <see cref="ClilocValues"/>
        /// </summary>
        /// <param name="serial">The serial of the item to check</param>
        /// <param name="requireAll">Whether all values must be found, rather than any one of them</param>
        /// <param name="values">The values to look for</param>
        /// <returns>
        /// <see langword="true"/> if the item has the given <see cref="ClilocValues"/>, <see langword="false"/> otherwise.
        /// An item whose property list has not been received yet matches nothing, so <paramref name="requireAll"/>
        /// decides the result exactly as it does for an item with an empty list. An empty <paramref name="values"/>
        /// likewise yields <paramref name="requireAll"/>: everything in an empty set is present, nothing in it is.
        /// </returns>
        public bool MatchClilocs(uint serial, bool requireAll, params ReadOnlySpan<ClilocValues> values)
        {
            if (serial == 0)
                return false;

            int[] clilocs = GetClilocs(serial);

            foreach (ClilocValues value in values)
            {
                bool found = false;

                foreach (int cliloc in clilocs)
                {
                    if (cliloc != (int)value)
                        continue;

                    found = true;
                    break;
                }

                if (found != requireAll)
                    return found;
            }

            return requireAll;
        }

        /// <summary>
        /// Gets the weight an item's property list reports, contents included for containers.
        /// </summary>
        /// <param name="serial">The serial of the item</param>
        /// <returns>
        /// The weight in stones, or <see langword="null"/> when the list has not been received or carries no weight.
        /// </returns>
        public double? GetWeight(uint serial) =>
            _itemsProperties.TryGetValue(serial, out ItemProperty prop) ? prop.Weight : null;

        public int GetNameCliloc(uint serial)
        {
            if (_itemsProperties.TryGetValue(serial, out ItemProperty p))
            {
                return p.NameCliloc;
            }

            return 0;
        }

        public ItemPropertiesData TryGetItemPropertiesData(World world, uint serial)
        {
            if (Contains(serial))
                if (world.Items.TryGetValue(serial, out Item item))
                    return new ItemPropertiesData(world, item);
            return null;
        }

        public void Remove(uint serial)
        {
            _itemsProperties.Remove(serial);
            _pendingUpdates.Remove(serial);
        }

        public void Clear()
        {
            _itemsProperties.Clear();
            _pendingUpdates.Clear();
        }

        private readonly record struct PendingUpdate(int ID, uint Revision);
    }

    public class ItemProperty
    {
        public bool IsEmpty => string.IsNullOrEmpty(Name) && string.IsNullOrEmpty(Data);
        public string Data;
        public string Name;
        public uint Revision;
        public uint Serial;
        public int NameCliloc;
        public int[] Clilocs;

        /// <summary>Weight in stones; null when the server sent none</summary>
        public double? Weight;

        public string CreateData(bool extended) => string.Empty;
    }

    public class ItemPropertiesData
    {
        public readonly bool HasData = false;
        public string Name = "";
        public readonly string RawData = "";
        public readonly uint serial;
        public string[] RawLines;
        public readonly Item item, itemComparedTo;
        public List<SinglePropertyData> singlePropertyData = new List<SinglePropertyData>();

        private World world;

        public ItemPropertiesData(World world, Item item, Item compareTo = null)
        {
            if (item == null)
                return;
            this.world = world;
            this.item = item;
            itemComparedTo = compareTo;

            serial = item.Serial;
            if (world.OPL.TryGetNameAndData(item.Serial, out Name, out RawData))
            {
                Name = Name.Trim();
                HasData = true;
                processData();
            }
        }

        public ItemPropertiesData(string tooltip)
        {
            if (string.IsNullOrEmpty(tooltip))
                return;
            if (tooltip.Contains("\n"))
            {
                Name = tooltip.Substring(0, tooltip.IndexOf("\n"));
                RawData = tooltip.Substring(tooltip.IndexOf("\n") + 1);
            }
            else
            {
                Name = tooltip;
            }
            HasData = true;
            processData();
        }

        private void processData()
        {
            string formattedData = TextBox.ConvertHtmlToFontStashSharpCommand(RawData);

            RawLines = formattedData.Split(new string[] { "\n", "<br>" }, StringSplitOptions.None);

            foreach (string line in RawLines)
            {
                singlePropertyData.Add(new SinglePropertyData(line));
            }

            if (itemComparedTo != null)
            {
                GenComparisonData();
            }
        }

        private void GenComparisonData()
        {
            if (itemComparedTo == null) return;

            var itemPropertiesData = new ItemPropertiesData(world, itemComparedTo);
            if (itemPropertiesData.HasData)
            {
                foreach (SinglePropertyData thisItem in singlePropertyData)
                {
                    foreach (SinglePropertyData secondItem in itemPropertiesData.singlePropertyData)
                    {
                        if (String.Equals(thisItem.Name, secondItem.Name, StringComparison.InvariantCultureIgnoreCase))
                        {
                            if (thisItem.FirstValue.HasValue && secondItem.FirstValue.HasValue)
                            {
                                thisItem.FirstDiff = thisItem.FirstValue.Value - secondItem.FirstValue.Value;
                            }

                            if (thisItem.SecondValue.HasValue && secondItem.SecondValue.HasValue)
                            {
                                thisItem.SecondDiff = thisItem.SecondValue.Value - secondItem.SecondValue.Value;
                            }
                            break;
                        }
                    }
                }
            }
        }

        public bool GenerateComparisonTooltip(ItemPropertiesData comparedTo, out string compiledToolTip)
        {
            if (!HasData)
            {
                compiledToolTip = null;
                return false;
            }

            string finalTooltip = Name + "\n";

            foreach (SinglePropertyData thisItem in singlePropertyData)
            {
                bool foundMatch = false;
                foreach (SinglePropertyData secondItem in comparedTo.singlePropertyData)
                {
                    if (string.Equals(thisItem.Name, secondItem.Name, StringComparison.InvariantCultureIgnoreCase))
                    {
                        foundMatch = true;
                        finalTooltip += thisItem.Name;

                        if (thisItem.FirstValue.HasValue && secondItem.FirstValue.HasValue)
                        {
                            double diff = thisItem.FirstValue.Value - secondItem.FirstValue.Value;
                            finalTooltip += $" {thisItem.FirstValue.Value}";
                            if (diff != 0)
                            {
                                finalTooltip += $"({(diff >= 0 ? "/c[green]+" : "/c[red]")} {diff}/cd)";
                            }
                        }

                        if (thisItem.SecondValue.HasValue && secondItem.SecondValue.HasValue)
                        {
                            double diff = thisItem.SecondValue.Value - secondItem.SecondValue.Value;
                            finalTooltip += $" {thisItem.SecondValue.Value}";
                            if (diff != 0)
                            {
                                finalTooltip += $"({(diff >= 0 ? "/c[green]+" : "/c[red]")}{diff}/cd)";
                            }
                        }

                        finalTooltip += "\n";
                        break;
                    }
                }
                if (!foundMatch)
                    finalTooltip += thisItem.ToString() + "\n";
            }

            compiledToolTip = finalTooltip;
            return true;
        }

        public string CompileTooltip()
        {
            string result = "";

            result += Name + "\n";
            foreach (SinglePropertyData data in singlePropertyData)
                result += $"{data.Name} [{data.FirstValue}] [{data.SecondValue}]\n";

            return result;
        }

        public class SinglePropertyData
        {
            public string OriginalString;
            public string Name = "";
            public double? FirstValue = null;
            public double? SecondValue = null;
            public double FirstDiff = 0;
            public double SecondDiff = 0;

            public SinglePropertyData(string line)
            {
                OriginalString = line;

                // Remove any color tags like /c[#...]
                string cleaned = RegexHelper.GetRegex(@"/c\[[#a-zA-Z0-9]+\]", RegexOptions.IgnoreCase).Replace(line, "").Replace("/cd", "").Trim();

                // Extract numbers
                MatchCollection matches = RegexHelper.GetRegex(@"-?\d+(\.\d+)?").Matches(cleaned);

                if (matches.Count > 0)
                {
                    if (double.TryParse(matches[0].Value, out double firstValue))
                        FirstValue = firstValue;

                    if (matches.Count > 1 && double.TryParse(matches[1].Value, out double secondValue))
                        SecondValue = secondValue;
                }

                // Remove all numbers and symbols from the cleaned string to isolate the name
                Name = RegexHelper.GetRegex(@"[-+]?\d+(\.\d+)?[%]?([- ]*\d+)?", RegexOptions.IgnoreCase).Replace(cleaned, "").Trim();

                // Fallback if something went wrong
                if (string.IsNullOrWhiteSpace(Name))
                    Name = line;
            }

            public override string ToString()
            {
                string output = "";

                if (Name != null)
                    output += Name;

                if (FirstValue.HasValue)
                    output += $" {FirstValue.Value}";

                if (SecondValue.HasValue)
                    output += $" {SecondValue.Value}";

                return output;
            }
        }
    }
}
