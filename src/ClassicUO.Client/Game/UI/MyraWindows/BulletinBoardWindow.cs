#nullable enable

using System;
using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.Network;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows;

/// <summary>
/// Scroll-based alternative to <see cref="BulletinBoardGump"/>.
/// </summary>
/// <remarks>
/// Shares its <see cref="BulletinBoardSession"/> with the classic gump; switching views carries
/// the loaded summaries across without asking the server for them again.
/// </remarks>
public sealed class BulletinBoardWindow : MyraControl, IBulletinBoardView
{
    #region Constants

    private const int LIST_MIN_HEIGHT = 200;
    private const int LIST_MAX_HEIGHT = 420;
    private const int CONTENT_MIN_WIDTH = 360;
    private const int MESSAGE_WINDOW_OFFSET = 30;

    #endregion

    #region Private Members

    private readonly World _world;
    private readonly VerticalStackPanel _entriesPanel = new() { Spacing = MyraStyle.STANDARD_SPACING };
    private ScrollViewer _entriesScroller = null!;

    #endregion

    #region Accessors

    /// <inheritdoc />
    public BulletinBoardSession Session { get; }

    #endregion

    #region Ctor

    /// <summary>Builds the modern board view over a shared session.</summary>
    /// <param name="world">The active world.</param>
    /// <param name="session">Board state shared with the classic gump.</param>
    /// <param name="x">Window left position.</param>
    /// <param name="y">Window top position.</param>
    internal BulletinBoardWindow(World world, BulletinBoardSession session, int x, int y)
        : base(string.IsNullOrWhiteSpace(session.Name) ? TazLang.Get("bulletin_board_title") : session.Name)
    {
        _world = world;
        Session = session;
        LocalSerial = session.Serial;

        Build();
        RefreshEntries();
        SetPosition(x, y);
    }

    #endregion

    #region Public Methods

    /// <inheritdoc />
    public void AddBulletinObject(uint serial, string poster, string subject, string dateTime)
    {
        Session.AddEntry(serial, poster, subject, dateTime);
        RefreshEntries();
    }

    /// <inheritdoc />
    public void RemoveBulletinObject(uint serial)
    {
        if (!Session.RemoveEntry(serial))
            return;

        RefreshEntries();
    }

    /// <inheritdoc />
    public void ShowMessage(BulletinBoardSession.Message message)
    {
        OpenMessageWindow(message);
    }

    #endregion

    #region Layout

    private void Build()
    {
        var root = new VerticalStackPanel
        {
            Spacing = MyraStyle.STANDARD_SPACING,
            Padding = new Thickness(6)
        };

        var toolbar = new HorizontalStackPanel
        {
            Spacing = MyraStyle.STANDARD_SPACING,
            VerticalAlignment = VerticalAlignment.Center
        };
        toolbar.Widgets.Add(new MyraButton(TazLang.Get("bulletin_board_new_post"), ComposeNewPost));
        toolbar.Widgets.Add(
            new MyraButton(TazLang.Get("bulletin_board_use_classic_ui"), SwitchToClassicView)
            {
                Tooltip = TazLang.Get("bulletin_board_switch_to_classic_tooltip")
            }
        );

        _entriesScroller = new ScrollViewer
        {
            MinWidth = CONTENT_MIN_WIDTH,
            MinHeight = LIST_MIN_HEIGHT,
            MaxHeight = LIST_MAX_HEIGHT,
            ShowHorizontalScrollBar = false,
            ShowVerticalScrollBar = true,
            Content = _entriesPanel
        };

        root.Widgets.Add(toolbar);
        root.Widgets.Add(_entriesScroller);

        SetRootContent(root);

        _rootWindow.Props.Resize.MinWidth = CONTENT_MIN_WIDTH;
        _rootWindow.Props.Resize.MinHeight = LIST_MIN_HEIGHT;
    }

    private void RefreshEntries()
    {
        _entriesPanel.Widgets.Clear();

        if (Session.Entries.Count == 0)
        {
            _entriesPanel.Widgets.Add(
                new MyraLabel(TazLang.Get("bulletin_board_no_messages"), MyraLabel.TextStyle.P)
            );
            return;
        }

        foreach (BulletinBoardSession.Entry entry in Session.Entries)
        {
            uint messageSerial = entry.Serial;
            _entriesPanel.Widgets.Add(
                new MyraButton(entry.Summary, () => RequestMessage(messageSerial))
                {
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Tooltip = TazLang.Get("bulletin_board_open_message_tooltip")
                }
            );
        }
    }

    #endregion

    #region Private Methods

    private void RequestMessage(uint messageSerial)
    {
        AsyncNetClient.Socket.Send_BulletinBoardRequestMessage(Session.Serial, messageSerial);
    }

    private void ComposeNewPost()
    {
        OpenMessageWindow(
            new BulletinBoardSession.Message
            {
                Poster = _world.Player?.Name ?? string.Empty,
                DateTime = TazLang.Get("date_time"),
                Kind = BulletinBoardSession.MessageKind.Compose
            }
        );
    }

    private void OpenMessageWindow(BulletinBoardSession.Message message)
    {
        var window = new BulletinBoardMessageWindow(_world, Session.Serial, message);
        window.SetPosition(X + MESSAGE_WINDOW_OFFSET, Y + MESSAGE_WINDOW_OFFSET);
        window.SetInScreen();
        UIManager.Add(window);
    }

    private void SwitchToClassicView()
    {
        BulletinBoardSession session = Session;
        int x = X;
        int y = Y;

        Dispose();

        if (ProfileManager.ServerSettings is { } settings)
            settings.UseModernBulletinBoard = false;

        UIManager.Add(new BulletinBoardGump(_world, session, x, y));
    }

    #endregion
}
