#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using ClassicUO.LegionScripting.Analysis;

namespace ClassicUO.Game.UI.MyraWindows.Widgets;

/// <summary>One element of a collection constant while it is being edited</summary>
/// <param name="Prefix">Opening string delimiter, or empty</param>
/// <param name="Text">The editable text</param>
/// <param name="Suffix">Closing string delimiter, or empty</param>
internal readonly record struct ScriptConstantElementEdit(string Prefix, string Text, string Suffix)
{
    /// <summary>The element as it would appear in source</summary>
    /// <returns>The rendered element</returns>
    public string Render() => Prefix + Text + Suffix;
}

/// <summary>Identity of one constant declaration, stable across a re-analysis of an unchanged file</summary>
/// <param name="FullName">Scope-qualified name</param>
/// <param name="At">Where the declaration starts</param>
internal readonly record struct ScriptConstantKey(string FullName, ScriptPosition At);

/// <summary>An unsaved value, kept apart from the rows so it outlives a re-list that hides its own</summary>
/// <param name="Symbol">Declaration the value belongs to, carrying the span a save writes into</param>
/// <param name="Value">The edited value, in source form, without the declaration's string delimiters</param>
/// <remarks>
///     The span stays usable only while the file is untouched, which is what the save path verifies
///     before it writes anything.
/// </remarks>
internal readonly record struct ScriptConstantDraft(ScriptConstantSymbol Symbol, string Value);

/// <summary>
///     A parsed constant plus the value currently shown in the editor. The analyzed symbol is immutable,
///     so every user change lives here, and nothing is written until the window saves.
/// </summary>
internal sealed class ScriptConstantEdit
{
    /// <summary>The constant as the analyzer found it</summary>
    public ScriptConstantSymbol Constant { get; }

    /// <summary>The value as edited, in source form, without the declaration's string delimiters</summary>
    public string EditValue
    {
        get;
        set
        {
            field = value;
            IsDirty = value != Constant.Value.Text;
        }
    }

    /// <summary>What is wrong with <see cref="EditValue" />, as of the last validation pass</summary>
    public ScriptValueProblem Problem { get; set; }

    /// <summary>Whether the value differs from what was parsed</summary>
    /// <remarks>Settled per edit, not per read - the window asks every entry on each keystroke</remarks>
    public bool IsDirty { get; private set; }

    /// <param name="constant">Constant this entry edits</param>
    public ScriptConstantEdit(ScriptConstantSymbol constant)
    {
        Constant = constant;
        EditValue = constant.Value.Text;
    }

    /// <summary>
    ///     The element list, built from the parsed elements on first use and edited in place after.
    ///     Single source of truth for both the display and the written value.
    /// </summary>
    public List<ScriptConstantElementEdit> Elements => _elements ??= Constant.Elements
        .Select(element => new ScriptConstantElementEdit(element.Prefix, element.Text, element.Suffix))
        .ToList();

    private List<ScriptConstantElementEdit>? _elements;

    /// <summary>Whether the element editor can be offered: single-line, with brackets to write into</summary>
    public bool CanEditElements => Constant is { Kind: ScriptValueKind.Collection, IsEditableInPlace: true, ElementsRange: not null };

    /// <summary>Whether the value is shown as a plain element list rather than as its own source</summary>
    /// <remarks>
    ///     Only where the value is never typed into directly. A collection that falls back to a text box
    ///     must show its real source, or the user edits a rendering: typing into a normalized
    ///     <c>[1, 2]</c> would turn Python's bracketless <c>PAIR = 1, 2</c> into a list.
    /// </remarks>
    public bool ShowsElementList => Constant.Kind == ScriptValueKind.Collection
                                    && (Constant.Elements.Length > 0 || Constant.ElementsRange is not null)
                                    && (CanEditElements || !Constant.IsEditableInPlace);

    /// <summary>
    ///     What the value cell shows: a collection normalized to square brackets, anything else as its
    ///     own source text. The verbatim source stays in the tooltip.
    /// </summary>
    public string DisplayValue => ShowsElementList
        ? "[" + string.Join(", ", Elements.Select(element => element.Render())) + "]"
        : EditValue;

    /// <summary>Accepts an edited element list and rebuilds the value from it</summary>
    /// <param name="edited">Elements to keep, in order</param>
    /// <remarks>
    ///     An unchanged list leaves the value alone. Re-rendering it would normalize the spacing the
    ///     declaration was written with, which reads as an edit nobody made.
    /// </remarks>
    public void CommitElements(IReadOnlyList<ScriptConstantElementEdit> edited)
    {
        if (Elements.SequenceEqual(edited))
            return;

        _elements = [..edited];
        EditValue = RenderElementsCodeFragment(_elements);
    }

    /// <summary>
    ///     Rebuilds the value between the collection's own brackets, so a C# <c>new[] { … }</c> never
    ///     silently becomes a collection expression.
    /// </summary>
    /// <param name="elements">Elements to write, in order</param>
    /// <returns>The replacement value text, without the declaration's own delimiters</returns>
    private string RenderElementsCodeFragment(List<ScriptConstantElementEdit> elements)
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
        // turn `(1,)` into the integer `1`. Parentheses only ever delimit a Python tuple here - every
        // C# collection form the analyzer reports uses brackets or braces.
        bool isSingleTuple = elements.Count == 1 && start > 0 && text[start - 1] == '(';

        if (joined.Length > 0 && (isSingleTuple || original.TrimEnd().EndsWith(',')))
            joined += ",";

        (string padLeft, string padRight) = PaddingIn(original);

        return string.Concat(text.AsSpan(0, start), padLeft)
               + joined
               + string.Concat(padRight, text.AsSpan(end));
    }

    /// <summary>The separator the original used between its first two elements, or a plain comma</summary>
    /// <param name="original">The original inner text</param>
    /// <returns>The separator to join with</returns>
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
    ///     The whitespace hugging the inside of the brackets, so <c>new[] { 1, 2 }</c> keeps its
    ///     breathing room and <c>[1, 2]</c> stays tight.
    /// </summary>
    /// <param name="original">The original inner text</param>
    /// <returns>The padding to re-apply on each side</returns>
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
