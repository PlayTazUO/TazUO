#nullable enable
using System;
using System.Text;
using ClassicUO.Assets;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Managers.EnhancedMap;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Controls.ResizableComponents;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Myra.Graphics2D;
using Myra.Graphics2D.Brushes;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows;

/// <summary>
/// Displays the EnhancedMap room chat log and lets the player send messages to it.
/// </summary>
/// <remarks>
/// The manager mutates its chat log only on the game thread, so this window reads it directly.
/// New messages are picked up by polling <see cref="EnhancedMapManager.ChatRevision"/> from
/// <see cref="Update"/> rather than by an event, keeping the network thread out of UI state.
/// </remarks>
public sealed class EnhancedMapChatWindow : MyraControl
{
    private const int DEFAULT_WIDTH = 520;
    private const int DEFAULT_HEIGHT = 420;
    private const uint UPDATE_INTERVAL = 250;
    private const int ScrollEdgeTolerance = 4;
    private const int MaxInputLines = 5;

    private const string TimeFormat = "HH:mm";

    private readonly MyraInputBox _log;
    private readonly MyraInputBox _input;
    private readonly ScrollViewer _scrollViewer;
    private readonly MyraLabel _statusLabel;
    private readonly MyraButton _sendButton;

    private uint _lastUpdate;
    private long _lastRevision = -1;
    private string? _lastInputText;
    private int _lastInputWidth = -1;

    /// <summary>Opens the chat window, focusing an existing instance instead of stacking duplicates.</summary>
    public static void Show()
    {
        foreach (IGui gump in UIManager.Gumps)
        {
            if (gump is EnhancedMapChatWindow existing && !existing.IsDisposed && !existing.IsClosing)
            {
                existing.BringOnTop();
                existing._input.SetKeyboardFocus();
                return;
            }
        }

        var window = new EnhancedMapChatWindow();
        UIManager.Add(window);
        window.BringOnTop();
        UIManager.KeyboardFocusControl = window;
        window._input.SetKeyboardFocus();
    }

    /// <summary>Builds the window. Use <see cref="Show"/> so an existing instance is reused.</summary>
    public EnhancedMapChatWindow() : base(TazLang.Get("enhancedmap_chat_title", "EnhancedMap Chat"))
    {
        // Only the log scrolls; the window itself never scrolls, so the input stays pinned.
        _rootWindow.Props.Resize.ScrollerMode = ScrollViewerMode.None;
        _rootWindow.Props.Resize.MinWidth = 320;
        _rootWindow.Props.Resize.MinHeight = 240;
        _rootWindow.Width = DEFAULT_WIDTH;
        _rootWindow.Height = DEFAULT_HEIGHT;
        CanBeSaved = true;

        SpriteFontBase monoFont = TrueTypeLoader.Instance.GetFont(EmbeddedFontNames.ROBOTO_MONO, 16);

        _log = new MyraInputBox
        {
            Text = string.Empty,
            Multiline = true,
            Readonly = true,
            Font = monoFont,
            Background = new SolidBrush(new Color(0, 0, 0, 75)),
            VerticalAlignment = VerticalAlignment.Stretch
        };

        _scrollViewer = new ScrollViewer
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Content = _log
        };

        _statusLabel = new MyraLabel(string.Empty, MyraLabel.TextStyle.P);

        var header = new HorizontalStackPanel { Spacing = MyraStyle.STANDARD_SPACING };
        header.Widgets.Add(_statusLabel);
        header.Widgets.Add(new MyraButton(TazLang.Get("enhancedmap_chat_clear", "Clear"), Clear));

        // Wrap renders long text across lines; Multiline stays false so Enter sends instead of
        // inserting a newline. UpdateInputLayout sizes the box to the wrapped line count.
        _input = new MyraInputBox
        {
            HintText = TazLang.Get("enhancedmap_chat_hint", "Type a message and press Enter"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Wrap = true
        };
        _input.KeyDown += (_, e) =>
        {
            if (e.Data == Keys.Enter)
                Send();
        };

        _sendButton = new MyraButton(TazLang.Get("enhancedmap_chat_send", "Send"), Send);

        var inputRow = new MyraGrid();
        inputRow.AddColumn(new Proportion(ProportionType.Fill));
        inputRow.AddColumn();
        inputRow.AddRow();
        inputRow.AddWidget(_input, 0, 0);
        inputRow.AddWidget(_sendButton, 0, 1);

        // Grid rather than a stack panel so the log takes exactly the space the fixed rows leave,
        // no matter how the window is resized. A stack panel would size the log to its content and
        // push the input row out of the window.
        var layout = new MyraGrid
        {
            Padding = new Thickness(4),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        layout.AddColumn(new Proportion(ProportionType.Fill));
        layout.AddRow();                                    // Status and clear
        layout.AddRow(new Proportion(ProportionType.Fill)); // Chat log
        layout.AddRow();                                    // Input and send

        layout.AddWidget(header, 0, 0);
        layout.AddWidget(_scrollViewer, 1, 0);
        layout.AddWidget(inputRow, 2, 0);

        SetRootContent(layout);
        CenterInViewPort();

        RenderLog();
        UpdateStatus();
    }

    public override void Update()
    {
        base.Update();

        if (IsDisposed)
            return;

        UpdateInputLayout();

        if (Time.Ticks - _lastUpdate < UPDATE_INTERVAL)
            return;

        _lastUpdate = Time.Ticks;

        UpdateStatus();

        if (EnhancedMapManager.Instance.ChatRevision == _lastRevision)
            return;

        // Leave the log alone while the reader is scrolled up: rewriting it can drop the oldest
        // message out from under their view. The next render happens once they return to the bottom.
        if (!IsAtBottom())
            return;

        RenderLog();
        ScrollToBottom();
    }

    private void Send()
    {
        if (IsDisposed || _disposeRequested)
            return;

        string text = _input.Text;

        if (string.IsNullOrWhiteSpace(text))
            return;

        // Keep the draft when the frame could not be written, so Enter retries it.
        if (!EnhancedMapManager.Instance.SendChat(text))
            return;

        _input.Text = string.Empty;
        UpdateInputLayout();

        RenderLog();
        ScrollToBottom();
    }

    private void Clear()
    {
        EnhancedMapManager.Instance.ClearChat();
        RenderLog();
    }

    /// <summary>
    /// Resizes the input to its wrapped line count, capped at <see cref="MaxInputLines"/>.
    /// </summary>
    /// <remarks>
    /// A Grid measures fill columns with the grid's full width, not the width left beside the Send
    /// button, so the box cannot rely on its own wrapped measurement; it has to size against its
    /// arranged width. Past the cap the text box scrolls vertically on its own.
    /// </remarks>
    private void UpdateInputLayout()
    {
        int width = _input.Bounds.Width;
        string text = _input.Text ?? string.Empty;

        if (width <= 0 ||
            (width == _lastInputWidth && ReferenceEquals(text, _lastInputText)))
            return;

        _lastInputWidth = width;
        _lastInputText = text;

        // Clear the fixed height so Measure reports the new wrapped content height.
        _input.Height = null;
        int measured = _input.Measure(new Point(width, int.MaxValue)).Y;
        int maxHeight = _input.Font.LineHeight * MaxInputLines + _input.MBPHeight;
        _input.Height = Math.Min(measured, maxHeight);
    }

    private void UpdateStatus()
    {
        bool connected = EnhancedMapManager.Instance.CanSendChat;

        _statusLabel.Text = connected
            ? TazLang.Get("enhancedmap_chat_status_connected", "Connected")
            : TazLang.Get("enhancedmap_chat_status_disconnected", "Not connected");

        _sendButton.Enabled = connected;
    }

    private void RenderLog()
    {
        var builder = new StringBuilder();

        foreach (EnhancedMapChatMessage entry in EnhancedMapManager.Instance.ChatMessages)
        {
            builder
                .Append('[').Append(entry.Time.ToString(TimeFormat)).Append("] ")
                .Append(entry.Name).Append(": ")
                .AppendLine(entry.Message);
        }

        _log.Text = builder.Length == 0
            ? TazLang.Get("enhancedmap_chat_empty", "No messages yet.")
            : builder.ToString();

        _lastRevision = EnhancedMapManager.Instance.ChatRevision;
    }

    private bool IsAtBottom()
    {
        int max = _scrollViewer.ScrollMaximum.Y;
        return max <= 0 || _scrollViewer.ScrollPosition.Y >= max - ScrollEdgeTolerance;
    }

    private void ScrollToBottom()
    {
        // Ensure ScrollMaximum reflects the freshly rendered content before snapping.
        _scrollViewer.UpdateArrange();
        _scrollViewer.ScrollPosition = new Point(_scrollViewer.ScrollPosition.X, _scrollViewer.ScrollMaximum.Y);
    }
}
