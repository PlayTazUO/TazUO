#nullable enable
namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
///     Syntactic analysis of one script's source. Nothing is executed, so this is safe to run against a
///     script that was never started. The syntax tree is built on first query and reused, so several
///     queries against one instance cost one parse.
/// </summary>
/// <remarks>
///     Always construct from <see cref="ScriptFile.FileContents" /> - the file as it sits on disk. Never
///     from <see cref="ScriptFile.FileContentsJoined" />: the C# path excises using directives from
///     wherever they sit and prepends a proxy prelude, and the Python path blanks its <c>API</c>
///     imports, so neither shares a coordinate system with the file that gets written back.
///     <para>
///         Not thread-safe. One instance per analysis; parse off the UI thread if the script is large, but
///         do not share an instance across threads.
///     </para>
/// </remarks>
public abstract class ScriptAnalyzer
{
    /// <param name="lines">The script's raw lines. Null is treated as an empty script.</param>
    protected ScriptAnalyzer(string[]? lines)
    {
        Lines = lines ?? [];
    }

    /// <summary>The script's raw lines, and the coordinate system every result is reported in.</summary>
    protected string[] Lines { get; }

    /// <summary>
    ///     The lines joined for a parser that wants one string. Joined with <c>\n</c> only: a line that
    ///     kept its <c>\r</c> still ends up a single line break, so positions stay aligned either way.
    /// </summary>
    protected string Source => field ??= string.Join('\n', Lines);

    /// <summary>What a reduction needs to validate its spans against the line array.</summary>
    protected ScriptReductionContext ReductionContext => new(Lines);

    /// <summary>Every constant the script declares within the requested scopes, in source order.</summary>
    /// <param name="scopes">Which declaration scopes to descend into.</param>
    /// <returns>The constants found; empty if the script is unreadable or fails to parse.</returns>
    public abstract ScriptConstantSymbol[] GetConstants(ScriptConstantScopes scopes);

    /// <summary>Whether a replacement value would still be valid where its constant sits.</summary>
    /// <param name="constant">The constant being edited.</param>
    /// <param name="editedText">Replacement text as shown in the editor, without delimiters.</param>
    /// <returns>What is wrong with it, or <see cref="ScriptValueProblem.None" />.</returns>
    /// <remarks>
    ///     Cheap enough to run while typing: the replacement is parsed on its own, not the whole script.
    ///     Both checks defer to the language's own parser rather than matching literal formats by hand,
    ///     so suffixes, digit separators and alternate bases are all handled for free.
    /// </remarks>
    public abstract ScriptValueProblem ValidateValue(ScriptConstantSymbol constant, string editedText);

    /// <summary>
    ///     Whether a value of one kind is acceptable where another is declared. Only widening an integer
    ///     literal into a real number qualifies - <c>const double RATE = 10;</c> is legal in both
    ///     languages, the reverse is not.
    /// </summary>
    /// <param name="declared">Kind the declaration calls for.</param>
    /// <param name="actual">Kind the replacement actually parsed as.</param>
    /// <returns>True when the replacement fits.</returns>
    protected static bool IsAssignable(ScriptValueKind declared, ScriptValueKind actual) =>
        declared == actual || (declared == ScriptValueKind.Float && actual == ScriptValueKind.Integer);
}
