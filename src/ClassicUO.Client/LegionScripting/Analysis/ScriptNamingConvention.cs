#nullable enable
using System.Text.RegularExpressions;

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
///     The naming conventions an analyzer leans on when the language itself offers no signal.
/// </summary>
public static partial class ScriptNamingConvention
{
    /// <summary>
    ///     Whether a name follows the all-caps constant convention. The only signal Python offers, and
    ///     in C# the one that admits declarations <c>const</c> cannot express, such as arrays.
    /// </summary>
    /// <param name="name">Identifier to test.</param>
    /// <returns>True for UPPER_SNAKE names.</returns>
    public static bool IsConstantName(string? name) =>
        !string.IsNullOrEmpty(name) && ConstantNameRegex().IsMatch(name);

    [GeneratedRegex(@"^[A-Z][A-Z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex ConstantNameRegex();
}
