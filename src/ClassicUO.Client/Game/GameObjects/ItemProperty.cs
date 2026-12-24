#nullable enable

using System;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;

namespace ClassicUO.Game.GameObjects
{
    /// <summary>
    /// Parsed object property list (tooltip data) received from the server for an entity.
    /// </summary>
    public class ItemProperty
    {
        /// <summary>Whether the received list carries neither a name nor any property lines</summary>
        public bool IsEmpty => string.IsNullOrEmpty(Name) && string.IsNullOrEmpty(Data);

        /// <summary>Tooltip body; newline-separated property lines, without the name line</summary>
        public string? Data;

        /// <summary>First line of the property list (the object's name)</summary>
        public string? Name;

        /// <summary>Server revision of the list, used to detect when a refresh arrived</summary>
        public uint Revision;

        /// <summary>Serial of the entity the list belongs to</summary>
        public uint Serial;

        /// <summary>Cliloc of the name line, or 0 when unknown</summary>
        public int NameCliloc;

        /// <summary>Cliloc of every line, name included, or <see langword="null"/> for an empty list</summary>
        public int[]? Clilocs;

        /// <summary>Weight in stones; null when the server sent none</summary>
        public double? Weight;

        /// <summary>Parsed tooltip lines used by overrides and grid highlighting; built when the list arrives</summary>
        public ItemPropertiesData? Parsed;

        /// <summary>
        /// Checks whether this property list contains the given <see cref="ClilocValues"/>.
        /// </summary>
        /// <param name="requireAll">Whether all values must be present, rather than any one of them</param>
        /// <param name="values">The cliloc values to look for</param>
        /// <returns>
        /// <see langword="true"/> if the list matches the request. An empty <paramref name="values"/> yields
        /// <paramref name="requireAll"/>: everything in an empty set is present, nothing in it is.
        /// </returns>
        public bool MatchClilocs(bool requireAll, params ReadOnlySpan<ClilocValues> values)
        {
            foreach (ClilocValues value in values)
            {
                bool found = false;

                if (Clilocs != null)
                {
                    foreach (int cliloc in Clilocs)
                    {
                        if (cliloc != (int)value)
                            continue;

                        found = true;
                        break;
                    }
                }

                if (found != requireAll)
                    return found;
            }

            return requireAll;
        }
    }
}
