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
using ClassicUO.Utility.Logging;
using FontStashSharp.RichText;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows;

/// <summary>
///     Lets a user retune a script's constants without opening the script. Every edit replaces just the
///     initializer, so declarations keep their type, modifiers, and trailing comments.
/// </summary>
/// <remarks>Analysis runs off the UI thread and marshals back through <see cref="MainThreadQueue" /></remarks>
public class ScriptConstantsEditorWindow : MyraControl
{
    #region Constants

    /// <summary>Delay before a typed value is validated</summary>
    private const int VALIDATION_DEBOUNCE_MS = 250;

    /// <summary>Delay before the filter box rebuilds the grid</summary>
    private const int FILTER_DEBOUNCE_MS = 150;

    /// <summary>Delay before a settled resize reflows the grid</summary>
    private const int RESIZE_DEBOUNCE_MS = 300;

    /// <summary>Ceiling on rendered rows - every row is materialized, so there is no free upper bound</summary>
    private const int MAX_RENDERED_ROWS = 300;

    private const int ROOT_PADDING_HORIZONTAL = 10;
    private const int ROOT_PADDING_VERTICAL = 4;

    /// <summary>Gap between items on the toolbar and action rows</summary>
    private const int ROW_SPACING = 8;

    /// <summary>Inset each row item carries, matching <see cref="MyraButton" />'s own margin</summary>
    private const int ITEM_INSET = 2;

    private const int FILTER_BOX_WIDTH = 175;

    /// <summary>Font size of the window's own messages, relative to the UI font</summary>
    private const float NOTICE_FONT_SCALE = 0.85f;

    /// <summary>Font size of the 'Scope' column, relative to the UI font</summary>
    private const float SCOPE_FONT_SCALE = 0.8f;

    /// <summary>Ceiling on the status message's width, so a long error wraps rather than widening the row</summary>
    private const int STATUS_LABEL_MAX_WIDTH = 240;

    private const int WINDOW_MIN_WIDTH = 350;

    private const int WINDOW_MIN_HEIGHT = 250;
    private const int WINDOW_MAX_WIDTH = 1200;
    private const int WINDOW_MAX_HEIGHT = 1200;

    /// <summary>Share of the viewport the window opens at</summary>
    private const float WINDOW_INITIAL_WIDTH_FRACTION = 0.48f;

    private const float WINDOW_INITIAL_HEIGHT_FRACTION = 0.5f;

    /// <summary>Smallest size worth opening at</summary>
    private static readonly Point _initialSizeFloor = new(WINDOW_MIN_WIDTH, WINDOW_MIN_HEIGHT);

    /// <summary>
    ///     Largest size worth opening at, well under the resize ceiling. What converges 1080p and 1440p
    ///     onto roughly one width: the columns want a fixed width, not a share of the screen.
    /// </summary>
    private static readonly Point _initialSizeCeiling = new(950, 580);

    /// <summary>Size the window was last dragged to; session-only, cleared by the reset-size button</summary>
    private static Point? _sessionSize;

    private const int SCOPE_COLUMN = 0;
    private const int POSITION_COLUMN = 1;
    private const int NAME_COLUMN = 2;
    private const int VALUE_COLUMN = 3;
    private const int COMMENTS_COLUMN = 4;
    private const int TYPECHECKED_COLUMN = 5;

    private const int SCOPE_DISPLAY_MAX_CHARS = 24;
    private const int COMMENT_DISPLAY_MAX_CHARS = 32;
    private const int NAME_DISPLAY_MAX_CHARS = 36;

    /// <summary>
    ///     Ceiling on the columns whose text comes from the script. Needed on top of character
    ///     truncation, because a wide glyph run still measures wide.
    /// </summary>
    private const int TEXT_CELL_MAX_WIDTH = 180;

    #endregion

    #region Private members

    private readonly ScriptFile _script;
    private readonly List<ScriptConstantEdit> _constants = [];

    /// <summary>
    ///     Every unsaved value, including those whose row the current scope selection leaves out. Held
    ///     here rather than on the rows, which a re-list replaces.
    /// </summary>
    private readonly Dictionary<ScriptConstantKey, ScriptConstantDraft> _drafts = [];
    private readonly List<Action> _validators = [];
    private readonly FreezableStackPanel _constantsPanel = new() { Spacing = 2 };
    private readonly Debounce _validationDebounce;
    private readonly Debounce _resizeThaw;
    private readonly Debounce _filterDebounce;

    private ScriptAnalyzer? _analyzer;
    private string _filterText = string.Empty;

    /// <summary>Bumped whenever <see cref="_drafts" /> changes, so a dialog can tell its answer is late</summary>
    private int _draftRevision;

    private bool _includeCallableScope;
    private DateTime _statusUntil = DateTime.MinValue;

    /// <summary>
    ///     The lines <see cref="_constants" /> were analyzed from, and what a save writes into. Held
    ///     rather than re-read, so a write only ever trusts spans measured against this exact array.
    /// </summary>
    private string[] _analyzedLines = [];

    /// <summary>
    ///     Which analysis run the window is showing, so two overlapping parses cannot land out of order.
    /// </summary>
    private int _analysisGeneration;

    private MyraLabel _statusLabel = null!;
    private MyraLabel _unsavedLabel = null!;
    private MyraLabel _truncatedLabel = null!;
    private SearchBar _searchBar = null!;
    private MyraLabel _countLabel = null!;
    private MyraButton _saveButton = null!;

    private HorizontalStackPanel _runningNotice = null!;

    #endregion

    #region Ctor

    /// <param name="script">Script whose constants to edit</param>
    public ScriptConstantsEditorWindow(ScriptFile script) : base(script.FileName + " " + TazLang.Get("script_constants_title_suffix", "Constants"))
    {
        _script = script;
        _validationDebounce = new Debounce(() => Enqueue(RunValidation), VALIDATION_DEBOUNCE_MS);
        _resizeThaw = new Debounce(() => Enqueue(ThawGrid), RESIZE_DEBOUNCE_MS);
        _filterDebounce = new Debounce(() => Enqueue(BuildConstantsGrid), FILTER_DEBOUNCE_MS);

        Build();
        CenterInViewPort();
        UIManager.Add(this);
        BringOnTop();
        BeginAnalysis();
    }

    #endregion

    #region Public methods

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

    #endregion

    #region Private methods

    /// <summary>Queues work for the UI thread, catching a throw that would drop the frame's queue</summary>
    /// <param name="action">Work to run on the UI thread</param>
    /// <remarks>
    ///     <see cref="MainThreadQueue" /> invokes queued actions unguarded. Bubbling the dispatch instead
    ///     deadlocks - <see cref="Debounce" /> holds its lock across the call, and <see cref="Dispose" /> wants it.
    /// </remarks>
    private void Enqueue(Action action) => MainThreadQueue.EnqueueAction(() =>
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Log.Error($"Script constants window action failed - {ex}");

            if (!IsDisposed)
                ShowStatus(TazLang.GetEx("script_constants_error", "Error: {0}", [ex.Message]), 5);
        }
    });

    #region Layout

    /// <summary>Builds the window's content and fixes its size behavior</summary>
    private void Build()
    {
        var root = new VerticalStackPanel { Spacing = MyraStyle.STANDARD_SPACING, Padding = new Thickness(ROOT_PADDING_HORIZONTAL, ROOT_PADDING_VERTICAL) };
        root.Widgets.Add(BuildToolbar());
        root.Widgets.Add(BuildActionBar());
        root.Widgets.Add(BuildRunningNotice());

        // No scroll viewer of our own - ResizableWindow already wraps its content in one.
        root.Widgets.Add(_constantsPanel);

        SetRootContent(root);

        // Layout limits and resize clamp both, as OptionsWindow does. Only the former would let a
        // drag take the frame somewhere the content refuses to follow.
        _rootWindow.MinWidth = WINDOW_MIN_WIDTH;
        _rootWindow.MinHeight = WINDOW_MIN_HEIGHT;
        _rootWindow.MaxWidth = WINDOW_MAX_WIDTH;
        _rootWindow.MaxHeight = WINDOW_MAX_HEIGHT;

        _rootWindow.Props.Resize.MinWidth = WINDOW_MIN_WIDTH;
        _rootWindow.Props.Resize.MinHeight = WINDOW_MIN_HEIGHT;
        _rootWindow.Props.Resize.MaxWidth = WINDOW_MAX_WIDTH;
        _rootWindow.Props.Resize.MaxHeight = WINDOW_MAX_HEIGHT;

        ApplyInitialSize();

        // Frozen on the leading edge, so the first frame of a drag is already cheap. Resized, not
        // SizeChanged - Myra fires the latter for resets and restores too, stranding the grid frozen.
        _rootWindow.Resized += (_, _) =>
        {
            _constantsPanel.IsLayoutFrozen = true;
            _resizeThaw.Invoke();
        };
    }

    /// <summary>Gives the window its opening size and lets a resize stick for the session</summary>
    /// <remarks>
    ///     Order matters: assigning <see cref="ResizableWindowProps.InitialSizeStore" /> makes the
    ///     window re-read the store, so it must come second for a remembered size to beat the default.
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

        _rootWindow.Props.InitialSizeStore = new Accessor<Point?>(
            () => _sessionSize,
            value => _sessionSize = value
        );
    }

    /// <summary>Builds the filter, refresh, and scope row</summary>
    /// <returns>The toolbar</returns>
    private HorizontalStackPanel BuildToolbar()
    {
        var toolbar = new HorizontalStackPanel { Spacing = ROW_SPACING };

        // The bar's own count would sit after the field and shove the row along as it grows, so the
        // count is kept separate and pinned right.
        _searchBar = new SearchBar(
            new SearchBarProps { HintText = TazLang.Get("script_constants_filter_hint"), ShowResultCount = false })
        {
            Input =
            {
                // Fixed - the box reports its text's width to the layout, so without this typing resizes it.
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

            // Only changes what is listed, so unsaved edits survive it.
            BeginAnalysis(preserveEdits: true);
        };

        toolbar.Widgets.Add(includeLocals);

        // Last and right-aligned, so growing to "(400 constants, 16 match)" moves nothing before it.
        _countLabel = MyraLabel.Hint(string.Empty);
        _countLabel.Margin = new Thickness(ITEM_INSET);
        _countLabel.HorizontalAlignment = HorizontalAlignment.Right;
        StackPanel.SetProportionType(_countLabel, ProportionType.Fill);
        toolbar.Widgets.Add(_countLabel);

        return toolbar;
    }

    /// <summary>Builds the save row, and whatever the window has to say about it</summary>
    /// <returns>The action bar</returns>
    private HorizontalStackPanel BuildActionBar()
    {
        var bar = new HorizontalStackPanel { Spacing = ROW_SPACING };

        _saveButton = new MyraButton(TazLang.Get("script_constants_save"), SaveConstants)
        {
            Tooltip = TazLang.Get("script_constants_save_tooltip"), Enabled = false
        };

        bar.Widgets.Add(_saveButton);

        // Fixed text, so toggling it cannot move the layout.
        _unsavedLabel = NoticeLabel(TazLang.Get("script_constants_unsaved"), MyraTheme.Current.Notice);
        _unsavedLabel.Margin = new Thickness(ITEM_INSET);
        bar.Widgets.Add(_unsavedLabel);

        // Bounded and wrapping: an error is the one message long enough to want a second line.
        _statusLabel = NoticeLabel(string.Empty, null);
        _statusLabel.MaxWidth = STATUS_LABEL_MAX_WIDTH;
        _statusLabel.Wrap = true;
        _statusLabel.SingleLine = false;
        _statusLabel.Margin = new Thickness(ITEM_INSET);
        bar.Widgets.Add(_statusLabel);

        // Last and right-aligned, so the labels before it can come and go without moving it.
        _truncatedLabel = NoticeLabel(string.Empty, MyraTheme.Current.Notice);
        _truncatedLabel.Margin = new Thickness(ITEM_INSET);
        _truncatedLabel.HorizontalAlignment = HorizontalAlignment.Right;
        StackPanel.SetProportionType(_truncatedLabel, ProportionType.Fill);
        bar.Widgets.Add(_truncatedLabel);

        return bar;
    }

    /// <summary>Builds a message label, hidden until there is something to say</summary>
    /// <param name="text">Initial text</param>
    /// <param name="color">Text color, or null for the hint default</param>
    /// <returns>The label</returns>
    private static MyraLabel NoticeLabel(string text, Color? color)
    {
        var label = MyraLabel.Hint(text, color);
        label.Font = MyraStyle.GetUiFont(MyraStyle.FontSizeOffsetFor(NOTICE_FONT_SCALE));
        label.Visible = false;

        return label;
    }

    /// <summary>Builds the notice warning that a running script keeps the values it started with</summary>
    /// <returns>The notice, hidden until the script is playing</returns>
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

    #endregion

    #region Analysis

    /// <summary>Applies a new filter and rebuilds the grid</summary>
    /// <param name="query">What the user typed, or empty when the box was cleared</param>
    /// <param name="immediate">Rebuild now rather than waiting for typing to settle</param>
    /// <remarks>Debounced - a rebuild materializes every visible row</remarks>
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

    /// <summary>Reports the constant count, and how many the filter lets through</summary>
    /// <param name="matched">Constants the filter allowed; equals the total when unfiltered</param>
    /// <remarks>Two phrasings, because "(400 constants)" alone reads as if the filter found nothing</remarks>
    private void UpdateCountText(int matched) =>
        _countLabel.Text = string.IsNullOrWhiteSpace(_filterText)
            ? TazLang.GetEx("script_constants_count", "({0} constants)", [_constants.Count.ToString()])
            : TazLang.GetEx(
                "script_constants_count_filtered",
                "({0} constants, {1} match)",
                [_constants.Count.ToString(), matched.ToString()]
            );

    /// <summary>Shows a transient message on the action row</summary>
    /// <param name="text">Message to show</param>
    /// <param name="seconds">How long to keep it up; zero or less leaves it indefinitely</param>
    private void ShowStatus(string text, float seconds)
    {
        _statusLabel.Text = text;
        _statusLabel.Visible = true;
        // MaxValue is the sentinel Update() reads as "leave it up".
        _statusUntil = seconds <= 0 ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(seconds);
    }

    /// <summary>
    ///     Analyzes the script on a worker and rebuilds the grid when it lands. Lines are snapshotted
    ///     first, so the worker never reads a field the UI thread may replace under it.
    /// </summary>
    /// <param name="preserveEdits">Carry unsaved edits onto the new symbols; for a re-list that leaves the file untouched</param>
    /// <remarks>Each call takes a new generation; a superseded result is discarded, not rendered</remarks>
    private void BeginAnalysis(bool preserveEdits = false)
    {
        int generation = ++_analysisGeneration;

        _filterDebounce.Cancel();

        // Existing rows stay up until the new ones replace them. Clearing here would both flicker and
        // strand a mid-parse edit on an entry no longer in _constants, which OnEntryChanged reads as clean.
        if (_constants.Count == 0)
        {
            _constantsPanel.Widgets.Clear();
            _constantsPanel.Widgets.Add(new MyraLabel(TazLang.Get("script_constants_analyzing"), MyraLabel.TextStyle.P));
        }

        _runningNotice.Visible = _script.IsPlaying;

        string[] lines = ReadCurrentLines();
        bool isCSharp = _script.Type == ScriptFile.ScriptType.CSharp;
        ScriptConstantScopes scopes = _includeCallableScope ? ScriptConstantScopes.All : ScriptConstantScopes.Default;
        bool carryDrafts = preserveEdits && DraftsSurvive(lines);

        Task.Run(() =>
        {
            // Deliberately the broad type - the analyzer is the seam between the two languages.
            ScriptAnalyzer analyzer = isCSharp ? new CSharpScriptAnalyzer(lines) : new PythonScriptAnalyzer(lines);
            ScriptConstantSymbol[] symbols = analyzer.GetConstants(scopes);

            Enqueue(() => OnAnalysisComplete(generation, analyzer, lines, symbols, carryDrafts));
        });
    }

    /// <summary>Whether the stored drafts can outlive a re-analysis of these lines</summary>
    /// <param name="lines">Lines the new analysis will run against</param>
    /// <returns>False once a draft has been dropped, so the caller must not preserve any</returns>
    /// <remarks>
    ///     A draft holds a plain offset into the lines it was measured against. Let one cross a file
    ///     that moved underneath and it writes into whatever now sits at that offset, which
    ///     <see cref="ScriptSpanWriter" /> waves through whenever the text there happens to match.
    /// </remarks>
    private bool DraftsSurvive(string[] lines)
    {
        if (_drafts.Count == 0 || lines.SequenceEqual(_analyzedLines))
            return true;

        _drafts.Clear();
        _draftRevision++;
        ShowStatus(TazLang.Get("script_constants_stale_dropped"), 5);

        return false;
    }

    /// <summary>
    ///     The script's lines as they are on disk right now.
    /// </summary>
    /// <returns>The current lines, or the last known ones if the file has gone</returns>
    /// <remarks>
    ///     Re-read rather than trusting the cached array: the script editor, another constants window or
    ///     an external editor may have replaced the contents since.
    ///     <para>
    ///         On the UI thread despite the IO - <see cref="ScriptFile.ReadFromFile" /> also rebuilds
    ///         <c>FileContentsJoined</c> and drops the compiled script, state a running script shares.
    ///         A side-effect-free read belongs with the wider <c>ReadFromFile</c> cleanup.
    ///     </para>
    /// </remarks>
    private string[] ReadCurrentLines()
    {
        // A missing file keeps whatever was last read, so a deleted script still shows its constants
        // rather than emptying the window.
        if (_script.FileExists())
            _script.FileContents = _script.ReadFromFile();

        return _script.FileContents ?? [];
    }

    /// <summary>Takes a finished analysis, unless a later one has superseded it</summary>
    /// <param name="generation">Which <see cref="BeginAnalysis" /> call produced this result</param>
    /// <param name="analyzer">Analyzer that produced the symbols; kept for validating edits</param>
    /// <param name="lines">The lines the symbols were located against</param>
    /// <param name="symbols">The constants found</param>
    /// <param name="preserveEdits">Whether unsaved edits carry over onto the new symbols</param>
    private void OnAnalysisComplete(
        int generation,
        ScriptAnalyzer analyzer,
        string[] lines,
        ScriptConstantSymbol[] symbols,
        bool preserveEdits
    )
    {
        // Analysis runs off-thread and several can overlap, so only the newest invocation's results
        // are worth rendering.
        if (IsDisposed || generation != _analysisGeneration)
            return;

        if (!preserveEdits)
            _drafts.Clear();

        _analyzer = analyzer;
        _analyzedLines = lines;
        _constants.Clear();
        _constants.AddRange(symbols.Select(symbol => new ScriptConstantEdit(symbol)));

        ApplyDrafts();
        _draftRevision++;
        SetDirty(_drafts.Count > 0);

        BuildConstantsGrid();
    }

    /// <summary>Puts each stored draft back on its row, where that row exists</summary>
    /// <remarks>
    ///     A draft that turns out to match the source is dropped, so re-analysing a value someone edited
    ///     back to what it was does not leave the window claiming unsaved changes.
    /// </remarks>
    private void ApplyDrafts()
    {
        foreach (ScriptConstantEdit entry in _constants)
        {
            ScriptConstantKey key = KeyOf(entry);

            if (!_drafts.TryGetValue(key, out ScriptConstantDraft draft))
                continue;

            entry.EditValue = draft.Value;

            if (entry.IsDirty)
                // Re-point at the symbol this analysis produced, so only a draft with no row left can
                // be holding a span from an earlier one.
                _drafts[key] = draft with { Symbol = entry.Constant };
            else
                _drafts.Remove(key);
        }
    }

    /// <summary>The drafts with a row in the grid, and the drafts without one</summary>
    /// <returns>Both sets; together they are every draft</returns>
    private (List<ScriptConstantDraft> Listed, List<ScriptConstantDraft> Hidden) SplitDrafts()
    {
        var rows = new HashSet<ScriptConstantKey>();

        foreach (ScriptConstantEdit entry in _constants)
            rows.Add(KeyOf(entry));

        var listed = new List<ScriptConstantDraft>();
        var hidden = new List<ScriptConstantDraft>();

        foreach ((ScriptConstantKey key, ScriptConstantDraft draft) in _drafts)
            (rows.Contains(key) ? listed : hidden).Add(draft);

        return (listed, hidden);
    }

    /// <summary>Identifies one entry's declaration across a re-analysis of the same file</summary>
    /// <param name="entry">Entry to key</param>
    /// <returns>Its key</returns>
    /// <remarks>The position is what separates two rows sharing a name - Python can bind one name twice</remarks>
    private static ScriptConstantKey KeyOf(ScriptConstantEdit entry) => KeyOf(entry.Constant);

    /// <inheritdoc cref="KeyOf(ScriptConstantEdit)" />
    /// <param name="symbol">Declaration to key</param>
    private static ScriptConstantKey KeyOf(ScriptConstantSymbol symbol) =>
        new(symbol.FullName, symbol.DeclarationRange.Start);

    #endregion

    #region Grid

    /// <summary>Rebuilds the grid from <see cref="_constants" />, honouring the filter</summary>
    private void BuildConstantsGrid()
    {
        // Also reached from the filter's debounce, so a tick that beat Dispose to the main-thread
        // queue must not touch the widget tree.
        if (IsDisposed)
            return;

        _constantsPanel.Widgets.Clear();
        _validators.Clear();

        if (_analyzer is null)
            return;

        var matches = Filtered().ToList();
        UpdateCountText(matches.Count);

        // A placeholder when nothing matches - "no constants at all" and "none match the filter" are
        // different messages.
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

        // GridColumnInfo offers only left or right, so headers are centered per widget. Cells keep
        // their own alignment.
        foreach (Widget header in headers)
            if (header is MyraLabel label)
                Centered(label);

        // The glyph alone is a tiny hover target, so the header carries the explanation too.
        headers[TYPECHECKED_COLUMN].Tooltip = TazLang.Get("script_constants_column_typechecked_tooltip");

        for (int index = 0; index < rendered; index++)
            AddConstantRow(grid, matches[index], index + 1);

        _constantsPanel.Widgets.Add(grid);
        ShowTruncationNotice(rendered, matches.Count);

        RunValidation();
    }

    /// <summary>Adds one constant's row to the grid</summary>
    /// <param name="grid">Grid to add to</param>
    /// <param name="entry">Entry the row edits</param>
    /// <param name="row">Row index; row zero holds the headers</param>
    private void AddConstantRow(MyraGrid grid, ScriptConstantEdit entry, int row)
    {
        ScriptConstantSymbol constant = entry.Constant;

        // An empty cell is simply not added; the grid only positions what it is given.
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

    /// <summary>Builds a cell to hold the given constant's enclosing scope</summary>
    /// <param name="constant">Constant to describe</param>
    /// <returns>The cell</returns>
    private static MyraLabel BuildScopeCell(ScriptConstantSymbol constant)
    {
        var cell = MyraLabel.Hint(Truncate(constant.ScopeDisplay(), SCOPE_DISPLAY_MAX_CHARS));
        cell.Tooltip = constant.FullName;
        cell.Font = MyraStyle.GetUiFont(MyraStyle.FontSizeOffsetFor(SCOPE_FONT_SCALE));
        cell.MaxWidth = TEXT_CELL_MAX_WIDTH;

        return cell;
    }

    /// <summary>Centers a label's text as well as the label itself</summary>
    /// <param name="label">Label to centre</param>
    /// <returns>The same label, for chaining</returns>
    /// <remarks>
    ///     Both are needed: an <c>Auto</c> column is sized by its widest row, so a shorter label gets a
    ///     cell wider than itself and its text stays left until <c>TextAlign</c> says otherwise.
    /// </remarks>
    private static MyraLabel Centered(MyraLabel label)
    {
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.TextAlign = TextHorizontalAlignment.Center;

        return label;
    }

    /// <summary>Builds a cell to hold the given constant's name</summary>
    /// <param name="constant">Constant to name</param>
    /// <returns>The cell</returns>
    /// <remarks>Bounded like the other script-sourced columns - an identifier has no length limit</remarks>
    private static MyraLabel BuildNameCell(ScriptConstantSymbol constant)
    {
        var cell = new MyraLabel(Truncate(constant.Name, NAME_DISPLAY_MAX_CHARS), MyraLabel.TextStyle.P)
        {
            Tooltip = TypeTooltip(constant) is { } type
                ? constant.Name + "\n" + type
                : constant.Name,
            MaxWidth = TEXT_CELL_MAX_WIDTH
        };

        return cell;
    }

    /// <summary>Builds a cell to hold the given constant's comments</summary>
    /// <param name="constant">Constant whose comments to show</param>
    /// <returns>The cell</returns>
    private static MyraLabel BuildCommentsCell(ScriptConstantSymbol constant)
    {
        string joined = string.Join(" · ", constant.Comments);
        var cell = MyraLabel.Hint(Truncate(joined, COMMENT_DISPLAY_MAX_CHARS));
        cell.Tooltip = FullComments(constant);

        return cell;
    }

    /// <summary>The constant's comments, one per line, for a tooltip</summary>
    /// <param name="constant">Constant whose comments to join</param>
    /// <returns>The joined comments</returns>
    private static string FullComments(ScriptConstantSymbol constant) => string.Join(Environment.NewLine, constant.Comments);

    /// <summary>The constant's one-based <c>line:column</c>, as the position column shows it</summary>
    /// <param name="constant">Constant to locate</param>
    /// <returns>The formatted position</returns>
    private static string PositionText(ScriptConstantSymbol constant) =>
        $"{constant.Value.Range.Start.Line + 1}:{constant.Value.Range.Start.Column + 1}";

    /// <summary>The declared type, phrased for a tooltip</summary>
    /// <param name="constant">Constant to describe</param>
    /// <returns>The tooltip text, or null when the language stated no type</returns>
    private static string? TypeTooltip(ScriptConstantSymbol constant) =>
        string.IsNullOrEmpty(constant.DeclaredType)
            ? null
            : TazLang.Get("script_constants_declared_type", [constant.DeclaredType]);

    /// <summary>Shortens display text, leaving the full value to the tooltip</summary>
    /// <param name="text">Text to shorten</param>
    /// <param name="maxChars">Longest result, ellipsis included</param>
    /// <returns>The shortened text</returns>
    private static string Truncate(string text, int maxChars) =>
        text.Length <= maxChars ? text : text[..(maxChars - 1)] + "…";

    /// <summary>The constants the filter box lets through, matched against name, value and comments</summary>
    /// <returns>The matching entries, or every entry when the filter is empty</returns>
    private IEnumerable<ScriptConstantEdit> Filtered()
    {
        if (string.IsNullOrWhiteSpace(_filterText))
            return _constants;

        return _constants.Where(entry => entry.Constant.FullName.Contains(_filterText, StringComparison.OrdinalIgnoreCase) ||
                                         entry.EditValue.Contains(_filterText, StringComparison.OrdinalIgnoreCase) ||
                                         entry.Constant.Comments.Any(comment => comment.Contains(_filterText, StringComparison.OrdinalIgnoreCase))
        );
    }

    /// <summary>What to show when the script declares no constants at all</summary>
    /// <returns>The per-language message, since what counts as a constant differs</returns>
    private string EmptyStateText() => _script.Type == ScriptFile.ScriptType.CSharp
        ? TazLang.Get("script_constants_empty_csharp")
        : TazLang.Get("script_constants_empty_python");

    #endregion

    #region Editing and saving

    /// <summary>Takes an edit to any value: records the draft, updates unsaved state, queues validation</summary>
    private void OnEntryChanged()
    {
        // IsDirty is cached per entry, so the scan itself is bool reads rather than string compares.
        foreach (ScriptConstantEdit entry in _constants)
        {
            ScriptConstantKey key = KeyOf(entry);

            if (entry.IsDirty)
                _drafts[key] = new ScriptConstantDraft(entry.Constant, entry.EditValue);
            else
                _drafts.Remove(key);
        }

        _draftRevision++;
        SetDirty(_drafts.Count > 0);
        _validationDebounce.Invoke();
    }

    /// <summary>Puts the Save button and unsaved marker in step with whether anything was edited</summary>
    /// <param name="dirty">Whether any value differs from what was analyzed</param>
    private void SetDirty(bool dirty)
    {
        _saveButton.Enabled = dirty;
        _unsavedLabel.Visible = dirty;
    }

    /// <summary>Says so when the grid shows fewer rows than were found</summary>
    /// <param name="rendered">Rows actually built</param>
    /// <param name="matched">Rows the filter allowed through</param>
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

    /// <summary>Lets the grid reflow once a resize has settled</summary>
    private void ThawGrid()
    {
        // Debounced from the UI thread, so the window may already be gone by the time this fires.
        if (!IsDisposed)
            _constantsPanel.IsLayoutFrozen = false;
    }

    /// <summary>Re-runs every visible row's validation</summary>
    private void RunValidation()
    {
        // Debounced from the UI thread, so the window may already be gone by the time this fires.
        if (IsDisposed)
            return;

        // Each validator short-circuits on a clean entry, so only edited rows actually reparse.
        foreach (Action validate in _validators)
            validate();
    }

    /// <summary>Re-reads the script from disk and re-analyzes it</summary>
    private void RefreshConstants()
    {
        if (!_script.FileExists())
            return;

        BeginAnalysis();
        ShowStatus(TazLang.Get("script_constants_refreshed"), 3);
    }

    /// <summary>
    ///     Saves any edits done by the user, prompting first about edits the current scope selection
    ///     leaves off the grid, then about any that failed validation.
    /// </summary>
    private void SaveConstants()
    {
        if (_drafts.Count == 0)
            return;

        // Debounced, so a click soon after a keystroke would otherwise judge a value nobody has checked.
        RunValidation();

        (List<ScriptConstantDraft> listed, List<ScriptConstantDraft> hidden) = SplitDrafts();

        if (hidden.Count == 0)
        {
            ConfirmInvalidThenWrite(listed);
            return;
        }

        int revision = _draftRevision;

        UIManager.Add(new ChoiceModal(
            TazLang.Get("script_constants_hidden_title"),
            TazLang.GetEx(
                "script_constants_hidden_question",
                "{0} change(s) are on constants not listed right now.\nSave those too?",
                [hidden.Count.ToString()]
            ),
            choice => OnHiddenDraftsAnswered(choice, revision),
            TazLang.Get("script_constants_hidden_save_all"),
            TazLang.Get("script_constants_hidden_discard")
        ));
    }

    /// <summary>Acts on the answer to the hidden-drafts prompt</summary>
    /// <param name="choice">What the user picked</param>
    /// <param name="revision">Draft revision the prompt was built from</param>
    /// <remarks>
    ///     The window stays live behind a modal, so an answer can arrive describing a set that has
    ///     moved. Discarding then throws away drafts the prompt never counted, so ask again instead.
    /// </remarks>
    private void OnHiddenDraftsAnswered(ModalChoice choice, int revision)
    {
        if (IsDisposed || choice == ModalChoice.Cancel)
            return;

        if (revision != _draftRevision)
        {
            SaveConstants();
            return;
        }

        (List<ScriptConstantDraft> listed, List<ScriptConstantDraft> hidden) = SplitDrafts();

        if (choice == ModalChoice.Primary)
        {
            listed.AddRange(hidden);
        }
        else
        {
            // Dropped here rather than left to the save's re-analysis, which never runs when the
            // discarded drafts were the only ones there were.
            foreach (ScriptConstantDraft draft in hidden)
                _drafts.Remove(KeyOf(draft.Symbol));

            _draftRevision++;
            SetDirty(_drafts.Count > 0);
        }

        ConfirmInvalidThenWrite(listed);
    }

    /// <summary>Writes the given drafts, asking first if any of them is not a valid value</summary>
    /// <param name="drafts">Drafts to write</param>
    /// <remarks>
    ///     Validates here rather than reading each row's last verdict: a row the filter or the row cap
    ///     left unbuilt was never checked, and a hidden draft has no row to check at all.
    /// </remarks>
    private void ConfirmInvalidThenWrite(List<ScriptConstantDraft> drafts)
    {
        if (drafts.Count == 0 || _analyzer is null)
            return;

        int invalid = drafts.Count(draft => _analyzer.ValidateValue(draft.Symbol, draft.Value) != ScriptValueProblem.None);

        if (invalid == 0)
        {
            WriteConstants(drafts);
            return;
        }

        int revision = _draftRevision;

        UIManager.Add(new ConfirmationModal(
            TazLang.Get("script_constants_invalid_title"),
            TazLang.GetEx(
                "script_constants_invalid_question",
                "{0} value(s) are not valid. Saving them may break the script.",
                [invalid.ToString()]
            ),
            // Modal outlives this call, so the window may be gone when it answers.
            confirmed =>
            {
                if (!confirmed || IsDisposed)
                    return;

                // An edit made while the dialog was up leaves both this list and the count the dialog
                // quoted describing values the user has moved past. Ask again about what is there now.
                if (revision != _draftRevision)
                    SaveConstants();
                else
                    WriteConstants(drafts);
            },
            TazLang.Get("script_constants_invalid_confirm")
        ));
    }

    /// <summary>Writes the given values into the analyzed lines and saves the script</summary>
    /// <param name="drafts">Drafts to write</param>
    /// <remarks>
    ///     Aborts before touching the file if it no longer matches what was analyzed - the spans are
    ///     plain offsets, and writing them into shifted lines would corrupt it.
    /// </remarks>
    private void WriteConstants(List<ScriptConstantDraft> drafts)
    {
        try
        {
            // No analyzed lines means no spans to trust, so there is nothing safe to write.
            if (_analyzedLines.Length == 0)
            {
                ShowStatus(TazLang.Get("script_constants_stale"), 5);
                return;
            }

            // ScriptSpanWriter only checks the text it is about to overwrite, which the clone below
            // still matches however far the file has moved on. So compare against the file itself.
            if (!ReadCurrentLines().SequenceEqual(_analyzedLines))
            {
                ShowStatus(TazLang.Get("script_constants_stale"), 5);
                return;
            }

            // The array the spans were measured against, not whatever the script holds now.
            string[] updatedLines = (string[])_analyzedLines.Clone();

            // Right to left, so an earlier write cannot shift the offsets of a span to its right.
            IEnumerable<ScriptConstantDraft> ordered = drafts
                .OrderByDescending(draft => draft.Symbol.Value.Range.Start.Column);

            foreach (ScriptConstantDraft draft in ordered)
                if (!ScriptSpanWriter.TryWrite(updatedLines, draft.Symbol.Value, draft.Value))
                {
                    ShowStatus(TazLang.Get("script_constants_stale"), 5);
                    return;
                }

            // A rejected write leaves the file as it was, so the edits stay on screen to retry with.
            if (!_script.OverrideFileContents(string.Join("\n", updatedLines)))
            {
                ShowStatus(TazLang.Get("script_constants_save_failed"), 5);
                return;
            }

            // The spans moved, and only a fresh analysis knows where to.
            BeginAnalysis();
            ShowStatus(TazLang.Get("script_constants_saved"), 3);
        }
        catch (Exception ex)
        {
            ShowStatus(TazLang.GetEx("script_constants_error", "Error: {0}", [ex.Message]), 5);
        }
    }

    #endregion

    #endregion
}
