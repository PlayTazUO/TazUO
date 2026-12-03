#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.MyraWindows.Theme;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.LegionScripting;
using ClassicUO.LegionScripting.Analysis;
using ClassicUO.LegionScripting.Analysis.CSharp;
using ClassicUO.LegionScripting.Analysis.Python;
using ClassicUO.Utility.Debounce;
using FontStashSharp.RichText;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows;

/// <summary>
///     Lets a user retune a script's constants without opening the script. Every edit replaces just the
///     initializer, so declarations keep their type, modifiers and trailing comments.
/// </summary>
/// <remarks>
///     Analysis runs off the UI thread and marshals back through <see cref="MainThreadQueue" />, because
///     a large script costs tens of milliseconds to parse and the window should open regardless.
/// </remarks>
public class ScriptConstantsEditorWindow : MyraControl
{
    /// <summary>How long typing has to settle before an edit is checked.</summary>
    private const int VALIDATION_DEBOUNCE_MS = 250;

    /// <summary>
    ///     Ceiling on rendered rows. The grid materializes every row it is given, so a pathological
    ///     script - thousands of locals in ten thousand lines - would otherwise lock the client up.
    /// </summary>
    private const int MAX_RENDERED_ROWS = 300;

    private const int ROOT_PADDING_HORIZONTAL = 10;
    private const int ROOT_PADDING_VERTICAL = 4;
    /// <summary>
    ///     Size of the window's own messages, as a fraction of the UI font. Smaller than body text so
    ///     they read as commentary, but above <see cref="MyraStyle.HINT_FONT_SCALE" /> because a warning
    ///     has to be noticed.
    /// </summary>
    private const float NOTICE_FONT_SCALE = 0.85f;

    /// <summary>
    ///     Ceiling on the status message's width. A ceiling rather than a width, so the message wraps
    ///     instead of widening the window, while still taking only the room it needs.
    /// </summary>
    private const int STATUS_LABEL_MAX_WIDTH = 240;

    private const int CONSTANTS_VIEW_MAX_HEIGHT = 450;
    /// <summary>
    ///     Floor on the constants view. This is what keeps the window still: so long as the floor is
    ///     wider than the grid asks for, nothing typed into a cell can change the window's size, and
    ///     the columns absorb the slack instead.
    /// </summary>
    private const int CONSTANTS_VIEW_MIN_WIDTH = 760;
    private const int FILTER_BOX_WIDTH = 175;

    private readonly ScriptFile _script;
    private readonly List<ScriptConstantEdit> _constants = [];
    private readonly List<Action> _validators = [];
    private readonly VerticalStackPanel _constantsPanel = new() { Spacing = 2 };
    private readonly Debounce _validationDebounce;

    private ScriptAnalyzer? _analyzer;
    private string _filterText = string.Empty;
    private bool _includeCallableScope;
    private bool _hasUnsavedChanges;
    private DateTime _statusUntil = DateTime.MinValue;

    private MyraLabel _statusLabel = null!;
    private MyraLabel _unsavedLabel = null!;
    private MyraLabel _countLabel = null!;
    private MyraButton _saveButton = null!;
    private HorizontalStackPanel _runningNotice = null!;

    /// <param name="script">Script whose constants to edit. Its in-memory contents are the source of truth.</param>
    public ScriptConstantsEditorWindow(ScriptFile script) : base(script.FileName + " " + TazLang.Get("script_constants_title_suffix", "Constants"))
    {
        _script = script;
        _validationDebounce = new Debounce(() => MainThreadQueue.EnqueueAction(RunValidation), VALIDATION_DEBOUNCE_MS);

        Build();
        CenterInViewPort();
        UIManager.Add(this);
        BringOnTop();
        BeginAnalysis();
    }

    /// <inheritdoc />
    public override void Update()
    {
        base.Update();

        if (_statusLabel.Visible && _statusUntil != DateTime.MaxValue && DateTime.Now > _statusUntil)
            _statusLabel.Visible = false;
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _validationDebounce.Cancel();
        _validationDebounce.Dispose();
        base.Dispose();
    }

    private void Build()
    {
        var root = new VerticalStackPanel
        {
            Spacing = MyraStyle.STANDARD_SPACING,
            Padding = new Thickness(ROOT_PADDING_HORIZONTAL, ROOT_PADDING_VERTICAL),
        };
        root.Widgets.Add(BuildToolbar());
        root.Widgets.Add(BuildActionBar());
        root.Widgets.Add(BuildRunningNotice());
        root.Widgets.Add(new ScrollViewer
        {
            MaxHeight = CONSTANTS_VIEW_MAX_HEIGHT,
            MinWidth = CONSTANTS_VIEW_MIN_WIDTH,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = _constantsPanel,
        });

        SetRootContent(root);
    }

    private HorizontalStackPanel BuildToolbar()
    {
        var toolbar = new HorizontalStackPanel { Spacing = 4 };

        var filterBox = new MyraInputBox { HintText = TazLang.Get("script_constants_filter_hint"), Width = FILTER_BOX_WIDTH, Text = _filterText };

        filterBox.TextChangedByUser += (_, _) =>
        {
            _filterText = filterBox.Text ?? string.Empty;
            BuildConstantsGrid();
        };

        toolbar.Widgets.Add(filterBox);
        toolbar.Widgets.Add(new MyraButton(TazLang.Get("script_constants_refresh"), RefreshConstants)
        {
            Tooltip = TazLang.Get("script_constants_refresh_tooltip"),
        });

        var includeLocals = new MyraCheckButton(TazLang.Get("script_constants_include_locals"), _includeCallableScope)
        {
            Tooltip = TazLang.Get("script_constants_include_locals_tooltip")
        };

        includeLocals.IsCheckedChanged += (_, _) =>
        {
            _includeCallableScope = includeLocals.IsChecked;
            BeginAnalysis();
        };

        toolbar.Widgets.Add(includeLocals);

        _countLabel = MyraLabel.Hint(string.Empty);
        toolbar.Widgets.Add(_countLabel);
        UpdateCountLabel();

        return toolbar;
    }

    /// <summary>
    ///     Saving and whatever the window has to say about it.
    /// </summary>
    /// <remarks>
    ///     A row of its own because these are the only widgets whose content changes while the window
    ///     is open, and the toolbar above is already full.
    /// </remarks>
    private HorizontalStackPanel BuildActionBar()
    {
        var bar = new HorizontalStackPanel { Spacing = 4 };

        _saveButton = new MyraButton(TazLang.Get("script_constants_save"), SaveConstants)
        {
            Tooltip = TazLang.Get("script_constants_save_tooltip"),
            Enabled = false,
        };

        bar.Widgets.Add(_saveButton);

        // Fixed text, so this one cannot move the layout however often it is toggled.
        _unsavedLabel = NoticeLabel(TazLang.Get("script_constants_unsaved"), MyraTheme.Current.Notice);
        bar.Widgets.Add(_unsavedLabel);

        // Fixed width and wrapping: a message's length must not be able to resize the window, and an
        // error is the one message long enough to want a second line rather than be clipped.
        _statusLabel = NoticeLabel(string.Empty, null);
        _statusLabel.MaxWidth = STATUS_LABEL_MAX_WIDTH;
        _statusLabel.Wrap = true;
        _statusLabel.SingleLine = false;
        bar.Widgets.Add(_statusLabel);

        return bar;
    }

    /// <summary>A message label: smaller than body text, but not as quiet as a hint.</summary>
    /// <param name="text">Initial text.</param>
    /// <param name="color">Text colour, or null for the hint default.</param>
    /// <returns>The label, hidden until something has to be said.</returns>
    private static MyraLabel NoticeLabel(string text, Color? color)
    {
        MyraLabel label = MyraLabel.Hint(text, color);
        label.Font = MyraStyle.GetUiFont(MyraStyle.FontSizeOffsetFor(NOTICE_FONT_SCALE));
        label.Visible = false;

        return label;
    }

    /// <summary>
    ///     Says that a running script keeps the values it started with. Editing while a script runs is
    ///     legitimate, it just will not take effect until the script is restarted.
    /// </summary>
    private HorizontalStackPanel BuildRunningNotice()
    {
        _runningNotice = new HorizontalStackPanel { Spacing = 4, Visible = false };
        _runningNotice.Widgets.Add(new WarningChip(null));
        _runningNotice.Widgets.Add(MyraLabel.Hint(
            TazLang.Get("script_constants_running_notice"),
            MyraTheme.Current.Notice
        ));

        return _runningNotice;
    }

    private void UpdateCountLabel() =>
        _countLabel.Text = TazLang.GetEx(
            "script_constants_count",
            "({0} constants)",
            [_constants.Count.ToString()]
        );

    private void ShowStatus(string text, float seconds)
    {
        _statusLabel.Text = text;
        _statusLabel.Visible = true;
        _statusUntil = seconds <= 0 ? DateTime.MaxValue : DateTime.Now.AddSeconds(seconds);
    }

    /// <summary>
    ///     Analyses the script on a worker and rebuilds the grid when it lands. The lines are snapshotted
    ///     first so the worker never reads a field the UI thread may replace under it.
    /// </summary>
    private void BeginAnalysis()
    {
        _constants.Clear();
        _validators.Clear();
        _constantsPanel.Widgets.Clear();
        _constantsPanel.Widgets.Add(new MyraLabel(TazLang.Get("script_constants_analyzing"), MyraLabel.TextStyle.P));
        _runningNotice.Visible = _script.IsPlaying;

        string[] lines = ReadCurrentLines();
        bool isCSharp = _script.Type == ScriptFile.ScriptType.CSharp;
        ScriptConstantScopes scopes = _includeCallableScope ? ScriptConstantScopes.All : ScriptConstantScopes.Default;

        Task.Run(() =>
        {
            // Deliberately the broad type: the analyzer is the seam between the two languages.
            ScriptAnalyzer analyzer = isCSharp ? new CSharpScriptAnalyzer(lines) : new PythonScriptAnalyzer(lines);
            ScriptConstantSymbol[] symbols = analyzer.GetConstants(scopes);

            MainThreadQueue.EnqueueAction(() => OnAnalysisComplete(analyzer, symbols));
        });
    }

    /// <summary>
    /// The script's lines as they are on disk right now.
    /// </summary>
    /// <returns>The current lines, or the last known ones if the file has gone.</returns>
    /// <remarks>
    /// Re-read rather than trusting the cached array, so the window cannot open on contents someone
    /// else has since replaced - the script editor, another constants window, or an external editor.
    /// </remarks>
    private string[] ReadCurrentLines()
    {
        if (_script.FileExists())
            _script.FileContents = _script.ReadFromFile();

        return _script.FileContents ?? [];
    }

    private void OnAnalysisComplete(ScriptAnalyzer analyzer, ScriptConstantSymbol[] symbols)
    {
        if (IsDisposed)
            return;

        _analyzer = analyzer;
        _constants.Clear();
        _constants.AddRange(symbols.Select(symbol => new ScriptConstantEdit(symbol)));
        SetDirty(false);

        UpdateCountLabel();
        BuildConstantsGrid();
    }

    private void BuildConstantsGrid()
    {
        _constantsPanel.Widgets.Clear();
        _validators.Clear();

        if (_analyzer is null)
            return;

        var matches = Filtered().ToList();

        if (matches.Count == 0)
        {
            _constantsPanel.Widgets.Add(new MyraLabel(
                string.IsNullOrWhiteSpace(_filterText) ? EmptyStateText() : TazLang.Get("script_constants_no_matches"),
                MyraLabel.TextStyle.P
            ));

            return;
        }

        int rendered = Math.Min(matches.Count, MAX_RENDERED_ROWS);
        var grid = new MyraGrid { HorizontalAlignment = HorizontalAlignment.Stretch };

        Widget[] headers = grid.SetupWithHeaders(
            GridColumnInfo.Auto(TazLang.Get("script_constants_column_scope")),
            GridColumnInfo.Auto(TazLang.Get("script_constants_column_position")),
            GridColumnInfo.Auto(TazLang.Get("script_constants_column_name")),
            GridColumnInfo.Fill(TazLang.Get("script_constants_column_value")),
            GridColumnInfo.Auto(TazLang.Get("script_constants_column_comments")),
            GridColumnInfo.Auto(TazLang.Get("script_constants_column_typechecked"))
        );

        // GridColumnInfo only offers left or right, so this one is centred per widget.
        CenterHeader(headers, POSITION_COLUMN);

        // The glyph alone is a tiny hover target, so the column header carries the explanation too.
        if (headers.Length > TYPECHECKED_COLUMN)
            headers[TYPECHECKED_COLUMN].Tooltip = TazLang.Get("script_constants_column_typechecked_tooltip");


        for (int index = 0; index < rendered; index++)
            AddConstantRow(grid, matches[index], index + 1);

        _constantsPanel.Widgets.Add(grid);

        if (rendered < matches.Count)
            _constantsPanel.Widgets.Add(MyraLabel.Hint(TazLang.GetEx(
                "script_constants_truncated",
                "Showing the first {0} of {1} - refine the filter to see the rest.",
                [rendered.ToString(), matches.Count.ToString()]
            )));

        RunValidation();
    }

    private void AddConstantRow(MyraGrid grid, ScriptConstantEdit entry, int row)
    {
        ScriptConstantSymbol constant = entry.Constant;

        grid.AddWidget(BuildScopeCell(constant), row, SCOPE_COLUMN);
        grid.AddWidget(Centered(MyraLabel.Hint(PositionText(constant))), row, POSITION_COLUMN);
        grid.AddWidget(BuildNameCell(constant), row, NAME_COLUMN);

        ScriptConstantValueCell valueCell = ScriptConstantEditors.Build(
            entry,
            _analyzer!,
            OnEntryChanged,
            BuildConstantsGrid
        );

        grid.AddWidget(valueCell.Widget, row, VALUE_COLUMN);
        _validators.Add(valueCell.Validate);

        grid.AddWidget(BuildCommentsCell(constant), row, COMMENTS_COLUMN);
        grid.AddWidget(ScriptConstantEditors.BuildTypeCheckedCell(constant), row, TYPECHECKED_COLUMN);
    }

    private static MyraLabel BuildScopeCell(ScriptConstantSymbol constant)
    {
        if (constant.Scope.Length == 0)
            return new MyraLabel(string.Empty, MyraLabel.TextStyle.P);

        MyraLabel cell = MyraLabel.Hint(Truncate(constant.ScopeDisplay(), SCOPE_DISPLAY_MAX_CHARS));
        cell.Tooltip = constant.FullName;
        cell.Font = MyraStyle.GetUiFont(MyraStyle.FontSizeOffsetFor(SCOPE_FONT_SCALE));
        cell.MaxWidth = TEXT_CELL_MAX_WIDTH;

        return cell;
    }

    /// <summary>
    /// Centres a label's text as well as the label itself.
    /// </summary>
    /// <param name="label">Label to centre; returned for chaining.</param>
    /// <remarks>
    /// Widget alignment alone is not enough. An <c>Auto</c> column is sized by its widest row, so
    /// every shorter label in it gets a cell wider than itself and its text stays against the left
    /// edge until <c>TextAlign</c> says otherwise.
    /// </remarks>
    private static MyraLabel Centered(MyraLabel label)
    {
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.TextAlign = TextHorizontalAlignment.Center;
        return label;
    }

    /// <summary>Centres one header cell, if the grid produced one for that column.</summary>
    /// <param name="headers">Header widgets in column order.</param>
    /// <param name="column">Column whose header to centre.</param>
    private static void CenterHeader(Widget[] headers, int column)
    {
        if (headers.Length > column && headers[column] is MyraLabel header)
            Centered(header);
    }

    private static MyraLabel BuildNameCell(ScriptConstantSymbol constant) => new(constant.Name, MyraLabel.TextStyle.P) { Tooltip = TypeTooltip(constant) };

    private static MyraLabel BuildCommentsCell(ScriptConstantSymbol constant)
    {
        if (constant.Comments.Length == 0)
            return new MyraLabel(string.Empty, MyraLabel.TextStyle.P);

        string joined = string.Join(" · ", constant.Comments);
        var cell = MyraLabel.Hint(Truncate(joined, COMMENT_DISPLAY_MAX_CHARS));
        cell.Tooltip = FullComments(constant);

        return cell;
    }

    /// <summary>
    ///     Size of the scope breadcrumb, as a fraction of the UI font. A notch above
    ///     <see cref="MyraStyle.HINT_FONT_SCALE" />: it is still subordinate to the constant's name,
    ///     but it is the one hint in the row a user has to read rather than glance at.
    /// </summary>
    private const float SCOPE_FONT_SCALE = 0.8f;

    private const int SCOPE_COLUMN = 0;
    private const int POSITION_COLUMN = 1;
    private const int NAME_COLUMN = 2;
    private const int VALUE_COLUMN = 3;
    private const int COMMENTS_COLUMN = 4;
    private const int TYPECHECKED_COLUMN = 5;
    private const int SCOPE_DISPLAY_MAX_CHARS = 24;
    private const int COMMENT_DISPLAY_MAX_CHARS = 32;

    /// <summary>
    ///     Ceiling on the two columns whose text comes from the script. Character truncation alone
    ///     does not bound them - a wide glyph run still measures wide - and an Auto column takes its
    ///     width from its widest cell, which the window then takes as its own.
    /// </summary>
    private const int TEXT_CELL_MAX_WIDTH = 180;

    private static string FullComments(ScriptConstantSymbol constant) => string.Join(Environment.NewLine, constant.Comments);

    private static string PositionText(ScriptConstantSymbol constant) =>
        $"{constant.Value.Range.Start.Line + 1}:{constant.Value.Range.Start.Column + 1}";

    private static string? TypeTooltip(ScriptConstantSymbol constant) =>
        string.IsNullOrEmpty(constant.DeclaredType)
            ? null
            : TazLang.Get("script_constants_declared_type", [constant.DeclaredType]);

    /// <summary>
    ///     Shortens display text and leaves the full value to the tooltip. Measured in characters rather
    ///     than pixels, which is crude at narrow widths but keeps the tooltip authoritative either way.
    /// </summary>
    private static string Truncate(string text, int maxChars) =>
        text.Length <= maxChars ? text : text.Substring(0, maxChars - 1) + "…";

    private IEnumerable<ScriptConstantEdit> Filtered()
    {
        if (string.IsNullOrWhiteSpace(_filterText))
            return _constants;

        return _constants.Where(entry => entry.Constant.FullName.Contains(_filterText, StringComparison.OrdinalIgnoreCase) ||
                                         entry.EditValue.Contains(_filterText, StringComparison.OrdinalIgnoreCase) ||
                                         entry.Constant.Comments.Any(comment => comment.Contains(_filterText, StringComparison.OrdinalIgnoreCase))
        );
    }

    private string EmptyStateText() => _script.Type == ScriptFile.ScriptType.CSharp
        ? TazLang.Get("script_constants_empty_csharp")
        : TazLang.Get("script_constants_empty_python");

    private void OnEntryChanged()
    {
        SetDirty(_constants.Any(entry => entry.IsDirty));
        _validationDebounce.Invoke();
    }

    /// <summary>Puts the Save button and the unsaved marker in step with whether anything was edited.</summary>
    /// <param name="dirty">Whether any value differs from what was analysed.</param>
    private void SetDirty(bool dirty)
    {
        _hasUnsavedChanges = dirty;
        _saveButton.Enabled = dirty;
        _unsavedLabel.Visible = dirty;
    }

    private void RunValidation()
    {
        if (IsDisposed)
            return;

        foreach (Action validate in _validators)
            validate();
    }

    private void RefreshConstants()
    {
        if (!_script.FileExists())
            return;

        BeginAnalysis();
        ShowStatus(TazLang.Get("script_constants_refreshed"), 3);
    }

    /// <summary>
    ///     Writes every edited value back by replacing just its initializer span. Aborts before touching
    ///     the file if any span no longer matches what was analysed - the file changed underneath the
    ///     window, and blind offsets would corrupt it.
    /// </summary>
    private void SaveConstants()
    {
        try
        {
            if (!_hasUnsavedChanges)
                return;

            string[] updatedLines = (string[])_script.FileContents.Clone();

            // Right to left, so an earlier write cannot shift the offsets of a span to its right.
            IEnumerable<ScriptConstantEdit> edited = _constants
                .Where(entry => entry.IsDirty)
                .OrderByDescending(entry => entry.Constant.Value.Range.Start.Column);

            foreach (ScriptConstantEdit entry in edited)
                if (!ScriptSpanWriter.TryWrite(updatedLines, entry.Constant.Value, entry.EditValue))
                {
                    ShowStatus(TazLang.Get("script_constants_stale"), 5);

                    return;
                }

            // Writing refreshes the script's own contents, and re-analysing picks the spans up from
            // there - they moved, and only a fresh analysis knows where to.
            _script.OverrideFileContents(string.Join("\n", updatedLines));
            BeginAnalysis();
            ShowStatus(TazLang.Get("script_constants_saved"), 3);
        }
        catch (Exception ex)
        {
            ShowStatus(TazLang.GetEx("script_constants_error", "Error: {0}", [ex.Message]), 5);
        }
    }
}
