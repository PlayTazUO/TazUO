#nullable enable

using System;

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
///     Reads and rewrites a recorded span in a script's line array. The single place that reconciles a
///     parser's idea of where something is with the lines that actually get written, so a parser whose
///     column convention does not match fails here instead of corrupting a line.
/// </summary>
public static class ScriptSpanWriter
{
    /// <summary>
    ///     Whether <paramref name="lines" /> still holds exactly what the parser recorded at
    ///     <paramref name="value" />'s position.
    /// </summary>
    /// <param name="lines">The script's lines.</param>
    /// <param name="value">Span to verify.</param>
    /// <returns>False if the span is out of range or the text there has changed.</returns>
    public static bool Matches(string[] lines, ScriptValue value)
    {
        if (!value.Range.IsSingleLine)
            return false;

        int line = value.Range.Start.Line;
        int column = value.Range.Start.Column;

        // The guard here is not truly necessary (#nullable takes care of this) but left in just in case.
        if (lines is null || line < 0 || line >= lines.Length || column < 0)
            return false;

        string text = lines[line];
        string spanText = value.SpanText;

        if (spanText.Length == 0 || column + spanText.Length > text.Length)
            return false;

        return string.CompareOrdinal(text, column, spanText, 0, spanText.Length) == 0;
    }

    /// <summary>
    ///     Swaps a new value into its span, restoring whatever delimiters the original had.
    /// </summary>
    /// <param name="lines">Lines to edit, modified in place.</param>
    /// <param name="value">Span to overwrite.</param>
    /// <param name="replacement">Replacement text, without delimiters.</param>
    /// <returns>False if the span no longer holds what was parsed, in which case nothing is written.</returns>
    /// <remarks>
    ///     Several spans on one line must be written in descending column order, otherwise an earlier
    ///     write shifts the offsets of every span to its right.
    /// </remarks>
    public static bool TryWrite(string[] lines, ScriptValue value, string replacement)
    {
        if (!Matches(lines, value))
            return false;

        int line = value.Range.Start.Line;
        int column = value.Range.Start.Column;
        string text = lines[line];

        lines[line] = string.Concat(
            text.AsSpan(0, column),
            value.Render(replacement),
            text.AsSpan(column + value.SpanText.Length)
        );

        return true;
    }
}
