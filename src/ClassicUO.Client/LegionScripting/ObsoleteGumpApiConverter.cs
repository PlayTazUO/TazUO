#nullable enable

using System.Text.RegularExpressions;

namespace ClassicUO.LegionScripting;

/// <summary>
/// Rewrites calls to the removed top-level gump API methods into their <c>API.Gumps</c> form.
/// </summary>
internal static class ObsoleteGumpApiConverter
{
    /// <summary>Names of the removed top-level methods, longest first so no name shadows a longer one.</summary>
    internal static readonly string[] ObsoleteMethods =
    [
        "CreateGumpSimpleProgressBar",
        "CreateGumpRadioButton",
        "CreateGumpScrollArea",
        "CreateGumpCheckbox",
        "CreateGumpColorBox",
        "CreateGumpItemPic",
        "CreateGumpTextBox",
        "CreateGumpTTFLabel",
        "CreateGumpButton",
        "CreateGumpLabel",
        "CreateModernGump",
        "CreateSimpleButton",
        "CreateGumpPic",
        "CreateGump",
        "CreateDropDown",
        "AddControlOnDisposed",
        "AddControlOnClick",
        "AddGump"
    ];

    private static readonly Regex ObsoleteCallRx = new(
        $@"(?<![\w.])API\s*\.\s*({string.Join("|", ObsoleteMethods)})\b",
        RegexOptions.Compiled
    );

    /// <summary>Whether the script source calls any removed top-level gump API method</summary>
    /// <param name="source">Script source text</param>
    /// <returns>True when at least one obsolete call is present</returns>
    internal static bool HasObsoleteCalls(string source) => ObsoleteCallRx.IsMatch(source);

    /// <summary>Counts the removed top-level gump API calls in the script source</summary>
    /// <param name="source">Script source text</param>
    /// <returns>Number of obsolete calls</returns>
    internal static int CountObsoleteCalls(string source) => ObsoleteCallRx.Count(source);

    /// <summary>Rewrites every removed top-level gump API call to use <c>API.Gumps</c></summary>
    /// <param name="source">Script source text</param>
    /// <returns>The source with obsolete calls converted</returns>
    internal static string Convert(string source) => ObsoleteCallRx.Replace(source, "API.Gumps.$1");
}
