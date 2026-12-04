#nullable enable

namespace ClassicUO.LegionScripting.Analysis;

/// <summary>
///     A rewritable piece of a script: where it sits, and the delimiters that have to go back around it.
/// </summary>
/// <remarks>
///     <see cref="Text" /> is what a user edits, so a string literal's quotes are peeled off into
///     <see cref="Prefix" />/<see cref="Suffix" /> and restored by <see cref="Render" />. The text
///     between them stays verbatim source - escapes stay escaped - which is what makes the round trip
///     lossless.
/// </remarks>
public sealed class ScriptValue
{
    /// <summary>Region the whole span occupies, delimiters included.</summary>
    public required ScriptRange Range { get; init; }

    /// <summary>Opening delimiter with any literal prefix (<c>"</c>, <c>'''</c>, <c>f"</c>, <c>@"</c>); empty for non-strings.</summary>
    public required string Prefix { get; init; }

    /// <summary>The editable text: initializer source with any string delimiters removed.</summary>
    public required string Text { get; init; }

    /// <summary>Closing delimiter; empty for non-strings.</summary>
    public required string Suffix { get; init; }

    /// <summary>Length of the span on its line, delimiters included.</summary>
    public int SpanLength => Prefix.Length + Text.Length + Suffix.Length;

    /// <summary>The span exactly as it appears in the file. Compare against the line to detect a stale span.</summary>
    public string SpanText => Render(Text);

    /// <summary>Wraps an edited value back into this span's own delimiters.</summary>
    /// <param name="value">Replacement text, without delimiters.</param>
    /// <returns>The source text to write at <see cref="Range" />.</returns>
    public string Render(string value) => Prefix.Length == 0 && Suffix.Length == 0 ? value : Prefix + value + Suffix;
}
