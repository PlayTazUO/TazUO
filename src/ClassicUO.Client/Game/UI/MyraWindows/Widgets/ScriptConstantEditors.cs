#nullable enable
using System;
using ClassicUO.Configuration;
using ClassicUO.Game.UI.MyraWindows.Theme;
using ClassicUO.LegionScripting.Analysis;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows.Widgets;

/// <summary>A value cell, paired with the check that keeps its problem glyph current</summary>
/// <param name="Widget">The cell to put in the grid</param>
/// <param name="Validate">Re-runs validation and updates the glyph; cheap when nothing changed</param>
internal readonly record struct ScriptConstantValueCell(Widget Widget, Action Validate);

/// <summary>Builds the editor a constant's value gets, chosen by what is actually written there</summary>
/// <remarks>
/// Editors come from <see cref="ScriptConstantSymbol.Kind" />, never the declared type, so an
/// expression keeps its text box - offering <c>const bool B = flagA &amp;&amp; flagB;</c> as a toggle
/// would destroy it on the first click.
/// </remarks>
internal static class ScriptConstantEditors
{
    private const int GLYPH_SIZE = 20;

    /// <summary>Padlock, from the symbol font - the body font carries no such glyph</summary>
    private const string LOCK_GLYPH = "\U0001F512";

    /// <summary>
    /// Bounds on how much room a value editor asks for. Unbounded, the column takes its width from the
    /// widest cell and the window from the column, so every keystroke moved the layout.
    /// </summary>
    private const int EDITOR_MIN_WIDTH = 120;

    private const int EDITOR_MAX_WIDTH = 260;

    /// <summary>Breathing room either side of an editor, which otherwise sits flush against the cell</summary>
    private const int EDITOR_MARGIN_HORIZONTAL = 3;

    /// <summary>Builds the value cell for one constant</summary>
    /// <param name="entry">Entry being edited</param>
    /// <param name="analyzer">Analyzer for the script's language, used to validate edits</param>
    /// <param name="onChanged">Raised after any edit, so the window can track unsaved state</param>
    /// <param name="onValueReplaced">Raised when an editor rewrites the value wholesale, so the row can be rebuilt</param>
    /// <returns>The cell and its validator</returns>
    public static ScriptConstantValueCell Build(
        ScriptConstantEdit entry,
        ScriptAnalyzer analyzer,
        Action onChanged,
        Action onValueReplaced
    )
    {
        Widget editor = BuildEditor(entry, onChanged, onValueReplaced);

        var cell = new HorizontalStackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Stretch };
        StackPanel.SetProportionType(editor, ProportionType.Fill);
        cell.Widgets.Add(editor);

        // Padlock and warning are mutually exclusive - a row that cannot be edited can never hold an
        // invalid edit. Built on demand, so the common case of neither costs no widget.
        if (!entry.Constant.IsEditableInPlace)
            cell.Widgets.Add(Marker(LOCK_GLYPH, MyraTheme.Current.DisabledText, TazLang.Get("script_constants_locked")));

        MyraLabel? warning = null;

        void Validate()
        {
            entry.Problem = entry.IsDirty
                ? analyzer.ValidateValue(entry.Constant, entry.EditValue)
                : ScriptValueProblem.None;

            if (entry.Problem == ScriptValueProblem.None)
            {
                if (warning is not null)
                    warning.Visible = false;

                return;
            }

            if (warning is null)
            {
                warning = Marker(StyleConstantsDefaults.WarningLabelIconText, MyraTheme.Current.Notice, null);
                StackPanel.SetProportionType(warning, ProportionType.Auto);
                cell.Widgets.Add(warning);
            }

            warning.Visible = true;
            warning.Tooltip = ProblemTooltip(entry);
        }

        return new ScriptConstantValueCell(cell, Validate);
    }

    /// <summary>The ✓/✗ cell saying whether an edit can be checked against a type at all</summary>
    /// <param name="constant">Constant the cell describes</param>
    /// <returns>A glyph with an explanatory tooltip</returns>
    public static Widget BuildTypeCheckedCell(ScriptConstantSymbol constant)
    {
        MyraLabel cell = constant.IsTypeCheckable
            ? MyraLabel.Symbol("✓", GLYPH_SIZE)
            : MyraLabel.Symbol("✗", GLYPH_SIZE, MyraTheme.Current.DisabledText);

        cell.HorizontalAlignment = HorizontalAlignment.Stretch;
        cell.Tooltip = constant.IsTypeCheckable
            ? TazLang.Get("script_constants_typechecked_yes", [KindWord(constant.ValidationKind)])
            : TazLang.Get("script_constants_typechecked_no");

        return cell;
    }

    /// <summary>Picks and builds the editor for one entry's value</summary>
    /// <param name="entry">Entry being edited</param>
    /// <param name="onChanged">Raised after any edit</param>
    /// <param name="onValueReplaced">Raised when the value is rewritten wholesale</param>
    /// <returns>The editor widget</returns>
    private static Widget BuildEditor(ScriptConstantEdit entry, Action onChanged, Action onValueReplaced)
    {
        if (!entry.Constant.IsEditableInPlace)
            return BuildReadOnlyEditor(entry);

        if (entry.CanEditElements)
            return BuildCollectionEditor(entry, onChanged, onValueReplaced);

        return entry.Constant.Kind == ScriptValueKind.Boolean
            ? BuildBooleanEditor(entry, onChanged)
            : BuildTextEditor(entry, onChanged);
    }

    /// <summary>A value that cannot be rewritten by line and column</summary>
    /// <param name="entry">Entry to show</param>
    /// <returns>The label</returns>
    /// <remarks>A label, not a disabled input - a greyed-out box still reads as something typeable</remarks>
    private static MyraLabel BuildReadOnlyEditor(ScriptConstantEdit entry)
    {
        var label = MyraLabel.Hint(entry.DisplayValue.ReplaceLineEndings(" "));
        label.Tooltip = ValueTooltip(entry);
        label.HorizontalAlignment = HorizontalAlignment.Stretch;

        return label;
    }

    /// <summary>A free-text box, for a value with no richer editor</summary>
    /// <param name="entry">Entry being edited</param>
    /// <param name="onChanged">Raised after any edit</param>
    /// <returns>The box</returns>
    private static MyraInputBox BuildTextEditor(ScriptConstantEdit entry, Action onChanged)
    {
        MyraInputBox box = Bounded(new MyraInputBox
        {
            Text = entry.DisplayValue,
            Tooltip = ValueTooltip(entry),
        });

        box.TextChangedByUser += (_, _) =>
        {
            entry.EditValue = box.Text ?? string.Empty;
            box.Tooltip = ValueTooltip(entry);
            onChanged();
        };

        return box;
    }

    /// <summary>A two-state picker, spelled the way the script already spells it</summary>
    /// <param name="entry">Entry being edited</param>
    /// <param name="onChanged">Raised after any edit</param>
    /// <returns>The picker</returns>
    private static ComboView BuildBooleanEditor(ScriptConstantEdit entry, Action onChanged)
    {
        (string trueText, string falseText) = BooleanLiterals(entry.Constant.Value.Text);

        ComboView combo = Bounded(new ComboView { Tooltip = ValueTooltip(entry) });
        combo.ListView.Widgets.Add(new Label { Text = trueText });
        combo.ListView.Widgets.Add(new Label { Text = falseText });
        combo.ListView.SelectedIndex = entry.EditValue.Trim().Equals(trueText, StringComparison.OrdinalIgnoreCase) ? 0 : 1;

        combo.ListView.SelectedIndexChanged += (_, _) =>
        {
            if (combo.ListView.SelectedIndex is not { } selected)
                return;

            entry.EditValue = selected == 0 ? trueText : falseText;
            combo.Tooltip = ValueTooltip(entry);
            onChanged();
        };

        return combo;
    }

    /// <summary>The casing a boolean must be written back in, taken from how it is written now</summary>
    /// <param name="current">The value as the script spells it</param>
    /// <returns>The true and false literals to offer</returns>
    /// <remarks>Each language rejects the other's spelling, so guessing is not an option</remarks>
    private static (string True, string False) BooleanLiterals(string current) =>
        current.Trim().StartsWith('t') || current.Trim().StartsWith('f') ? ("true", "false") : ("True", "False");

    /// <summary>A read-only preview of the elements, plus a button opening the element dialog</summary>
    /// <param name="entry">Entry being edited</param>
    /// <param name="onChanged">Raised after any edit</param>
    /// <param name="onValueReplaced">Raised once the dialog commits, so the row can be rebuilt</param>
    /// <returns>The editor row</returns>
    private static HorizontalStackPanel BuildCollectionEditor(ScriptConstantEdit entry, Action onChanged, Action onValueReplaced)
    {
        var row = new HorizontalStackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Stretch };

        MyraInputBox preview = Bounded(new MyraInputBox
        {
            Text = entry.DisplayValue,
            Enabled = false,
            Tooltip = ValueTooltip(entry),
        });

        var edit = new MyraButton(
            TazLang.Get("script_constants_edit_elements"),
            () => ScriptConstantElementsDialog.Show(entry, onChanged, onValueReplaced)
        )
        {
            Tooltip = TazLang.Get("script_constants_edit_elements_tooltip"),
        };

        StackPanel.SetProportionType(preview, ProportionType.Fill);
        StackPanel.SetProportionType(edit, ProportionType.Auto);
        row.Widgets.Add(preview);
        row.Widgets.Add(edit);

        return row;
    }

    /// <summary>A constant's expected kind in plain words, for a tooltip a non-programmer reads</summary>
    /// <param name="kind">Kind to name</param>
    /// <returns>The localized word, or empty when there is nothing to name</returns>
    private static string KindWord(ScriptValueKind? kind) => kind switch
    {
        ScriptValueKind.Integer => TazLang.Get("script_constants_kind_integer"),
        ScriptValueKind.Float => TazLang.Get("script_constants_kind_float"),
        ScriptValueKind.Boolean => TazLang.Get("script_constants_kind_boolean"),
        ScriptValueKind.String => TazLang.Get("script_constants_kind_string"),
        _ => string.Empty,
    };

    /// <summary>A marker glyph for the slot beside an editor</summary>
    /// <param name="glyph">Character to draw, from the symbol font</param>
    /// <param name="color">Glyph color</param>
    /// <param name="tooltip">Why the marker is there</param>
    /// <returns>The glyph label</returns>
    private static MyraLabel Marker(string glyph, Color color, string? tooltip)
    {
        var label = MyraLabel.Symbol(glyph, GLYPH_SIZE, color);
        label.Tooltip = tooltip;
        return label;
    }

    /// <summary>Explains the entry's current validation problem</summary>
    /// <param name="entry">Entry to describe</param>
    /// <returns>The tooltip text, or null when nothing is wrong</returns>
    private static string? ProblemTooltip(ScriptConstantEdit entry) => entry.Problem switch
    {
        ScriptValueProblem.Syntax => TazLang.Get("script_constants_problem_syntax"),
        ScriptValueProblem.Type => TazLang.Get("script_constants_problem_type", [KindWord(entry.Constant.ValidationKind)]),
        _ => null,
    };

    /// <summary>The verbatim source, and what it used to be once edited</summary>
    /// <param name="entry">Entry being described</param>
    /// <returns>The tooltip text, or null when there is nothing to show</returns>
    /// <remarks>The cell shows a normalized, width-bounded form, so the real text is only legible here</remarks>
    private static string? ValueTooltip(ScriptConstantEdit entry)
    {
        if (entry.IsDirty)
            return TazLang.Get("script_constants_value_changed", [entry.EditValue, entry.Constant.Value.Text]);

        return string.IsNullOrEmpty(entry.EditValue) ? null : entry.EditValue;
    }

    /// <summary>Bounds an editor's appetite for width and lets it stretch into whatever it is given</summary>
    /// <param name="editor">Editor to bound</param>
    /// <typeparam name="TEditor">The editor's own type, so the caller keeps it</typeparam>
    /// <returns>The same editor, for chaining</returns>
    /// <remarks>
    /// <c>MinWidth</c>/<c>MaxWidth</c> rather than <c>Width</c>: a set <c>Width</c> beats
    /// <c>HorizontalAlignment.Stretch</c> in Myra, so the editor would stop filling its column.
    /// </remarks>
    private static TEditor Bounded<TEditor>(TEditor editor) where TEditor : Widget
    {
        editor.MinWidth = EDITOR_MIN_WIDTH;
        editor.MaxWidth = EDITOR_MAX_WIDTH;
        editor.Margin = new Thickness(EDITOR_MARGIN_HORIZONTAL, 0);
        editor.HorizontalAlignment = HorizontalAlignment.Stretch;

        return editor;
    }
}
