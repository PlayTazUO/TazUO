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
///     A parsed constant plus the value currently shown in the editor. The analysed symbol is immutable,
///     so everything a user changes lives here and nothing is written until the window saves.
/// </summary>
internal sealed class ScriptConstantEdit
{
    /// <summary>The constant as the analyzer found it.</summary>
    public ScriptConstantSymbol Constant { get; }

    /// <summary>The value as edited, in source form, without the declaration's string delimiters.</summary>
    public string EditValue
    {
        get;
        set
        {
            field = value;
            IsDirty = value != Constant.Value.Text;
        }
    }

    /// <summary>What is wrong with <see cref="EditValue" />, as of the last validation pass.</summary>
    public ScriptValueProblem Problem { get; set; }

    /// <summary>
    ///     Whether the value differs from what was parsed.
    /// </summary>
    /// <remarks>
    ///     Settled once per edit rather than per read: the window asks every entry on each keystroke,
    ///     and a comparison per entry per keystroke is a string compare the edited entry already did.
    /// </remarks>
    public bool IsDirty { get; private set; }

    /// <param name="constant">Constant this entry edits.</param>
    public ScriptConstantEdit(ScriptConstantSymbol constant)
    {
        Constant = constant;
        EditValue = constant.Value.Text;
    }

    /// <summary>
    ///     The element list, created from the parsed elements on first use and edited in place
    ///     thereafter. The single source of truth for both the display and the written value.
    /// </summary>
    public List<ScriptConstantElementEdit> Elements => _elements ??= Constant.Elements
        .Select(element => new ScriptConstantElementEdit(element.Prefix, element.Text, element.Suffix))
        .ToList();

    private List<ScriptConstantElementEdit>? _elements;

    /// <summary>Whether the element editor can be offered: single-line, with brackets to write into.</summary>
    public bool CanEditElements => Constant.Kind == ScriptValueKind.Collection
                                   && Constant.IsEditableInPlace
                                   && Constant.ElementsRange is not null;

    /// <summary>
    ///     Whether the value is shown as a plain element list rather than as its own source.
    /// </summary>
    /// <remarks>
    ///     Only where the value is never typed into directly - the element dialog, or a locked row.
    ///     A collection that falls back to a free-text box must show its real source, or the user would
    ///     be editing a rendering: typing into a normalised <c>[1, 2]</c> would rewrite Python's bracketless
    ///     <c>PAIR = 1, 2</c> into a list, which is a different type.
    /// </remarks>
    public bool ShowsElementList => Constant.Kind == ScriptValueKind.Collection
                                    && (Constant.Elements.Length > 0 || Constant.ElementsRange is not null)
                                    && (CanEditElements || !Constant.IsEditableInPlace);

    /// <summary>
    ///     What the value cell shows. A collection is normalised to square brackets whatever its source
    ///     syntax; everything else is its own source text. The verbatim source stays in the tooltip.
    /// </summary>
    public string DisplayValue => ShowsElementList
        ? "[" + string.Join(", ", Elements.Select(element => element.Render())) + "]"
        : EditValue;

    /// <summary>Accepts an edited element list and rebuilds the value from it.</summary>
    /// <param name="edited">Elements to keep, in order.</param>
    public void CommitElements(IReadOnlyList<ScriptConstantElementEdit> edited)
    {
        _elements = [..edited];
        EditValue = RenderElements(_elements);
    }

    /// <summary>
    ///     Rebuilds the value by writing an element list between the collection's own brackets, so a
    ///     C# <c>new[] { … }</c> never silently becomes a collection expression.
    /// </summary>
    /// <param name="elements">Elements to write, in order.</param>
    /// <returns>The replacement value text, without the declaration's own delimiters.</returns>
    private string RenderElements(IReadOnlyList<ScriptConstantElementEdit> elements)
    {
        string text = Constant.Value.Text;

        if (!CanEditElements || Constant.ElementsRange is not { } inner)
            return text;

        int origin = Constant.Value.Range.Start.Column;
        int start = inner.Start.Column - origin;
        int end = inner.End.Column - origin;

        if (start < 0 || end > text.Length || end < start)
            return text;

        string original = text.Substring(start, end - start);
        string joined = string.Join(SeparatorIn(original), elements.Select(element => element.Render()));

        // A tuple of one is only a tuple because of its trailing comma; dropping it would quietly
        // turn `(1,)` into the integer `1`.
        if (joined.Length > 0 && original.TrimEnd().EndsWith(','))
            joined += ",";

        (string padLeft, string padRight) = PaddingIn(original);

        return string.Concat(text.AsSpan(0, start), padLeft)
               + joined
               + string.Concat(padRight, text.AsSpan(end));
    }

    /// <summary>The separator the original used between its first two elements, or a plain comma.</summary>
    private string SeparatorIn(string original)
    {
        ScriptValue[] parsed = Constant.Elements;

        if (parsed.Length < 2 || Constant.ElementsRange is not { } inner)
            return ", ";

        int gapStart = parsed[0].Range.Start.Column + parsed[0].SpanLength - inner.Start.Column;
        int gapEnd = parsed[1].Range.Start.Column - inner.Start.Column;

        if (gapStart < 0 || gapEnd > original.Length || gapEnd <= gapStart)
            return ", ";

        return original.Substring(gapStart, gapEnd - gapStart);
    }

    /// <summary>
    ///     The whitespace hugging the inside of the brackets, so <c>new[] { 1, 2 }</c> keeps its breathing
    ///     room and <c>[1, 2]</c> stays tight.
    /// </summary>
    /// <param name="original">The original inner text.</param>
    /// <returns>The padding to re-apply on each side.</returns>
    private static (string Left, string Right) PaddingIn(string original)
    {
        if (original.Length == 0)
            return (string.Empty, string.Empty);

        // All whitespace means an empty collection that was written spaced, so pad both sides evenly
        // rather than trying to split what is there.
        if (original.Trim().Length == 0)
            return (" ", " ");

        int left = 0;

        while (left < original.Length && char.IsWhiteSpace(original[left]))
            left++;

        int right = 0;

        while (right < original.Length - left && char.IsWhiteSpace(original[original.Length - 1 - right]))
            right++;

        return (original.Substring(0, left), original.Substring(original.Length - right, right));
    }
}
