#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Utility;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Game.Managers
{
    /// <summary>
    /// Parsed lines of an item's object property list, used by tooltip overrides and grid highlighting.
    /// Parsing touches no main-thread state, so it can run on <see cref="BackgroundWorkerQueue"/>; the owning
    /// item reference is attached on the main thread.
    /// </summary>
    public class ItemPropertiesData
    {
        public readonly bool HasData = false;
        public string Name = "";
        public readonly string RawData = "";
        public string[] RawLines = Array.Empty<string>();
        public Item? item;
        public List<SinglePropertyData> singlePropertyData = new List<SinglePropertyData>();

        /// <summary>
        /// Parses a property list name and body. Safe to call off the main thread.
        /// </summary>
        /// <param name="name">The first line of the property list</param>
        /// <param name="rawData">The remaining lines, newline separated</param>
        public ItemPropertiesData(string name, string rawData)
        {
            Name = (name ?? string.Empty).Trim();
            RawData = rawData ?? string.Empty;
            HasData = true;
            processData();
        }

        /// <summary>
        /// Parses a raw tooltip, splitting the first line off as the name. Safe to call off the main thread.
        /// </summary>
        /// <param name="tooltip">The tooltip text, name and newline-separated properties</param>
        public ItemPropertiesData(string tooltip)
        {
            if (string.IsNullOrEmpty(tooltip))
                return;

            int newline = tooltip.IndexOf('\n');

            if (newline >= 0)
            {
                Name = tooltip.Substring(0, newline);
                RawData = tooltip.Substring(newline + 1);
            }
            else
            {
                Name = tooltip;
            }

            HasData = true;
            processData();
        }

        /// <summary>
        /// Parses a property list name and body, returning null instead of throwing when parsing fails.
        /// Safe to call off the main thread.
        /// </summary>
        /// <param name="name">The first line of the property list</param>
        /// <param name="rawData">The remaining lines, newline separated</param>
        /// <returns>The parsed data, or null if parsing failed</returns>
        internal static ItemPropertiesData? TryCreate(string? name, string? rawData)
        {
            try
            {
                return new ItemPropertiesData(name ?? string.Empty, rawData ?? string.Empty);
            }
            catch (Exception e)
            {
                Log.Error($"Failed to parse item tooltip properties: {e}");
                return null;
            }
        }

        private void processData()
        {
            string formattedData = TextBox.ConvertHtmlToFontStashSharpCommand(RawData);

            RawLines = formattedData.Split(new string[] { "\n", "<br>" }, StringSplitOptions.None);

            foreach (string line in RawLines)
                singlePropertyData.Add(new SinglePropertyData(line));
        }

        public bool GenerateComparisonTooltip(ItemPropertiesData comparedTo, out string? compiledToolTip)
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
            private static readonly Regex _colorTagRegex = RegexHelper.GetRegex(@"/c\[[#a-zA-Z0-9]+\]", RegexOptions.IgnoreCase);
            private static readonly Regex _numberRegex = RegexHelper.GetRegex(@"-?\d+(\.\d+)?");
            private static readonly Regex _nameNumberRegex = RegexHelper.GetRegex(@"[-+]?\d+(\.\d+)?[%]?([- ]*\d+)?", RegexOptions.IgnoreCase);

            public string OriginalString;
            public string Name = "";
            public double? FirstValue = null;
            public double? SecondValue = null;

            public SinglePropertyData(string line)
            {
                OriginalString = line;

                // Remove any color tags like /c[#...]
                string cleaned = _colorTagRegex.Replace(line, "").Replace("/cd", "").Trim();

                // Extract numbers
                MatchCollection matches = _numberRegex.Matches(cleaned);

                if (matches.Count > 0)
                {
                    if (double.TryParse(matches[0].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double firstValue))
                        FirstValue = firstValue;

                    if (matches.Count > 1 && double.TryParse(matches[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double secondValue))
                        SecondValue = secondValue;
                }

                // Remove all numbers and symbols from the cleaned string to isolate the name
                Name = _nameNumberRegex.Replace(cleaned, "").Trim();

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
