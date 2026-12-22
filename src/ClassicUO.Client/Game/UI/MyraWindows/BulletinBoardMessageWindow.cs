#nullable enable

using ClassicUO.Configuration;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.Network;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows;

/// <summary>Reads or composes a single bulletin board message.</summary>
public sealed class BulletinBoardMessageWindow : MyraControl
{
    #region Constants

    private const int CONTENT_WIDTH = 420;
    private const int BODY_HEIGHT = 260;
    private const int REPLY_WINDOW_OFFSET = 24;

    #endregion

    #region Private Members

    private readonly World _world;
    private readonly uint _boardSerial;
    private readonly BulletinBoardSession.Message _message;
    private readonly MyraInputBox _bodyInput;
    private MyraInputBox? _subjectInput;

    #endregion

    #region Accessors

    /// <summary>Serial of the message being shown, or the parent message for a reply/compose.</summary>
    public uint MessageSerial => _message.MessageSerial;

    #endregion

    #region Ctor

    /// <summary>Builds a message window.</summary>
    /// <param name="world">The active world.</param>
    /// <param name="boardSerial">Serial of the bulletin board item.</param>
    /// <param name="message">Message contents and which actions the window offers.</param>
    internal BulletinBoardMessageWindow(World world, uint boardSerial, BulletinBoardSession.Message message)
        : base(GetTitle(message))
    {
        _world = world;
        _boardSerial = boardSerial;
        _message = message;
        LocalSerial = boardSerial;

        _bodyInput = new MyraInputBox
        {
            Text = message.Body,
            Multiline = true,
            Readonly = message.Kind != BulletinBoardSession.MessageKind.Compose,
            Width = CONTENT_WIDTH,
            Height = BODY_HEIGHT,
            VerticalAlignment = VerticalAlignment.Top
        };

        Build();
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

        var meta = new HorizontalStackPanel { Spacing = 12 };
        meta.Widgets.Add(new MyraLabel($"{TazLang.Get("author")} {_message.Poster}", MyraLabel.TextStyle.P));
        meta.Widgets.Add(new MyraLabel($"{TazLang.Get("date")} {_message.DateTime}", MyraLabel.TextStyle.P));
        root.Widgets.Add(meta);

        if (_message.Kind == BulletinBoardSession.MessageKind.Compose)
        {
            root.Widgets.Add(new MyraLabel(TazLang.Get("title"), MyraLabel.TextStyle.P));
            _subjectInput = new MyraInputBox { Text = _message.Subject, Width = CONTENT_WIDTH };
            root.Widgets.Add(_subjectInput);
        }
        else
        {
            root.Widgets.Add(new MyraLabel(_message.Subject, MyraLabel.TextStyle.H4));
        }

        root.Widgets.Add(_bodyInput);
        root.Widgets.Add(BuildButtons());

        SetRootContent(root);
    }

    private HorizontalStackPanel BuildButtons()
    {
        var buttons = new HorizontalStackPanel
        {
            Spacing = MyraStyle.STANDARD_SPACING,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        switch (_message.Kind)
        {
            case BulletinBoardSession.MessageKind.Compose:
                buttons.Widgets.Add(new MyraButton(TazLang.Get("bulletin_board_post"), Post));
                break;

            case BulletinBoardSession.MessageKind.Incoming:
                buttons.Widgets.Add(new MyraButton(TazLang.Get("bulletin_board_reply"), Reply));
                break;

            case BulletinBoardSession.MessageKind.Own:
                buttons.Widgets.Add(new DangerButton(TazLang.Get("remove"), Remove));
                break;
        }

        return buttons;
    }

    #endregion

    #region Private Methods

    private static string GetTitle(BulletinBoardSession.Message message)
    {
        return message.Kind switch
        {
            BulletinBoardSession.MessageKind.Compose =>
                TazLang.Get(message.MessageSerial == 0 ? "bulletin_board_new_post" : "bulletin_board_reply"),
            _ => TazLang.Get("bulletin_board_message_title")
        };
    }

    private void Post()
    {
        string subject = _subjectInput?.Text ?? string.Empty;
        AsyncNetClient.Socket.Send_BulletinBoardPostMessage(
            _boardSerial,
            _message.MessageSerial,
            subject,
            _bodyInput.Text
        );
        Dispose();
    }

    private void Reply()
    {
        var reply = new BulletinBoardMessageWindow(
            _world,
            _boardSerial,
            new BulletinBoardSession.Message
            {
                MessageSerial = _message.MessageSerial,
                Poster = _world.Player?.Name ?? string.Empty,
                Subject = TazLang.Get("re") + _message.Subject,
                DateTime = _message.DateTime,
                Kind = BulletinBoardSession.MessageKind.Compose
            }
        );
        reply.SetPosition(X + REPLY_WINDOW_OFFSET, Y + REPLY_WINDOW_OFFSET);
        reply.SetInScreen();
        UIManager.Add(reply);
        Dispose();
    }

    private void Remove()
    {
        AsyncNetClient.Socket.Send_BulletinBoardRemoveMessage(_boardSerial, _message.MessageSerial);
        Dispose();
    }

    #endregion
}
