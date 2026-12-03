#nullable enable
using System;
using ClassicUO.Configuration;
using ClassicUO.Game.UI.MyraWindows.Theme;
using ClassicUO.LegionScripting.Analysis;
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
        MyraLabel problem = BuildProblemGlyph();
        Widget editor = BuildEditor(entry, onChanged, onValueReplaced);

        var cell = new HorizontalStackPanel { Spacing = 2, HorizontalAlignment = HorizontalAlignment.Stretch };
        cell.Widgets.Add(editor);
        cell.Widgets.Add(problem);

        void Validate()
        {
            entry.Problem = entry.IsDirty ? analyzer.ValidateValue(entry.Constant, entry.EditValue) : ScriptValueProblem.None;
            ApplyProblem(problem, entry);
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
                .With(label => label.Tooltip = TazLang.Get(
                    "script_constants_typechecked_yes",
                    [KindWord(constant.ValidationKind)]
                ));
        }

        return MyraLabel.Symbol("✗", GLYPH_SIZE, MyraTheme.Current.DisabledText)
            .With(label => label.Tooltip = TazLang.Get("script_constants_typechecked_no"));
    }

    private const int GLYPH_SIZE = 20;

    private static Widget BuildEditor(ScriptConstantEdit entry, Action onChanged, Action onValueReplaced)
    {
        if (!entry.Constant.IsEditableInPlace)
            return BuildReadOnlyEditor(entry);

        // An element editor needs element spans to rewrite, so an empty collection falls back to the
        // text box rather than offering a dialog whose result could not be placed.
        if (entry.Constant.Kind == ScriptValueKind.Collection && entry.Constant.Elements.Length > 0)
            return BuildCollectionEditor(entry, onChanged, onValueReplaced);

        return entry.Constant.Kind == ScriptValueKind.Boolean
            ? BuildBooleanEditor(entry, onChanged)
            : BuildTextEditor(entry, onChanged);
    }

    /// <summary>
    /// A value spread over several lines cannot be rewritten by line and column, so it is shown
    /// rather than hidden - the user can still see what it is set to.
    /// </summary>
    private static MyraInputBox BuildReadOnlyEditor(ScriptConstantEdit entry) => new()
    {
        Text = entry.EditValue.ReplaceLineEndings(" "),
        Enabled = false,
        Tooltip = TazLang.Get("script_constants_multiline_readonly"),
    };

    private static MyraInputBox BuildTextEditor(ScriptConstantEdit entry, Action onChanged)
    {
        var box = new MyraInputBox { Text = entry.EditValue, HorizontalAlignment = HorizontalAlignment.Stretch };

        box.TextChangedByUser += (_, _) =>
        {
            entry.EditValue = box.Text ?? string.Empty;
            box.Tooltip = OriginalTooltip(entry);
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

        var combo = new ComboView();
        combo.ListView.Widgets.Add(new Label { Text = trueText });
        combo.ListView.Widgets.Add(new Label { Text = falseText });
        combo.ListView.SelectedIndex = entry.EditValue.Trim().Equals(trueText, StringComparison.OrdinalIgnoreCase) ? 0 : 1;

        combo.ListView.SelectedIndexChanged += (_, _) =>
        {
            if (combo.ListView.SelectedIndex is not { } selected)
                return;

            entry.EditValue = selected == 0 ? trueText : falseText;
            combo.Tooltip = OriginalTooltip(entry);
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

        row.Widgets.Add(new MyraInputBox
        {
            Text = entry.EditValue,
            Enabled = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Tooltip = OriginalTooltip(entry),
        });

        row.Widgets.Add(new MyraButton(
            TazLang.Get("script_constants_edit_elements"),
            () => ScriptConstantElementsDialog.Show(entry, onChanged, onValueReplaced)
        )
        {
            Tooltip = TazLang.Get("script_constants_edit_elements_tooltip"),
        });

        return row;
    }

    private static MyraLabel BuildProblemGlyph() =>
        MyraLabel.Symbol(StyleConstantsDefaults.WarningLabelIconText, GLYPH_SIZE, MyraTheme.Current.Notice)
            .With(label => label.Visible = false);

    private static void ApplyProblem(MyraLabel glyph, ScriptConstantEdit entry)
    {
        glyph.Visible = entry.Problem != ScriptValueProblem.None;
        glyph.Tooltip = entry.Problem switch
        {
            ScriptValueProblem.Syntax => TazLang.Get("script_constants_problem_syntax"),
            ScriptValueProblem.Type => TazLang.Get(
                "script_constants_problem_type",
                [KindWord(entry.Constant.ValidationKind)]
            ),
            _ => null,
        };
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

    private static string? OriginalTooltip(ScriptConstantEdit entry) => entry.IsDirty
        ? TazLang.GetEx("script_constants_original", "Original: {0}", [entry.Constant.Value.Text])
        : null;

    /// <summary>Applies a touch-up to a freshly built widget without needing a local for it.</summary>
    private static TWidget With<TWidget>(this TWidget widget, Action<TWidget> configure) where TWidget : Widget
    {
        configure(widget);

        return widget;
    }
}
