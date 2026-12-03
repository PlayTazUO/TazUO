#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.LegionScripting.Analysis;

namespace ClassicUO.Game.UI.MyraWindows.Widgets;

/// <summary>One element of a collection constant while it is being edited.</summary>
/// <param name="Prefix">Opening string delimiter, or empty.</param>
/// <param name="Text">The editable text.</param>
/// <param name="Suffix">Closing string delimiter, or empty.</param>
internal readonly record struct ScriptConstantElementEdit(string Prefix, string Text, string Suffix)
{
    /// <summary>The element as it would appear in source.</summary>
    public string Render() => Prefix + Text + Suffix;
}

/// <summary>
/// A parsed constant plus the value currently shown in the editor. The analysed symbol is immutable,
/// so everything a user changes lives here and nothing is written until the window saves.
/// </summary>
internal sealed class ScriptConstantEdit
{
    /// <summary>The constant as the analyzer found it.</summary>
    public ScriptConstantSymbol Constant { get; }

    /// <summary>The value as edited, without the declaration's string delimiters.</summary>
    public string EditValue { get; set; }

    /// <summary>What is wrong with <see cref="EditValue" />, as of the last validation pass.</summary>
    public ScriptValueProblem Problem { get; set; }

    /// <summary>Whether the value differs from what was parsed.</summary>
    public bool IsDirty => EditValue != Constant.Value.Text;

    /// <param name="constant">Constant this entry edits.</param>
    public ScriptConstantEdit(ScriptConstantSymbol constant)
    {
        Constant = constant;
        EditValue = constant.Value.Text;
    }

    /// <summary>The element list a collection's editor starts from, each with its own delimiters.</summary>
    /// <returns>One entry per parsed element; empty for any other kind.</returns>
    public List<ScriptConstantElementEdit> SnapshotElements() => Constant.Elements
        .Select(element => new ScriptConstantElementEdit(element.Prefix, element.Text, element.Suffix))
        .ToList();

    /// <summary>
    /// Rebuilds a collection literal around a new element list, keeping the original's brackets and
    /// separator so a C# <c>new[] { … }</c> never silently becomes a collection expression.
    /// </summary>
    /// <param name="elements">Elements to write, in order.</param>
    /// <returns>The replacement value text, without the declaration's own delimiters.</returns>
    public string RenderElements(IReadOnlyList<ScriptConstantElementEdit> elements)
    {
        string text = Constant.Value.Text;
        int origin = Constant.Value.Range.Start.Column + Constant.Value.Prefix.Length;
        ScriptValue[] parsed = Constant.Elements;

        // Nothing parsed means no layout to preserve and nowhere to put the result. Callers are
        // expected not to offer an element editor in that case; the value is left untouched here.
        if (parsed.Length == 0)
            return text;

        int firstStart = parsed[0].Range.Start.Column - origin;
        int lastEnd = parsed[^1].Range.Start.Column - origin + parsed[^1].SpanLength;

        if (firstStart < 0 || lastEnd > text.Length || lastEnd < firstStart)
            return text;

        string separator = SeparatorBetweenElements(text, origin, parsed);

        return string.Concat(
            text.AsSpan(0, firstStart),
            string.Join(separator, elements.Select(element => element.Render())),
            text.AsSpan(lastEnd)
        );
    }

    /// <summary>The text sitting between the first two elements, or a plain comma when there is only one.</summary>
    private static string SeparatorBetweenElements(string text, int origin, ScriptValue[] parsed)
    {
        if (parsed.Length < 2)
            return ", ";

        int gapStart = parsed[0].Range.Start.Column - origin + parsed[0].SpanLength;
        int gapEnd = parsed[1].Range.Start.Column - origin;

        if (gapStart < 0 || gapEnd > text.Length || gapEnd <= gapStart)
            return ", ";

        return text.Substring(gapStart, gapEnd - gapStart);
    }
}
