#nullable enable

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
///     A point in a script, zero-based on both axes, LSP-style.
/// </summary>
/// <remarks>
///     Lines index the script's raw line array - the file as it sits on disk - not the source handed to
///     a compiler, which may carry a prelude and relocated directives.
/// </remarks>
/// <param name="Line">Zero-based line index.</param>
/// <param name="Column">Zero-based column on that line.</param>
public readonly record struct ScriptPosition(int Line, int Column);

/// <summary>A half-open region of a script, <paramref name="Start" /> inclusive, <paramref name="End" /> exclusive.</summary>
/// <param name="Start">First position in the region.</param>
/// <param name="End">One past the last position in the region.</param>
public readonly record struct ScriptRange(ScriptPosition Start, ScriptPosition End)
{
    /// <summary>Whether the region begins and ends on the same line, and so can be rewritten by line and column.</summary>
    public bool IsSingleLine => Start.Line == End.Line;
}
