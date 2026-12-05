#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ClassicUO.Common;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Controls.ResizableComponents;
using ClassicUO.Game.UI.MyraWindows.Theme;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.Game.UI.MyraWindows.Widgets.Search;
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

    /// <summary>
    ///     How far a resize may go, matching <see cref="Options.OptionsWindow" />. The floor is small
    ///     enough to fit a phone-sized viewport: the columns are individually bounded, so the window
    ///     does not need a wide floor to stop a keystroke resizing it.
    /// </summary>
    /// <remarks>
    ///     These bound a drag, not the opening size - see <see cref="ApplyInitialSize" /> for that. The
    ///     layout limit and the resize clamp are both set to each value, because the former bounds what
    ///     the window measures itself to and a drag past it would be silently undone.
    /// </remarks>
    private const int WINDOW_MIN_WIDTH = 350;

    private const int WINDOW_MIN_HEIGHT = 250;
    private const int WINDOW_MAX_WIDTH = 1200;
    private const int WINDOW_MAX_HEIGHT = 1200;

    /// <summary>
    ///     Share of the viewport the window opens at, when nothing has been resized yet.
    /// </summary>
    /// <remarks>
    ///     The width fraction is set so that any viewport from 1280 wide up clears the roughly 880px
    ///     the six columns need, which is what keeps a horizontal scroller off the window at the sizes
    ///     people actually run. Below that the scroller is the right answer anyway - better than a
    ///     window sized past its own screen.
    ///     <para>
    ///         Wider than it is tall as a share of the screen: the columns want the width, while the
    ///         grid's scroller handles any number of rows.
    ///     </para>
    /// </remarks>
    private const float WINDOW_INITIAL_WIDTH_FRACTION = 0.48f;

    private const float WINDOW_INITIAL_HEIGHT_FRACTION = 0.5f;

    /// <summary>
    ///     Smallest size worth opening at. Only reached on a viewport too small for the fractions
    ///     above, where it stays well inside the screen rather than claiming all of it.
    /// </summary>
    private static readonly Point _initialSizeFloor = new(350, 240);

    private static readonly Point _initialSizeCeiling = new(950, 580);

    /// <summary>
    ///     Size the window was last dragged to, for the rest of the session.
    /// </summary>
    /// <remarks>
    ///     Static and deliberately not persisted: reopening the window should respect the size just
    ///     chosen, but a one-off look at a script's constants is not worth a profile entry. Cleared by
    ///     the title bar's reset-size button, which puts the viewport default back.
    /// </remarks>
    private static Point? _sessionSize;

    /// <summary>
    ///     How long a resize has to settle before the grid is reflowed. A drag raises SizeChanged every
    ///     mouse-move tick, and re-measuring hundreds of cells per frame is not affordable.
    /// </summary>
    private const int RESIZE_DEBOUNCE_MS = 300;

    /// <summary>
    ///     Gap between items on the toolbar and action rows.
    /// </summary>
    /// <remarks>
    ///     The only knob for it: every item carries a matching <see cref="ITEM_INSET" /> so no widget's
    ///     own margin makes one gap wider than its neighbour.
    /// </remarks>
    private const int ROW_SPACING = 8;

    /// <summary>
    ///     Inset each row item carries, matching what <see cref="MyraButton" /> applies to itself. A
    ///     widget without it sits closer to its neighbour than the buttons do.
    /// </summary>
    private const int ITEM_INSET = 2;

    private const int FILTER_BOX_WIDTH = 175;

    /// <summary>
    ///     How long the filter box has to settle before the grid is rebuilt. Shorter than
    ///     <see cref="VALIDATION_DEBOUNCE_MS" /> because the result is visible rather than advisory,
    ///     but long enough that a rebuild of up to <see cref="MAX_RENDERED_ROWS" /> rows does not run
    ///     per keystroke.
    /// </summary>
    private const int FILTER_DEBOUNCE_MS = 150;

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

    private readonly ScriptFile _script;
    private readonly List<ScriptConstantEdit> _constants = [];
    private readonly List<Action> _validators = [];
    private readonly FreezableStackPanel _constantsPanel = new() { Spacing = 2 };
    private readonly Debounce _validationDebounce;
    private readonly Debounce _resizeThaw;
    private readonly Debounce _filterDebounce;

    private ScriptAnalyzer? _analyzer;
    private string _filterText = string.Empty;
    private bool _includeCallableScope;
    private bool _hasUnsavedChanges;
    private DateTime _statusUntil = DateTime.MinValue;

    /// <summary>
    ///     The lines the current <see cref="_constants" /> were analysed from, and the array a save
    ///     writes into. Held rather than re-read, so the spans a write trusts are the spans the
    ///     analysis produced.
    /// </summary>
    private string[] _analysedLines = [];

    /// <summary>
    ///     Which analysis run the window is showing. A new run invalidates whatever is in flight, so
    ///     two overlapping parses cannot land out of order and leave the older one's results on screen.
    /// </summary>
    private int _analysisGeneration;

    private MyraLabel _statusLabel = null!;
    private MyraLabel _unsavedLabel = null!;
    private MyraLabel _truncatedLabel = null!;
    private SearchBar _searchBar = null!;
    private MyraLabel _countLabel = null!;
    private MyraButton _saveButton = null!;

    private HorizontalStackPanel _runningNotice = null!;

    /// <param name="script">Script whose constants to edit. Its in-memory contents are the source of truth.</param>
    public ScriptConstantsEditorWindow(ScriptFile script) : base(script.FileName + " " + TazLang.Get("script_constants_title_suffix", "Constants"))
    {
        _script = script;
        _validationDebounce = new Debounce(() => MainThreadQueue.EnqueueAction(RunValidation), VALIDATION_DEBOUNCE_MS);
        _resizeThaw = new Debounce(() => MainThreadQueue.EnqueueAction(ThawGrid), RESIZE_DEBOUNCE_MS);
        _filterDebounce = new Debounce(() => MainThreadQueue.EnqueueAction(BuildConstantsGrid), FILTER_DEBOUNCE_MS);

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

        if (_statusLabel.Visible && _statusUntil != DateTime.MaxValue && DateTime.UtcNow > _statusUntil)
            _statusLabel.Visible = false;
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        _validationDebounce.Cancel();
        _validationDebounce.Dispose();
        _resizeThaw.Cancel();
        _resizeThaw.Dispose();
        _filterDebounce.Cancel();
        _filterDebounce.Dispose();
        base.Dispose();
    }

    private void Build()
    {
        var root = new VerticalStackPanel { Spacing = MyraStyle.STANDARD_SPACING, Padding = new Thickness(ROOT_PADDING_HORIZONTAL, ROOT_PADDING_VERTICAL) };
        root.Widgets.Add(BuildToolbar());
        root.Widgets.Add(BuildActionBar());
        root.Widgets.Add(BuildRunningNotice());

        // No scroll viewer of our own: ResizableWindow already wraps its content in one, so adding
        // another would nest two scrollers and pin the grid to the inner one's height instead of
        // letting it use the window.
        root.Widgets.Add(_constantsPanel);

        SetRootContent(root);

        // The window's own size is what bounds the grid now; past the ceiling its scroller takes over.
        // Both halves of every limit, as OptionsWindow does: the layout limit bounds what the window
        // measures itself to, the resize clamp bounds a drag. Setting only the former lets a drag take
        // the frame somewhere the content refuses to follow.
        _rootWindow.MinWidth = WINDOW_MIN_WIDTH;
        _rootWindow.MinHeight = WINDOW_MIN_HEIGHT;
        _rootWindow.MaxWidth = WINDOW_MAX_WIDTH;
        _rootWindow.MaxHeight = WINDOW_MAX_HEIGHT;

        _rootWindow.Props.Resize.MinWidth = WINDOW_MIN_WIDTH;
        _rootWindow.Props.Resize.MinHeight = WINDOW_MIN_HEIGHT;
        _rootWindow.Props.Resize.MaxWidth = WINDOW_MAX_WIDTH;
        _rootWindow.Props.Resize.MaxHeight = WINDOW_MAX_HEIGHT;

        ApplyInitialSize();

        // Frozen on the leading edge, so the very first frame of a drag is already cheap, thawed once
        // the drag goes quiet.
        _rootWindow.SizeChanged += (_, _) =>
        {
            _constantsPanel.IsLayoutFrozen = true;
            _resizeThaw.Invoke();
        };
    }

    /// <summary>
    ///     Gives the window its opening size and lets a resize stick for the session.
    /// </summary>
    /// <remarks>
    ///     Order matters. The viewport default goes on first; wiring
    ///     <see cref="ResizableWindowProps.InitialSizeStore" /> afterwards makes the window re-read the
    ///     store and overwrite that default with a size already chosen, if there is one. Reversing the
    ///     two would have the default win over the user's choice.
    /// </remarks>
    private void ApplyInitialSize()
    {
        ScaleHelper.SizeToViewportFraction(
            _rootWindow,
            WINDOW_INITIAL_WIDTH_FRACTION,
            WINDOW_INITIAL_HEIGHT_FRACTION,
            _initialSizeFloor,
            _initialSizeCeiling
        );

        // Written by every resize and cleared by the title bar's reset-size button, which is what
        // makes that button mean "back to the viewport default".
        _rootWindow.Props.InitialSizeStore = new Accessor<Point?>(
            () => _sessionSize,
            value => _sessionSize = value
        );
    }

    private HorizontalStackPanel BuildToolbar()
    {
        var toolbar = new HorizontalStackPanel { Spacing = ROW_SPACING };

        // The bar's own result count would sit immediately after the field and shove the rest of the
        // row along as it grows, so the count is kept separate and pinned to the row's right edge.
        _searchBar = new SearchBar(new SearchBarProps { HintText = TazLang.Get("script_constants_filter_hint"), ShowResultCount = false })
        {
            Input =
            {
                // A fixed width, because the box reports its text's width to the layout and the window sizes
                // itself to its content - without this, typing a filter resizes the window.
                Width = FILTER_BOX_WIDTH
            },
            Margin = new Thickness(ITEM_INSET)
        };

        _searchBar.QueryChanged += (_, query) => ApplyFilter(query);

        // Clearing is not a keystroke, so it raises Cleared rather than QueryChanged.
        _searchBar.Cleared += (_, _) => ApplyFilter(string.Empty, true);

        toolbar.Widgets.Add(_searchBar);
        toolbar.Widgets.Add(new MyraButton(TazLang.Get("script_constants_refresh"), RefreshConstants) { Tooltip = TazLang.Get("script_constants_refresh_tooltip") });

        var includeLocals = new MyraCheckButton(TazLang.Get("script_constants_include_locals"), _includeCallableScope)
        {
            Tooltip = TazLang.Get("script_constants_include_locals_tooltip"), Margin = new Thickness(ITEM_INSET)
        };

        includeLocals.IsCheckedChanged += (_, _) =>
        {
            _includeCallableScope = includeLocals.IsChecked;
            BeginAnalysis();
        };

        toolbar.Widgets.Add(includeLocals);

        // Last, taking the leftover width with its text against the right edge, so growing from
        // "(400 constants)" to "(400 constants, 16 match)" cannot move anything before it.
        _countLabel = MyraLabel.Hint(string.Empty);
        _countLabel.Margin = new Thickness(ITEM_INSET);
        _countLabel.HorizontalAlignment = HorizontalAlignment.Right;
        StackPanel.SetProportionType(_countLabel, ProportionType.Fill);
        toolbar.Widgets.Add(_countLabel);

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
        var bar = new HorizontalStackPanel { Spacing = ROW_SPACING };

        _saveButton = new MyraButton(TazLang.Get("script_constants_save"), SaveConstants)
        {
            Tooltip = TazLang.Get("script_constants_save_tooltip"), Enabled = false
        };

        bar.Widgets.Add(_saveButton);

        // Fixed text, so this one cannot move the layout however often it is toggled.
        _unsavedLabel = NoticeLabel(TazLang.Get("script_constants_unsaved"), MyraTheme.Current.Notice);
        _unsavedLabel.Margin = new Thickness(ITEM_INSET);
        bar.Widgets.Add(_unsavedLabel);

        // Fixed width and wrapping: a message's length must not be able to resize the window, and an
        // error is the one message long enough to want a second line rather than be clipped.
        _statusLabel = NoticeLabel(string.Empty, null);
        _statusLabel.MaxWidth = STATUS_LABEL_MAX_WIDTH;
        _statusLabel.Wrap = true;
        _statusLabel.SingleLine = false;
        _statusLabel.Margin = new Thickness(ITEM_INSET);
        bar.Widgets.Add(_statusLabel);

        // Last, taking the leftover width with its text against the right edge. That keeps it on one
        // line and pins it to the row's end, so the labels before it can come and go without moving it.
        _truncatedLabel = NoticeLabel(string.Empty, MyraTheme.Current.Notice);
        _truncatedLabel.Margin = new Thickness(ITEM_INSET);
        _truncatedLabel.HorizontalAlignment = HorizontalAlignment.Right;
        StackPanel.SetProportionType(_truncatedLabel, ProportionType.Fill);
        bar.Widgets.Add(_truncatedLabel);

        return bar;
    }

    /// <summary>A message label: smaller than body text, but not as quiet as a hint.</summary>
    /// <param name="text">Initial text.</param>
    /// <param name="color">Text colour, or null for the hint default.</param>
    /// <returns>The label, hidden until something has to be said.</returns>
    private static MyraLabel NoticeLabel(string text, Color? color)
    {
        var label = MyraLabel.Hint(text, color);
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

    /// <summary>
    ///     Applies a new filter and rebuilds, which also refreshes the count beside the box.
    /// </summary>
    /// <param name="query">What the user typed, or empty when the box was cleared.</param>
    /// <param name="immediate">Whether to rebuild now rather than wait for typing to settle.</param>
    /// <remarks>
    ///     Debounced, because a rebuild materializes every visible row and a keystroke is not worth
    ///     that. Clearing the box is a single action rather than a keystroke, so it rebuilds at once.
    /// </remarks>
    private void ApplyFilter(string query, bool immediate = false)
    {
        _filterText = query;

        if (immediate)
        {
            _filterDebounce.Cancel();
            BuildConstantsGrid();

            return;
        }

        _filterDebounce.Invoke();
    }

    /// <summary>
    ///     Reports how many constants the script has, and how many of them the filter lets through.
    /// </summary>
    /// <param name="matched">Constants the filter allowed, which equals the total when there is no filter.</param>
    private void UpdateCountText(int matched) =>
        _countLabel.Text = string.IsNullOrWhiteSpace(_filterText)
            ? TazLang.GetEx("script_constants_count", "({0} constants)", [_constants.Count.ToString()])
            : TazLang.GetEx(
                "script_constants_count_filtered",
                "({0} constants, {1} match)",
                [_constants.Count.ToString(), matched.ToString()]
            );

    private void ShowStatus(string text, float seconds)
    {
        _statusLabel.Text = text;
        _statusLabel.Visible = true;
        _statusUntil = seconds <= 0 ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(seconds);
    }

    /// <summary>
    ///     Analyzes the script on a worker and rebuilds the grid when it lands. The lines are snapshotted
    ///     first so the worker never reads a field the UI thread may replace under it.
    /// </summary>
    /// <remarks>
    ///     Each call takes a new generation, so a result from a run this one superseded is discarded
    ///     rather than rendered - two parses can be in flight at once and need not finish in order.
    /// </remarks>
    private void BeginAnalysis()
    {
        int generation = ++_analysisGeneration;
        bool isFirstAnalysis = _constants.Count == 0;

        // Nulled with the list: a filter can rebuild while a parse is in flight, and a stale analyzer
        // beside an empty list would render the empty state over the "analysing" message.
        _analyzer = null;
        _constants.Clear();
        _validators.Clear();
        _filterDebounce.Cancel();

        // A re-analysis keeps the rows that are already up until the new ones replace them. Clearing
        // first collapses the grid and then regrows it, which for a parse measured in milliseconds is
        // a flicker and nothing else. Only a cold open has nothing to leave in place.
        if (isFirstAnalysis)
        {
            _constantsPanel.Widgets.Clear();
            _constantsPanel.Widgets.Add(new MyraLabel(TazLang.Get("script_constants_analyzing"), MyraLabel.TextStyle.P));
        }

        _runningNotice.Visible = _script.IsPlaying;

        string[] lines = ReadCurrentLines();
        bool isCSharp = _script.Type == ScriptFile.ScriptType.CSharp;
        ScriptConstantScopes scopes = _includeCallableScope ? ScriptConstantScopes.All : ScriptConstantScopes.Default;

        Task.Run(() =>
        {
            // Deliberately the broad type: the analyzer is the seam between the two languages.
            ScriptAnalyzer analyzer = isCSharp ? new CSharpScriptAnalyzer(lines) : new PythonScriptAnalyzer(lines);
            ScriptConstantSymbol[] symbols = analyzer.GetConstants(scopes);

            MainThreadQueue.EnqueueAction(() => OnAnalysisComplete(generation, analyzer, lines, symbols));
        });
    }

    /// <summary>
    ///     The script's lines as they are on disk right now.
    /// </summary>
    /// <returns>The current lines, or the last known ones if the file has gone.</returns>
    /// <remarks>
    ///     Re-read rather than trusting the cached array, so the window cannot open on contents someone
    ///     else has since replaced - the script editor, another constants window, or an external editor.
    /// </remarks>
    private string[] ReadCurrentLines()
    {
        if (_script.FileExists())
            _script.FileContents = _script.ReadFromFile();

        return _script.FileContents ?? [];
    }

    /// <summary>Takes a finished analysis, unless a later one has already superseded it.</summary>
    /// <param name="generation">Which <see cref="BeginAnalysis" /> call produced this result.</param>
    /// <param name="analyzer">Analyzer that produced the symbols; kept for validating edits.</param>
    /// <param name="lines">The lines the symbols were located against.</param>
    /// <param name="symbols">The constants found.</param>
    private void OnAnalysisComplete(
        int generation,
        ScriptAnalyzer analyzer,
        string[] lines,
        ScriptConstantSymbol[] symbols
    )
    {
        if (IsDisposed || generation != _analysisGeneration)
            return;

        _analyzer = analyzer;
        _analysedLines = lines;
        _constants.Clear();
        _constants.AddRange(symbols.Select(symbol => new ScriptConstantEdit(symbol)));
        SetDirty(false);

        BuildConstantsGrid();
    }

    private void BuildConstantsGrid()
    {
        // Reached from the filter's debounce as well as directly, so a tick that beat Dispose to the
        // main-thread queue must not touch the widget tree.
        if (IsDisposed)
            return;

        _constantsPanel.Widgets.Clear();
        _validators.Clear();

        if (_analyzer is null)
            return;

        var matches = Filtered().ToList();
        UpdateCountText(matches.Count);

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

        // GridColumnInfo only offers left or right, so the headers are centred per widget. Cells keep
        // their own alignment - only the column labels are centred.
        foreach (Widget header in headers)
            if (header is MyraLabel label)
                Centered(label);

        // The glyph alone is a tiny hover target, so the column header carries the explanation too.
        headers[TYPECHECKED_COLUMN].Tooltip = TazLang.Get("script_constants_column_typechecked_tooltip");

        for (int index = 0; index < rendered; index++)
            AddConstantRow(grid, matches[index], index + 1);

        _constantsPanel.Widgets.Add(grid);
        ShowTruncationNotice(rendered, matches.Count);

        RunValidation();
    }

    private void AddConstantRow(MyraGrid grid, ScriptConstantEdit entry, int row)
    {
        ScriptConstantSymbol constant = entry.Constant;

        // A cell with nothing in it is simply not added - the grid only positions what it is given,
        // and most rows have neither a scope nor a comment.
        if (constant.Scope.Length > 0)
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

        if (constant.Comments.Length > 0)
            grid.AddWidget(BuildCommentsCell(constant), row, COMMENTS_COLUMN);

        grid.AddWidget(ScriptConstantEditors.BuildTypeCheckedCell(constant), row, TYPECHECKED_COLUMN);
    }

    private static MyraLabel BuildScopeCell(ScriptConstantSymbol constant)
    {
        var cell = MyraLabel.Hint(Truncate(constant.ScopeDisplay(), SCOPE_DISPLAY_MAX_CHARS));
        cell.Tooltip = constant.FullName;
        cell.Font = MyraStyle.GetUiFont(MyraStyle.FontSizeOffsetFor(SCOPE_FONT_SCALE));
        cell.MaxWidth = TEXT_CELL_MAX_WIDTH;

        return cell;
    }

    /// <summary>
    ///     Centres a label's text as well as the label itself.
    /// </summary>
    /// <param name="label">Label to centre; returned for chaining.</param>
    /// <remarks>
    ///     Widget alignment alone is not enough. An <c>Auto</c> column is sized by its widest row, so
    ///     every shorter label in it gets a cell wider than itself and its text stays against the left
    ///     edge until <c>TextAlign</c> says otherwise.
    /// </remarks>
    private static MyraLabel Centered(MyraLabel label)
    {
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.TextAlign = TextHorizontalAlignment.Center;

        return label;
    }

    private static MyraLabel BuildNameCell(ScriptConstantSymbol constant) =>
        new(constant.Name, MyraLabel.TextStyle.P) { Tooltip = TypeTooltip(constant) };

    private static MyraLabel BuildCommentsCell(ScriptConstantSymbol constant)
    {
        string joined = string.Join(" · ", constant.Comments);
        var cell = MyraLabel.Hint(Truncate(joined, COMMENT_DISPLAY_MAX_CHARS));
        cell.Tooltip = FullComments(constant);

        return cell;
    }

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
        text.Length <= maxChars ? text : text[..(maxChars - 1)] + "…";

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

    /// <summary>
    ///     Says so when the grid is showing fewer rows than were found.
    /// </summary>
    /// <param name="rendered">Rows actually built.</param>
    /// <param name="matched">Rows the filter allowed through.</param>
    private void ShowTruncationNotice(int rendered, int matched)
    {
        _truncatedLabel.Visible = rendered < matched;

        if (!_truncatedLabel.Visible)
            return;

        _truncatedLabel.Text = TazLang.GetEx(
            "script_constants_truncated",
            "Showing {0} of {1}",
            [rendered.ToString(), matched.ToString()]
        );

        _truncatedLabel.Tooltip = TazLang.Get("script_constants_truncated_tooltip");
    }

    /// <summary>Lets the grid reflow once a resize has settled.</summary>
    private void ThawGrid()
    {
        if (!IsDisposed)
            _constantsPanel.IsLayoutFrozen = false;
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

            if (_analysedLines.Length == 0)
            {
                ShowStatus(TazLang.Get("script_constants_stale"), 5);

                return;
            }

            // The lines the spans were located against, not whatever the script holds now. A newer
            // array would put the spans somewhere they were never measured.
            string[] updatedLines = (string[])_analysedLines.Clone();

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
