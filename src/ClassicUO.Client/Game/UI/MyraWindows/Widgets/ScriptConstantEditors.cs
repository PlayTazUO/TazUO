#nullable enable
using System;
using ClassicUO.Configuration;
using ClassicUO.Game.UI.MyraWindows.Theme;
using ClassicUO.LegionScripting.Analysis;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows.Widgets;

/// <summary>A value cell, paired with the check that keeps its problem glyph current.</summary>
/// <param name="Widget">The cell to put in the grid.</param>
/// <param name="Validate">Re-runs validation and updates the cell's own glyph. Cheap when nothing changed.</param>
internal readonly record struct ScriptConstantValueCell(Widget Widget, Action Validate);

/// <summary>
/// Builds the editor a constant's value gets, chosen by the shape of what is actually written there.
/// </summary>
/// <remarks>
/// Editors are picked from <see cref="ScriptConstantSymbol.Kind" /> and never from the declared type,
/// so an expression keeps its text box: offering <c>const bool B = flagA &amp;&amp; flagB;</c> as a
/// two-state toggle would destroy it on the first click.
/// </remarks>
internal static class ScriptConstantEditors
{
    /// <summary>Builds the value cell for one constant.</summary>
    /// <param name="entry">Entry being edited.</param>
    /// <param name="analyzer">Analyzer for the script's language, used to validate edits.</param>
    /// <param name="onChanged">Raised after any edit, so the window can track unsaved state.</param>
    /// <param name="onValueReplaced">Raised when an editor rewrites the value wholesale and the row needs rebuilding.</param>
    /// <returns>The cell and its validator.</returns>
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

        // The marker slot holds at most one of a padlock or a warning, and the two are mutually
        // exclusive - a row that cannot be edited can never have an invalid edit. Built on demand so
        // the overwhelmingly common case, a row with neither, costs no widget at all.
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

    /// <summary>The ✓/✗ cell telling the user whether their edit can be checked against a type at all.</summary>
    /// <param name="constant">Constant the cell describes.</param>
    /// <returns>A glyph with an explanatory tooltip.</returns>
    public static Widget BuildTypeCheckedCell(ScriptConstantSymbol constant)
    {
        if (constant.IsTypeCheckable)
        {
            return MyraLabel.Symbol("✓", GLYPH_SIZE)
                .With(label => label.HorizontalAlignment = HorizontalAlignment.Stretch)
                .With(label => label.Tooltip = TazLang.Get(
                    "script_constants_typechecked_yes",
                    [KindWord(constant.ValidationKind)]
                ));
        }

        return MyraLabel.Symbol("✗", GLYPH_SIZE, MyraTheme.Current.DisabledText)
            .With(label => label.HorizontalAlignment = HorizontalAlignment.Stretch)
            .With(label => label.Tooltip = TazLang.Get("script_constants_typechecked_no"));
    }

    private const int GLYPH_SIZE = 20;

    /// <summary>Padlock, from the symbol font - the body font carries no such glyph.</summary>
    private const string LOCK_GLYPH = "\U0001F512";

    /// <summary>
    /// Bounds on how much room a value editor asks for. A floor so a short value still gets a usable
    /// box, and a ceiling so a long one cannot widen the window - the grid column takes its width from
    /// the widest cell, and the window from the grid, so an unbounded editor made every keystroke
    /// move the layout. Between the two the editor still stretches into whatever the column gets.
    /// </summary>
    private const int EDITOR_MIN_WIDTH = 120;

    private const int EDITOR_MAX_WIDTH = 260;

    /// <summary>
    /// Breathing room either side of an editor. It stretches to fill its column, so without this it
    /// sits flush against the cell borders.
    /// </summary>
    private const int EDITOR_MARGIN_HORIZONTAL = 3;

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

    /// <summary>
    /// A value spread over several lines cannot be rewritten by line and column, so it is shown
    /// rather than hidden - the user can still see what it is set to.
    /// </summary>
    /// <summary>
    /// A value that cannot be rewritten by line and column. Shown as a label rather than a disabled
    /// input, because a greyed-out box still reads as something you could type into.
    /// </summary>
    private static MyraLabel BuildReadOnlyEditor(ScriptConstantEdit entry)
    {
        var label = MyraLabel.Hint(Display(entry).ReplaceLineEndings(" "));
        label.Tooltip = ValueTooltip(entry);
        label.HorizontalAlignment = HorizontalAlignment.Stretch;

        return label;
    }

    private static MyraInputBox BuildTextEditor(ScriptConstantEdit entry, Action onChanged)
    {
        MyraInputBox box = Bounded(new MyraInputBox
        {
            Text = Display(entry),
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

    /// <summary>
    /// A two-state picker whose values come from the literal the script already uses, so C# keeps
    /// <c>true</c>/<c>false</c> and Python keeps <c>True</c>/<c>False</c>.
    /// </summary>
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

    /// <summary>
    /// The casing a boolean has to be written back in, taken from how it is written now. Both
    /// languages reject the other's spelling, so guessing is not an option.
    /// </summary>
    private static (string True, string False) BooleanLiterals(string current) =>
        current.Trim().StartsWith('t') || current.Trim().StartsWith('f') ? ("true", "false") : ("True", "False");

    private static HorizontalStackPanel BuildCollectionEditor(ScriptConstantEdit entry, Action onChanged, Action onValueReplaced)
    {
        var row = new HorizontalStackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Stretch };

        MyraInputBox preview = Bounded(new MyraInputBox
        {
            Text = Display(entry),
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

    /// <summary>
    /// A constant's expected kind in plain words. The enum names are the wrong register for a
    /// tooltip a non-programmer reads.
    /// </summary>
    private static string KindWord(ScriptValueKind? kind) => kind switch
    {
        ScriptValueKind.Integer => TazLang.Get("script_constants_kind_integer"),
        ScriptValueKind.Float => TazLang.Get("script_constants_kind_float"),
        ScriptValueKind.Boolean => TazLang.Get("script_constants_kind_boolean"),
        ScriptValueKind.String => TazLang.Get("script_constants_kind_string"),
        _ => string.Empty,
    };

    /// <summary>What the cell shows, which for a collection is a normalised element list.</summary>
    private static string Display(ScriptConstantEdit entry) => entry.DisplayValue;

    /// <summary>A marker glyph for the slot beside an editor.</summary>
    /// <param name="glyph">Character to draw, from the symbol font.</param>
    /// <param name="color">Glyph colour.</param>
    /// <param name="tooltip">Why the marker is there.</param>
    /// <returns>The glyph label.</returns>
    private static MyraLabel Marker(string glyph, Color color, string? tooltip)
    {
        var label = MyraLabel.Symbol(glyph, GLYPH_SIZE, color);
        label.Tooltip = tooltip;
        return label;
    }

    private static string? ProblemTooltip(ScriptConstantEdit entry) => entry.Problem switch
    {
        ScriptValueProblem.Syntax => TazLang.Get("script_constants_problem_syntax"),
        ScriptValueProblem.Type => TazLang.Get("script_constants_problem_type", [KindWord(entry.Constant.ValidationKind)]),
        _ => null,
    };

    /// <summary>
    /// The verbatim source, and what it used to be once edited. The cell shows a normalised form for
    /// collections and is width-bounded besides, so the real text is only legible on hover.
    /// </summary>
    /// <param name="entry">Entry being described.</param>
    /// <returns>The tooltip text, or null when there is nothing to show.</returns>
    private static string? ValueTooltip(ScriptConstantEdit entry)
    {
        if (entry.IsDirty)
            return TazLang.Get("script_constants_value_changed", [entry.EditValue, entry.Constant.Value.Text]);

        return string.IsNullOrEmpty(entry.EditValue) ? null : entry.EditValue;
    }

    /// <summary>
    /// Bounds an editor's appetite for width and lets it stretch into whatever it is given.
    /// </summary>
    /// <param name="editor">Editor to bound; returned for chaining.</param>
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

    /// <summary>Applies a touch-up to a freshly built widget without needing a local for it.</summary>
    private static TWidget With<TWidget>(this TWidget widget, Action<TWidget> configure) where TWidget : Widget
    {
        configure(widget);

        return widget;
    }
}
