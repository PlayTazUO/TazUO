#nullable enable

using System.Globalization;
using System.Text.RegularExpressions;

namespace ClassicUO.Game.Data;

/// <summary>
/// Reads an item's weight out of its property list, the only place the server reports it
/// </summary>
internal static partial class ItemWeightParser
{
    /// <summary>
    /// Reads the weight from a property's cliloc argument, which works in any client language.
    /// </summary>
    /// <param name="cliloc">The property's cliloc ID</param>
    /// <param name="argument">The argument sent along with it</param>
    /// <returns>The weight in stones, or <see langword="null"/> when the property is not a weight</returns>
    public static double? ParseArgument(int cliloc, string argument)
    {
        if ((ClilocValues)cliloc is not (ClilocValues.Weight or ClilocValues.WeightSingular or ClilocValues.WeightPlural))
            return null;

        return double.TryParse(argument, NumberStyles.Float, CultureInfo.InvariantCulture, out double weight) ? weight : null;
    }

    /// <summary>
    /// Finds the weight line in <paramref name="properties"/>, such as "Weight: 8 stones",
    /// for servers that send it as custom text.
    /// </summary>
    /// <param name="properties">The item's property lines, separated by newlines</param>
    /// <returns>The weight in stones, or <see langword="null"/> when there is no weight line</returns>
    public static double? ParseText(string? properties)
    {
        if (string.IsNullOrEmpty(properties))
            return null;

        Match match = WeightLine().Match(properties);

        return match.Success ? double.Parse(match.Groups[1].ValueSpan, CultureInfo.InvariantCulture) : null;
    }

    // Anchored to the line start, so a weight mentioned within another property is not taken for the item's own
    [GeneratedRegex(
        @"^\s*(?:<[^>]*>\s*)*weight\b\s*:?\s*([0-9]+(?:\.[0-9]+)?)",
        RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    )]
    private static partial Regex WeightLine();
}
