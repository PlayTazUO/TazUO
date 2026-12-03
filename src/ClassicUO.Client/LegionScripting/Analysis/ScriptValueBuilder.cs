#nullable enable

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
/// Turns a parser's raw span into a <see cref="ScriptValue" />. Shared by both languages, and the
/// one place that rejects a span the line array does not agree with, so a parser whose column
/// convention differs drops the value instead of mis-editing a line.
/// </summary>
internal static class ScriptValueBuilder
{
    /// <summary>
    /// Builds a value from a parser's span.
    /// </summary>
    /// <param name="lines">The script's lines; the range indexes this array.</param>
    /// <param name="range">Region the span occupies, as the parser reports it.</param>
    /// <param name="spanText">The span's source text, as the parser sees it.</param>
    /// <param name="isStringLiteral">Whether the parser identified the span as a string literal.</param>
    /// <returns>The value, or null if a single-line span is not where the parser said it was.</returns>
    /// <remarks>
    /// A span covering several lines is returned unverified: line-and-column rewriting cannot touch
    /// it, so it is surfaced read-only rather than dropped, and
    /// <see cref="ScriptSpanWriter.TryWrite" /> refuses it anyway.
    /// </remarks>
    public static ScriptValue? TryCreate(string[] lines, ScriptRange range, string spanText, bool isStringLiteral)
    {
        string prefix = string.Empty;
        string content = spanText;
        string suffix = string.Empty;

        if (isStringLiteral)
            ScriptStringLiteral.Split(spanText, out prefix, out content, out suffix);

        var value = new ScriptValue
        {
            Range = range,
            Prefix = prefix,
            Text = content,
            Suffix = suffix,
        };

        if (!range.IsSingleLine)
            return value;

        return ScriptSpanWriter.Matches(lines, value) ? value : null;
    }
}
