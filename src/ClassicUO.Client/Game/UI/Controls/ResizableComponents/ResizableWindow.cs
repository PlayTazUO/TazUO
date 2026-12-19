#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using ClassicUO.Configuration;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.Input;
using Microsoft.Xna.Framework;
using Myra.Events;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.Controls.ResizableComponents;

/// <summary>
///     A Myra <see cref="Window" /> that supports edge/corner drag-resizing, minimizing to its title bar,
///     and persisting its size, based on the behavior configured via <see cref="Props" />. It can also
///     carry a help affordance in its title bar, which it owns - see <see cref="Help" />.
/// </summary>
public class ResizableWindow : Window, IDisposable
{
    #region Events

    /// <summary>
    ///     Raised after the window's size has changed as a result of a drag-resize operation.
    /// </summary>
    public event EventHandler<ResizeEventArgs>? Resized;

    #endregion

    #region Accessors

    /// <summary>
    ///     Gets the properties that define the behavior and configuration
    ///     of the resizable window, including resize behavior and minimization settings.
    /// </summary>
    public ResizableWindowProps Props { get; }

    /// <summary>
    ///     Gets a value indicating whether the current instance has been disposed.
    /// </summary>
    public bool IsDisposed { get; private set; }

    /// <summary>
    ///     Gets a value indicating whether the window is currently minimized.
    ///     When minimized, the window's content is hidden, and its size settings are temporarily overridden.
    /// </summary>
    public bool IsMinimized { get; private set; }

    /// <summary>
    ///     Gets a value indicating whether the window is currently resizable.
    /// </summary>
    /// <remarks>
    ///     A window is considered resizable if resizing is enabled via the configuration
    ///     properties, and the window is not minimized.
    /// </remarks>
    public bool IsCurrentlyResizable => Props.Resize.Enabled && !IsMinimized;

    /// <summary>
    ///     The window's title text
    /// </summary>
    [Category("Appearance")]
    public new string Title
    {
        get => base.Title;

        set
        {
            base.Title = value;
            RefreshTitlePanelMetrics();
        }
    }

    /// <summary>
    ///     The help affordance offered in the title bar, to the left of the close button. Null for a
    ///     window that documents nothing.
    /// </summary>
    /// <remarks>
    ///     Owned while assigned: replacing it, or closing the window, dismisses the outgoing one's
    ///     modal. One <see cref="HelpButton" /> per window - assigning the same instance twice
    ///     reparents it away from the first.
    /// </remarks>
    public HelpButton? Help
    {
        get => _helpButton;

        set
        {
            if (value == null)
                RemoveHelpButton();
            else
                ConfigureHelpButton(value);
        }
    }

    /// <summary>
    ///     Gets or sets the horizontal alignment of the title label within the title panel.
    /// </summary>
    public HorizontalAlignment TitleLabelAlignment
    {
        get => _titleLabel.HorizontalAlignment;
        set => _titleLabel.HorizontalAlignment = value;
    }

    /// <summary>
    ///     Gets the glyph displayed on the minimize/maximize button for the current <see cref="IsMinimized" /> state.
    /// </summary>
    private string MinMaxButtonText => IsMinimized ? "□" : "−";

    /// <summary>
    ///     Gets the point size the minimize/maximize glyph is drawn at. The two states use different
    ///     glyphs and one of them is a bare dash, which needs the extra size to read as a control
    ///     rather than as a hairline.
    /// </summary>
    private int MinMaxGlyphSize => IsMinimized ? MINIMIZE_BTN_GLYPH_SIZE : RESTORE_BTN_GLYPH_SIZE;

    #endregion

    #region Members

    /// <summary>Point size for the restore glyph, a hollow square.</summary>
    private const int MINIMIZE_BTN_GLYPH_SIZE = 24;

    /// <summary>Point size for the minimize glyph. Larger, because it is a bare dash and reads as a
    /// hairline at the square's size.</summary>
    private const int RESTORE_BTN_GLYPH_SIZE = 32;

    /// <summary>Stand-in for an unbounded measure - Myra has no "infinity" for one.</summary>
    private static readonly Point _unboundedMeasure = new(2000, 2000);

    /// <summary>Tightens the title bar around the glyph buttons, which carry no padding of their own.</summary>
    private static readonly Thickness _titlePanelPadding = new(0, 1, 0, 3);

    private ResizeEdges? _activeResizeEdge;
    private DragDirection _allowedDragDirections;

    private Point _resizeStartMouse;
    private int _resizeStartLeft;
    private int _resizeStartTop;
    private int _resizeStartWidth;
    private int _resizeStartHeight;

    private int? _restoreMinWidth;
    private int? _restoreMinHeight;
    private int? _restoreWidth;
    private int? _restoreHeight;
    private bool _restoreAutoWidth;
    private bool _restoreAutoHeight;

    private bool _isOverridingCursorStyle;

    /// <summary>Whether the window carries a user-chosen size (drag-resized or restored from
    /// persistence), as opposed to sizing itself to its content. Decides if the reset-size button
    /// has anything to reset.</summary>
    private bool _isManuallySized;

    private int _titlePanelFullWidth;

    #region Components

    private IconButton? _minMaxButton;

    private IconButton? _resetSizeButton;

    private HelpButton? _helpButton;

    private Widget? _content;

    #endregion

    #endregion

    #region Constructors

    /// <summary>
    ///     Initializes a new instance of the <see cref="ResizableWindow" /> class.
    /// </summary>
    /// <param name="props">Properties defining initial window state and resize behavior.</param>
    public ResizableWindow(ResizableWindowProps? props = null)
    {
        Props = props ?? new ResizableWindowProps();
        Props.PropertyChanged += OnPropsChanged;

        // Ahead of Configure, and only here: Configure re-runs on every property change, and
        // re-applying these would undo whatever a caller has since done to the title bar.
        TitlePanel.Padding = _titlePanelPadding;
        _titleLabel.VerticalAlignment = VerticalAlignment.Center;

        Configure(null);
    }

    #endregion

    #region Public Methods

    /// <summary>
    ///     Minimizes the window to its title bar only.
    /// </summary>
    public void Minimize()
    {
        if (IsMinimized)
            return;

        // Store the min width/height - we'll need to reset them
        // to make sure the window does indeed shrink properly
        _restoreMinWidth = MinWidth;
        _restoreMinHeight = MinHeight;

        _restoreAutoWidth = !Width.HasValue;
        _restoreAutoHeight = !Height.HasValue;
        _restoreWidth = Width ?? Bounds.Width;
        _restoreHeight = Height ?? Bounds.Height;

        MinWidth = null;
        MinHeight = null;
        Width = null;
        Height = null;

        IsMinimized = true;
        UpdateMinMaxButtonLabel();
        // Using 'Visible' to hide causes some padding to remain. This is a bit of an ugly workaround.
        base.Content = null;
        InvalidateMeasure();
    }

    /// <summary>
    ///     Restores the window to its previous size after being minimized.
    ///     Does nothing when called without a previous call to minimize.
    /// </summary>
    public void Maximize()
    {
        if (!IsMinimized)
            return;

        IsMinimized = false;
        MinWidth = _restoreMinWidth;
        MinHeight = _restoreMinHeight;
        Width = _restoreAutoWidth ? null : _restoreWidth;
        Height = _restoreAutoHeight ? null : _restoreHeight;

        _restoreWidth = 0;
        _restoreHeight = 0;

        UpdateMinMaxButtonLabel();
        base.Content = _content;
        InvalidateMeasure();
    }

    /// <summary>
    ///     A handler that should be called by the UI I.S when the window loses focus, stopping any active resizing.
    ///     This is necessary due to the lack of built-in support at the Myra level.
    /// </summary>
    public void OnFocusLost()
    {
        if (_activeResizeEdge.HasValue)
            OnDragStop(null, EventArgs.Empty);

        StopOverridingCursorStyle();
    }

    /// <summary>
    ///     Disposes of the window resources and unregisters mouse event handlers.
    /// </summary>
    public void Dispose()
    {
        if (IsDisposed)
            return;

        Props?.PropertyChanged -= OnPropsChanged;
        // The help modal lives in UIManager in its own right, so closing the window it belongs to
        // would otherwise leave it on screen with nothing to dismiss it from.
        _helpButton?.CloseModal();
        Mouse.Moved -= OnMouseMovedWhileInWindow;
        Mouse.LeftButtonClickStateChanged -= LeftClickChangedHandler;
        Mouse.Moved -= OnMouseMovedWhileResizing;
        TitlePanel?.TouchDoubleClick -= OnMinMaxButtonClick;
        StopOverridingCursorStyle();

        IsDisposed = true;
        GC.SuppressFinalize(this);
    }

    #region Overrides

    /// <summary>
    ///     Gets or sets the content of the window
    /// </summary>
    public override Widget? Content
    {
        get => base.Content;
        set
        {
            if (value == null)
            {
                _content = null;
                base.Content = null;
                return;
            }

            Widget component = Props.Resize.ScrollerMode == ScrollViewerMode.None
                ? value
                : WrapWithScrollViewer(value);

            _content = component;

            // If we're currently minimized, just keep track of the new content via _content but don't replace the base.Content.
            // This way we remain minimized but maximize will display the new content.
            if (!IsMinimized)
            {
                base.Content = component;
                InvalidateMeasure();
            }
        }
    }

    /// <summary>
    ///     Handles mouse leave events, resetting the cursor style if necessary.
    /// </summary>
    public override void OnMouseLeft()
    {
        base.OnMouseLeft();
        Mouse.Moved -= OnMouseMovedWhileInWindow;

        // Stop overriding cursor style if the mouse has left the window, and we're not currently resizing
        if (_isOverridingCursorStyle && !_activeResizeEdge.HasValue)
            StopOverridingCursorStyle();
    }

    /// <summary>
    ///     Initiates a resize operation if the user clicks on a resize handle.
    /// </summary>
    public override void OnTouchDown(TouchEventArgs args)
    {
        // To preserve normal Myra window behavior, we have to consider whether the window is in front.
        // If not, the click is 'directed' to bringing-to-front rather than dragging
        Widget[] widgets = (Parent != null ? Parent.GetChildren() : Desktop.Widgets).ToArray();
        if (widgets[^1] != this)
        {
            // The base cals BringToFront so we just let it take control here.
            base.OnTouchDown(args);
            // If we ever want the visual cursor style changed right after focusing, we can add it here.
            // Just a nitpick.
            return;
        }

        if (!IsCurrentlyResizable)
            return;

        // Checked before the edge is latched; a held item means no resize, and leaving _activeResizeEdge set
        // here would strand it - the clearing paths are only wired up further down.
        if (Client.Game.UO.GameCursor.ItemHold.Enabled)
            return;

        _activeResizeEdge = GetResizerUnderCursor();
        if (!_activeResizeEdge.HasValue)
            return;

        _resizeStartMouse = Mouse.Position;
        _resizeStartLeft = Left;
        _resizeStartTop = Top;
        _resizeStartWidth = Width ?? Bounds.Width;
        _resizeStartHeight = Height ?? Bounds.Height;

        // Disable dragging during resize. This makes behavior more consistent.
        _allowedDragDirections = DragDirection;
        DragDirection = DragDirection.None;

        Mouse.LeftButtonClickStateChanged += LeftClickChangedHandler;
        Mouse.Moved += OnMouseMovedWhileResizing;
    }

    /// <summary>
    ///     Handles touch-up events, stopping any active dragging or resizing.
    /// </summary>
    public override void OnTouchUp()
    {
        base.OnTouchUp();
        OnDragStop(null, EventArgs.Empty);
    }

    /// <summary>
    ///     Closes the window and disposes of its resources.
    /// </summary>
    public override void Close()
    {
        base.Close();
        Dispose();
    }

    /// <summary>
    ///     Handles mouse entry events, registering mouse movement handlers.
    /// </summary>
    public override void OnMouseEntered()
    {
        base.OnMouseEntered();
        Mouse.Moved += OnMouseMovedWhileInWindow;
    }

    #endregion

    #endregion

    #region Private Methods

    /// <summary>
    ///     Configures the window UI components.
    /// </summary>
    /// <param name="e">An optional property changed event arguments, if the call was triggered by property changes</param>
    private void Configure(PropertyChangedEventArgs? e)
    {
        if (e == null || e.PropertyName == nameof(Props.InitialSizeStore))
        {
            Point? initialSize = Props.InitialSizeStore?.Get();
            if (initialSize.HasValue)
            {
                Width = initialSize.Value.X;
                Height = initialSize.Value.Y;

                // A persisted size is the remnant of a manual resize, so the way back belongs in
                // the title bar from the start.
                _isManuallySized = true;
            }
        }

        // The close button is kinda ugly, so we center it manually during construction.
        CloseButton?.VerticalAlignment = VerticalAlignment.Center;
        CloseButton?.Margin = new Thickness(2, 0);

        if (Props.Minimizable)
            ConfigureMinMaxButton();
        else
            RemoveMinMaxButton();

        UpdateResizeResetButtonVisibility();
    }

    /// <summary>
    ///     Seats a helpButton widget in the title panel, to the left of the close button, replacing any
    ///     helpButton widget already there.
    /// </summary>
    /// <param name="helpButton">The helpButton widget to seat. Never null.</param>
    /// <remarks>
    ///     Myra's child collection takes the same widget twice without complaint, costing the stack
    ///     panel a second slot - so a widget already seated is left alone, and any other occupant goes
    ///     first.
    /// </remarks>
    private void ConfigureHelpButton(HelpButton helpButton)
    {
        Debug.Assert(helpButton != null, "helpButton is null - this indicates an unguarded call");

        if (ReferenceEquals(_helpButton, helpButton))
            return;

        RemoveHelpButton();
        _helpButton = helpButton;

        int closeButtonIdx = TitlePanel.Widgets.IndexOf(CloseButton);
        if (closeButtonIdx < 0)
            TitlePanel.Widgets.Add(_helpButton);
        else
            TitlePanel.Widgets.Insert(closeButtonIdx, _helpButton);

        RefreshTitlePanelMetrics();
    }

    /// <summary>
    ///     Removes the help button from the title panel, if present, and dismisses the help modal it
    ///     may have open.
    /// </summary>
    private void RemoveHelpButton()
    {
        if (_helpButton == null)
            return;

        _helpButton.CloseModal();
        TitlePanel.Widgets.Remove(_helpButton);
        _helpButton = null;

        RefreshTitlePanelMetrics();
    }

    /// <summary>
    ///     Re-measures the panel and re-tests whether the title label fits. Needed on any content
    ///     change, not just text: the cached width is what decides the label's visibility.
    /// </summary>
    private void RefreshTitlePanelMetrics()
    {
        _titlePanelFullWidth = TitlePanel.Measure(_unboundedMeasure).X;
        UpdateTitleLabelVisibility();
    }

    /// <summary>
    ///     Updates the text and font of the minimize/maximize button based on the current state.
    /// </summary>
    private void UpdateMinMaxButtonLabel() => _minMaxButton?.SetIcon(MinMaxButtonText, MinMaxGlyphSize);

    /// <summary>
    ///     Event handler for the minimize/maximize button click.
    ///     Minimizes or maximizes the window
    /// </summary>
    /// <param name="_">Unused event sender.</param>
    /// <param name="_1">Unused event arguments.</param>
    private void OnMinMaxButtonClick(object? _, MyraEventArgs _1)
    {
        if (IsMinimized)
            Maximize();
        else
            Minimize();
    }

    /// <summary>
    ///     Event handler for the reset-window-size button click.
    ///     Resets the window's width/height which causes the window to size itself to fit its current content.
    /// </summary>
    /// <param name="_">Unused event sender.</param>
    /// <param name="_1">Unused event arguments.</param>
    private void OnResetSizeButtonClick(object? _, EventArgs _1)
    {
        Width = null;
        Height = null;

        // A reset while minimized lands on a window that is already auto-sized; without this,
        // Maximize would put the discarded size back.
        if (IsMinimized)
        {
            _restoreAutoWidth = true;
            _restoreAutoHeight = true;
        }

        _isManuallySized = false;
        UpdateResizeResetButtonVisibility();

        // Reset stored size, if one is defined
        Props?.InitialSizeStore?.Set(null);
    }

    /// <summary>
    ///     Initializes and adds the minimize/maximize button to the title panel.
    /// </summary>
    /// <param name="index">The position within the title panel's widget list at which to insert the button.</param>
    private void ConfigureMinMaxButton(int index = 0)
    {
        if (_minMaxButton != null)
            return;

        // Through the shared icon button, which seats the glyph from the font's own metrics. Both
        // states use the same button, so the toggle cannot shift the icon by a pixel on click.
        _minMaxButton = new IconButton(
            MinMaxButtonText,
            () => OnMinMaxButtonClick(this, MyraEventArgs.Empty),
            TazLang.Get("uicommons_minmaxwindow_tooltip"),
            glyphSize: MinMaxGlyphSize
        );

        TitlePanel.Widgets.Insert(index, _minMaxButton);
        TitlePanel.TouchDoubleClick += OnMinMaxButtonClick;
    }

    /// <summary>
    ///     Removes the minimize/maximize button from the title panel, if present.
    /// </summary>
    private void RemoveMinMaxButton()
    {
        if (_minMaxButton == null)
            return;

        TitlePanel.TouchDoubleClick -= OnMinMaxButtonClick;
        TitlePanel.Widgets.Remove(_minMaxButton);
        _minMaxButton = null;
    }

    /// <summary>
    ///     Shows the reset-window-size button only while the window carries a user-chosen size. An
    ///     auto-sized window has nothing to reset, so the button is left out of its title bar.
    /// </summary>
    private void UpdateResizeResetButtonVisibility()
    {
        if (Props.Resize.Enabled && _isManuallySized)
            ConfigureResizeResetButton();
        else
            RemoveResizeResetButton();
    }

    /// <summary>
    ///     Initializes and adds the reset-window-size button to the title panel.
    /// </summary>
    /// <param name="index">The position within the title panel's widget list at which to insert the button.</param>
    private void ConfigureResizeResetButton(int index = 1)
    {
        if (_resetSizeButton != null)
            return;

        _resetSizeButton = new IconButton(
            StyleConstantsDefaults.RESET_LABEL_ICON_TEXT,
            () => OnResetSizeButtonClick(this, EventArgs.Empty),
            TazLang.Get("uicommons_resetwindowsize_tooltip"),
            glyphSize: StyleConstantsDefaults.RESET_ICON_FONT_SIZE
        );

        TitlePanel.Widgets.Insert(index, _resetSizeButton);
        RefreshTitlePanelMetrics();
    }

    /// <summary>
    ///     Removes the reset-window-size button from the title panel, if present.
    /// </summary>
    private void RemoveResizeResetButton()
    {
        if (_resetSizeButton == null)
            return;

        TitlePanel.Widgets.Remove(_resetSizeButton);
        _resetSizeButton = null;
        RefreshTitlePanelMetrics();
    }

    /// <summary>
    ///     Wraps a widget with a <see cref="ScrollViewer" />.
    /// </summary>
    /// <param name="widget">The widget to wrap.</param>
    /// <returns>A new <see cref="ScrollViewer" /> containing the widget.</returns>
    private ScrollViewer WrapWithScrollViewer(Widget widget)
    {
        var scroller = new ScrollViewer
        {
            ShowHorizontalScrollBar = (Props.Resize.ScrollerMode & ScrollViewerMode.Horizontal) != 0,
            ShowVerticalScrollBar = (Props.Resize.ScrollerMode & ScrollViewerMode.Vertical) != 0
        };

        // We need a panel here to serve as a sort-of barrier between the scroller and the widget, otherwise we can get superposition.
        var panel = new Panel
        {
            // Note that if the scroll component's height/width changes post-construction, that won't be reflected. Might improve later.
            //Padding = new Thickness(scroller.VerticalScrollbarWidth(), scroller.HorizontalScrollbarHeight())
        };
        panel.Widgets.Add(widget);

        scroller.Content = panel;

        return scroller;
    }

    /// <summary>
    ///     Identifies which resize handle, if any, is currently under the mouse cursor.
    /// </summary>
    /// <returns>The <see cref="ResizeEdges" /> under the cursor, or null if none.</returns>
    private ResizeEdges? GetResizerUnderCursor()
    {
        if (!LocalMousePosition.HasValue)
            return null;

        Point mousePos = LocalMousePosition.Value;
        int radius = (int)Props.Resize.CornerTriggerRadiusPx;
        int radiusSq = radius * radius;

        foreach (ResizeEdges edges in GetEnabledResizeEdges())
            if (IsCursorOverResizer(mousePos, edges, radiusSq))
                return edges;

        return null;
    }

    /// <summary>
    ///     Determines if the cursor is over a specific set of resize edges.
    /// </summary>
    /// <param name="mousePos">Current mouse position.</param>
    /// <param name="edges">Edges to check against.</param>
    /// <param name="cornerTriggerRadiusSquared">Squared radius for corner trigger areas.</param>
    /// <returns>True if the cursor is over the specified resizer area.</returns>
    private bool IsCursorOverResizer(Point mousePos, ResizeEdges edges, int cornerTriggerRadiusSquared)
    {
        int width = Width ?? Bounds.Width;
        int height = Height ?? Bounds.Height;

        int left = Bounds.X;
        int top = Bounds.Y;
        int right = left + width;
        int bottom = top + height;

        bool hasLeft = (edges & ResizeEdges.Left) != 0;
        bool hasRight = (edges & ResizeEdges.Right) != 0;
        bool hasTop = (edges & ResizeEdges.Top) != 0;
        bool hasBottom = (edges & ResizeEdges.Bottom) != 0;

        // Corner handles: circular hit areas around the corner point.
        if (hasLeft && hasTop)
            return IsWithinRadius(mousePos, left, top, cornerTriggerRadiusSquared);

        if (hasRight && hasTop)
            return IsWithinRadius(mousePos, right, top, cornerTriggerRadiusSquared);

        if (hasLeft && hasBottom)
            return IsWithinRadius(mousePos, left, bottom, cornerTriggerRadiusSquared);

        if (hasRight && hasBottom)
            return IsWithinRadius(mousePos, right, bottom, cornerTriggerRadiusSquared);

        // Edge handles: strip along the edge, with thickness based on radius.
        if (hasLeft)
            return IsWithinVerticalEdge(mousePos, left, top, bottom, Props.Resize.EdgeTriggerBandWidthPx);

        if (hasRight)
            return IsWithinVerticalEdge(mousePos, right, top, bottom, Props.Resize.EdgeTriggerBandWidthPx);

        if (hasTop)
            return IsWithinHorizontalEdge(mousePos, top, left, right, Props.Resize.EdgeTriggerBandWidthPx);

        if (hasBottom)
            return IsWithinHorizontalEdge(mousePos, bottom, left, right, Props.Resize.EdgeTriggerBandWidthPx);

        return false;
    }

    /// <summary>
    ///     Checks if a point is within a given radius of another point.
    /// </summary>
    /// <param name="mousePos">Point to check.</param>
    /// <param name="x">Center X coordinate.</param>
    /// <param name="y">Center Y coordinate.</param>
    /// <param name="radiusSq">Squared radius.</param>
    /// <returns>True if the point is within the radius.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsWithinRadius(Point mousePos, int x, int y, int radiusSq)
    {
        int dx = mousePos.X - x;
        int dy = mousePos.Y - y;
        return dx * dx + dy * dy <= radiusSq;
    }

    /// <summary>
    ///     Checks if a point is within a vertical edge hit area.
    /// </summary>
    /// <param name="mousePos">Point to check.</param>
    /// <param name="edgeX">X coordinate of the edge.</param>
    /// <param name="top">Top Y coordinate of the edge.</param>
    /// <param name="bottom">Bottom Y coordinate of the edge.</param>
    /// <param name="edgeStripWidth">Thickness of the hit area.</param>
    /// <returns>True if the point is within the edge area.</returns>
    private static bool IsWithinVerticalEdge(Point mousePos, int edgeX, int top, int bottom, uint edgeStripWidth) =>
        mousePos.X >= edgeX - edgeStripWidth
        && mousePos.X <= edgeX + edgeStripWidth
        && mousePos.Y >= top - edgeStripWidth
        && mousePos.Y <= bottom + edgeStripWidth;

    /// <summary>
    ///     Checks if a point is within a horizontal edge hit area.
    /// </summary>
    /// <param name="mousePos">Point to check.</param>
    /// <param name="edgeY">Y coordinate of the edge.</param>
    /// <param name="left">Left X coordinate of the edge.</param>
    /// <param name="right">Right X coordinate of the edge.</param>
    /// <param name="edgeStripWidth">Thickness of the hit area.</param>
    /// <returns>True if the point is within the edge area.</returns>
    private static bool IsWithinHorizontalEdge(Point mousePos, int edgeY, int left, int right, uint edgeStripWidth) =>
        mousePos.Y >= edgeY - edgeStripWidth
        && mousePos.Y <= edgeY + edgeStripWidth
        && mousePos.X >= left - edgeStripWidth
        && mousePos.X <= right + edgeStripWidth;

    /// <summary>
    ///     Returns an enumerable of all enabled resize edge combinations.
    /// </summary>
    /// <returns>An enumeration of <see cref="ResizeEdges" />.</returns>
    private IEnumerable<ResizeEdges> GetEnabledResizeEdges()
    {
        ResizeEdges placements = Props.Resize.Placements;

        if ((placements & ResizeEdges.Left) != 0 && (placements & ResizeEdges.Top) != 0)
            yield return ResizeEdges.Left | ResizeEdges.Top;

        if ((placements & ResizeEdges.Right) != 0 && (placements & ResizeEdges.Top) != 0)
            yield return ResizeEdges.Right | ResizeEdges.Top;

        if ((placements & ResizeEdges.Left) != 0 && (placements & ResizeEdges.Bottom) != 0)
            yield return ResizeEdges.Left | ResizeEdges.Bottom;

        if ((placements & ResizeEdges.Right) != 0 && (placements & ResizeEdges.Bottom) != 0)
            yield return ResizeEdges.Right | ResizeEdges.Bottom;

        if ((placements & ResizeEdges.Left) != 0)
            yield return ResizeEdges.Left;

        if ((placements & ResizeEdges.Right) != 0)
            yield return ResizeEdges.Right;

        if ((placements & ResizeEdges.Top) != 0)
            yield return ResizeEdges.Top;

        if ((placements & ResizeEdges.Bottom) != 0)
            yield return ResizeEdges.Bottom;
    }

    /// <summary>
    ///     Called when the mouse hovers over a 'resize handle'.
    ///     Sets the cursor to the dragging (grabby hand) style
    /// </summary>
    private void OnHoverEnterOverDrag()
    {
        Client.Game.UO.GameCursor.ForceSetCursorVisualStyle(GameCursorVisualType.Dragging);
        _isOverridingCursorStyle = true;
    }

    /// <summary>
    ///     Updates the cursor style as it moves within the window based on whether it is over a resize handle.
    /// </summary>
    /// <param name="_">Unused event sender.</param>
    /// <param name="e">Unused mouse-moved event data.</param>
    private void OnMouseMovedWhileInWindow(object? _, MouseMovedEventArgs e)
    {
        // Resize is disabled when the window is minimized, so no need to even check the cursor position.
        if (!IsCurrentlyResizable)
            return;

        // A held item takes the cursor over, so it has to drop an existing override, not merely block a new one -
        // the pickup can happen via macro or script while the cursor already sits on a handle.
        bool wantsOverride = GetResizerUnderCursor() != null && !Client.Game.UO.GameCursor.ItemHold.Enabled;

        switch (wantsOverride)
        {
            case true when !_isOverridingCursorStyle:
                OnHoverEnterOverDrag();
                break;
            case false when _isOverridingCursorStyle:
                StopOverridingCursorStyle();
                break;
        }
    }

    /// <summary>
    ///     Processes window resizing as the mouse moves.
    /// </summary>
    /// <param name="_">Unused event sender.</param>
    /// <param name="e">Unused mouse-moved event data.</param>
    private void OnMouseMovedWhileResizing(object? _, MouseMovedEventArgs e)
    {
        if (!_activeResizeEdge.HasValue || !Mouse.LButtonPressed)
        {
            Mouse.Moved -= OnMouseMovedWhileResizing;
            return;
        }

        ResizeEdges edges = _activeResizeEdge.Value;
        Rectangle newBounds = CalculateNewBounds(edges);

        if (newBounds.X == Left &&
            newBounds.Y == Top &&
            newBounds.Width == (Width ?? Bounds.Width) &&
            newBounds.Height == (Height ?? Bounds.Height))
            return;

        Left = newBounds.X;
        Top = newBounds.Y;
        Width = newBounds.Width;
        Height = newBounds.Height;

        // The first size change ends auto-sizing, so the reset affordance appears from here on.
        if (!_isManuallySized)
        {
            _isManuallySized = true;
            UpdateResizeResetButtonVisibility();
        }

        UpdateTitleLabelVisibility();

        Props?.InitialSizeStore?.Set(new Point(newBounds.Width, newBounds.Height));
        Resized?.Invoke(this, new ResizeEventArgs { NewWidth = newBounds.Width, NewHeight = newBounds.Height });
    }

    /// <summary>
    ///     Shows or hides the title label based on whether it would overflow the space available
    ///     next to the close button at the window's current width.
    /// </summary>
    private void UpdateTitleLabelVisibility()
    {
        if (!Width.HasValue && Bounds.Width <= 0)
        {
            // If we've no size, fallback to displaying the title
            _titleLabel.Visible = true;
            return;
        }

        // Otherwise, we can allow the label text to span under the buttons at the panel's trailing edge,
        // but beyond that, it starts looking broken, so we hide it.
        int trailingButtonsWidth = TrailingEdgeWidth(CloseButton) + TrailingEdgeWidth(_helpButton);

        // Since the window may be resized to any size, we need to ensure the title label does not overflow;
        // Myra does not handle this gracefully, not even with ellipsis.
        _titleLabel.Visible = _titlePanelFullWidth - trailingButtonsWidth <= (Width ?? Bounds.Width);
    }

    /// <summary>
    ///     Width a title-bar widget occupies for <see cref="UpdateTitleLabelVisibility" />, less the
    ///     trailing gap the label may run into.
    /// </summary>
    /// <param name="widget">The widget to measure. Null or hidden ones measure zero.</param>
    /// <returns>The width, in pixels.</returns>
    private static int TrailingEdgeWidth(Widget? widget)
    {
        if (widget?.Visible != true)
            return 0;

        return Math.Max(0, widget.Measure(_unboundedMeasure).X - (widget.Margin.Right + widget.Padding.Right));
    }

    /// <summary>
    ///     Calculates the new window bounds based on mouse delta and active resize edges.
    /// </summary>
    /// <param name="resizeEdges">The edges currently being dragged.</param>
    /// <returns>The calculated <see cref="Rectangle" /> bounds.</returns>
    private Rectangle CalculateNewBounds(ResizeEdges resizeEdges)
    {
        Point delta = Mouse.Position - _resizeStartMouse;

        int newX = _resizeStartLeft;
        int newY = _resizeStartTop;
        int newWidth = _resizeStartWidth;
        int newHeight = _resizeStartHeight;

        if ((resizeEdges & ResizeEdges.Left) != 0)
        {
            newX = _resizeStartLeft + delta.X;
            newWidth = _resizeStartWidth - delta.X;
        }
        else if ((resizeEdges & ResizeEdges.Right) != 0)
            newWidth = _resizeStartWidth + delta.X;

        if ((resizeEdges & ResizeEdges.Top) != 0)
        {
            newY = _resizeStartTop + delta.Y;
            newHeight = _resizeStartHeight - delta.Y;
        }
        else if ((resizeEdges & ResizeEdges.Bottom) != 0)
            newHeight = _resizeStartHeight + delta.Y;

        newWidth = Math.Clamp(newWidth, Props.Resize.MinWidth, Props.Resize.MaxWidth);
        newHeight = Math.Clamp(newHeight, Props.Resize.MinHeight, Props.Resize.MaxHeight);

        if ((resizeEdges & ResizeEdges.Left) != 0)
            newX = _resizeStartLeft + (_resizeStartWidth - newWidth);

        if ((resizeEdges & ResizeEdges.Top) != 0)
            newY = _resizeStartTop + (_resizeStartHeight - newHeight);

        return new Rectangle(newX, newY, newWidth, newHeight);
    }

    /// <summary>
    ///     Handles left mouse button click state changes during a drag/resize operation.
    /// </summary>
    /// <param name="_">Unused event sender.</param>
    /// <param name="e">Event data indicating the new left-button press state.</param>
    private void LeftClickChangedHandler(object? _, MouseLeftButtonClickStateChangedEventArgs e)
    {
        if (!e.Current && _activeResizeEdge.HasValue)
            OnDragStop(null, EventArgs.Empty);
    }

    /// <summary>
    ///     Stops the current drag/resize operation.
    /// </summary>
    /// <param name="_">Unused event sender.</param>
    /// <param name="_1">Unused event arguments.</param>
    private void OnDragStop(object? _, EventArgs _1)
    {
        _activeResizeEdge = null;

        // Re-enable dragging after resize is done.
        if (DragDirection == DragDirection.None)
            DragDirection = _allowedDragDirections;

        Mouse.LeftButtonClickStateChanged -= LeftClickChangedHandler;
        Mouse.Moved -= OnMouseMovedWhileResizing;

        // For the uncommon case where the dragging stops outside the window boundaries
        if (_isOverridingCursorStyle && !_activeResizeEdge.HasValue)
            StopOverridingCursorStyle();
    }

    /// <summary>
    ///     Resets the cursor style to default and clears the override flag.
    /// </summary>
    private void StopOverridingCursorStyle()
    {
        if (!_isOverridingCursorStyle)
            return;

        Client.Game.UO.GameCursor.ForceSetCursorVisualStyle(null);
        _isOverridingCursorStyle = false;
    }

    /// <summary>
    ///     Reconfigures the window's UI components when a property on <see cref="Props" /> changes.
    /// </summary>
    /// <param name="sender">Unused event sender.</param>
    /// <param name="e">Event data identifying which property changed.</param>
    private void OnPropsChanged(object? sender, PropertyChangedEventArgs e) => Configure(e);

    #endregion
}
