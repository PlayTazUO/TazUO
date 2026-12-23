using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using ClassicUO.Configuration;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Network.PacketHandlers.Helpers;
using ClassicUO.Utility;

namespace ClassicUO.Game.Managers
{
    /// <summary>
    /// Receives and requests object property lists. Parsed lists live on the <see cref="Entity"/> they
    /// describe; this manager only tracks in-flight updates and lists received for serials that have no
    /// entity in the world (for example items referenced by server-sent gumps).
    /// </summary>
    public sealed class ObjectPropertiesListManager
    {
        private readonly Dictionary<uint, PendingUpdate> _pendingUpdates = new Dictionary<uint, PendingUpdate>();
        private readonly Dictionary<uint, ItemProperty> _detachedProperties = new Dictionary<uint, ItemProperty>();
        private readonly World _world;
        private int _lastPendingID;

        public ObjectPropertiesListManager(World world)
        {
            _world = world;
        }

        /// <summary>
        /// Stores a received property list, attaching it to the entity when one exists.
        /// </summary>
        /// <param name="serial">Serial of the object</param>
        /// <param name="revision">Server revision of the list</param>
        /// <param name="name">First line of the list</param>
        /// <param name="data">Remaining lines of the list</param>
        /// <param name="namecliloc">Cliloc of the name line, or 0</param>
        /// <param name="clilocs">Cliloc of every line, or <see langword="null"/></param>
        /// <param name="weight">Weight in stones, or <see langword="null"/></param>
        public void Add(uint serial, uint revision, string name, string data, int namecliloc, int[] clilocs = null, double? weight = null)
        {
            Entity entity = _world.Get(serial);
            ItemProperty prop = entity != null ? GetOrAttachProperty(entity, serial) : GetOrCreateDetachedProperty(serial);

            _pendingUpdates.Remove(serial);

            prop.Serial = serial;
            prop.Revision = revision;
            prop.Name = name;
            prop.Data = data;
            prop.NameCliloc = namecliloc;
            prop.Clilocs = clilocs;
            prop.Weight = weight;

            EventSink.InvokeOPLOnReceive(null, new OPLEventArgs(serial, name, data));

            entity?.OPLUpdated(prop);

            if (entity is Item item)
                ItemDatabaseManager.Instance.AddOrUpdateItem(item, _world);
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

        /// <summary>
        /// Ensures the entity's property list has been requested, returning whether it is already present.
        /// </summary>
        /// <param name="entity">The entity to check</param>
        /// <returns><see langword="true"/> when the entity already has a property list</returns>
        public bool Contains(Entity entity)
        {
            if (entity == null)
                return false;

            if (ProfileManager.CurrentProfile != null && ProfileManager.CurrentProfile.ForceTooltipsOnOldClients)
                ForcedTooltipManager.RequestName(_world, entity);

            if (entity.OPL != null)
                return true;

            // Already received, just not processed yet
            if (_pendingUpdates.ContainsKey(entity.Serial))
                return false;

            // if we don't have the OPL of this item, let's request it to the server.
            // Original client seems asking for OPL when character is not running.
            // We'll ask OPL when mouse is over an object.
            SharedStore.AddMegaCliLocRequest(entity.Serial);

            return false;
        }

        /// <summary>
        /// Ensures the property list for a serial has been requested, returning whether it is already present.
        /// </summary>
        /// <param name="serial">The serial of the object</param>
        /// <returns><see langword="true"/> when a property list is already stored for the serial</returns>
        public bool Contains(uint serial)
        {
            if (ProfileManager.CurrentProfile != null && ProfileManager.CurrentProfile.ForceTooltipsOnOldClients)
                ForcedTooltipManager.RequestName(_world, serial);

            if (GetProperty(serial) != null)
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

        /// <summary>
        /// Checks whether a property list already matches <paramref name="revision"/>, including one still
        /// being processed off the main thread.
        /// </summary>
        /// <param name="serial">The serial of the object</param>
        /// <param name="revision">The revision from the packet</param>
        /// <returns><see langword="true"/> when the known revision matches</returns>
        public bool IsRevisionEquals(uint serial, uint revision)
        {
            uint knownRevision;

            // A list still being processed is newer than the stored one
            if (_pendingUpdates.TryGetValue(serial, out PendingUpdate pending))
                knownRevision = pending.Revision;
            else if (GetProperty(serial) is ItemProperty prop)
                knownRevision = prop.Revision;
            else
                return false;

            return (revision & ~0x40000000) == knownRevision || // remove the mask
                   revision == knownRevision;                   // if mask removing didn't work, try a simple compare.
        }

        /// <summary>
        /// Gets the property list for a serial, preferring the entity's attached list and falling back to
        /// the detached cache used for serials with no world entity.
        /// </summary>
        /// <param name="serial">The serial of the object</param>
        /// <returns>The stored property list, or <see langword="null"/> when none has arrived</returns>
        public ItemProperty GetProperty(uint serial)
        {
            Entity entity = _world.Get(serial);

            if (entity?.OPL != null)
                return entity.OPL;

            return _detachedProperties.TryGetValue(serial, out ItemProperty prop) ? prop : null;
        }

        /// <summary>
        /// Moves a property list received before its entity existed onto that entity.
        /// </summary>
        /// <param name="entity">The newly created entity</param>
        public void AttachDetachedProperty(Entity entity)
        {
            if (entity == null || entity.OPL != null)
                return;

            if (_detachedProperties.Remove(entity.Serial, out ItemProperty prop))
                entity.OPL = prop;
        }

        /// <summary>
        /// Moves an entity's property list back to the detached cache under a serial and clears it from
        /// the entity. Used when a mobile is re-keyed for its death animation so lookups by the original
        /// server serial keep working.
        /// </summary>
        /// <param name="entity">The entity to detach from</param>
        /// <param name="serial">The server serial the list should remain reachable under</param>
        public void DetachProperty(Entity entity, uint serial)
        {
            if (entity?.OPL == null)
                return;

            ItemProperty prop = entity.OPL;
            prop.Serial = serial;
            _detachedProperties[serial] = prop;
            entity.OPL = null;
        }

        /// <summary>
        /// Drops in-flight update state and any detached list for a serial. Entity-attached lists are released
        /// when the entity is destroyed.
        /// </summary>
        /// <param name="serial">The serial to clear</param>
        public void Remove(uint serial)
        {
            _pendingUpdates.Remove(serial);
            _detachedProperties.Remove(serial);
        }

        /// <summary>
        /// Clears all in-flight updates and detached property lists.
        /// </summary>
        public void Clear()
        {
            _pendingUpdates.Clear();
            _detachedProperties.Clear();
        }

        private ItemProperty GetOrAttachProperty(Entity entity, uint serial)
        {
            ItemProperty prop = entity.OPL;

            if (prop == null)
            {
                if (!_detachedProperties.Remove(serial, out prop))
                    prop = new ItemProperty();

                entity.OPL = prop;
            }
            else
            {
                _detachedProperties.Remove(serial);
            }

            return prop;
        }

        private ItemProperty GetOrCreateDetachedProperty(uint serial)
        {
            if (!_detachedProperties.TryGetValue(serial, out ItemProperty prop))
            {
                prop = new ItemProperty();
                _detachedProperties[serial] = prop;
            }

            return prop;
        }

        private readonly record struct PendingUpdate(int ID, uint Revision);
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
            ItemProperty property = item.OPL;

            if (property != null)
            {
                Name = (property.Name ?? string.Empty).Trim();
                RawData = property.Data ?? string.Empty;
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
