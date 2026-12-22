// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Input;
using ClassicUO.Assets;
using ClassicUO.Network;
using ClassicUO.Renderer;
using ClassicUO.Utility;
using ClassicUO.Configuration;

namespace ClassicUO.Game.UI.Gumps
{
    public class BulletinBoardGump : Gump, IBulletinBoardView
    {
        private const int BUTTON_SWITCH_VIEW = 1000;

        private readonly DataBox _databox;

        public BulletinBoardSession Session { get; }

        public BulletinBoardGump(World world, uint serial, int x, int y, string name)
            : this(world, new BulletinBoardSession(serial, name), x, y)
        {
        }

        internal BulletinBoardGump(World world, BulletinBoardSession session, int x, int y)
            : base(world, session.Serial, 0)
        {
            Session = session;
            X = x;
            Y = y;
            CanMove = true;
            CanCloseWithRightClick = true;

            var background = new GumpPic(0, 0, 0x087A, 0);
            Add(background);

            var label = new Label
            (
                Session.Name,
                true,
                1,
                170,
                1,
                align: TEXT_ALIGN_TYPE.TS_CENTER
            )
            {
                X = 159,
                Y = 36
            };

            Add(label);

            var viewButton = new NiceButton(
                background.Width - 88,
                36,
                80,
                18,
                ButtonAction.Activate,
                TazLang.Get("bulletin_board_use_modern_ui")
            )
            {
                ButtonParameter = BUTTON_SWITCH_VIEW,
                IsSelectable = false,
                DisplayBorder = true
            };
            viewButton.SetTooltip(TazLang.Get("bulletin_board_switch_to_modern_tooltip"));
            Add(viewButton);

            var hitbox = new HitBox(15, 170, 80, 80)
            {
                Alpha = 0f
            };

            hitbox.MouseUp += (sender, e) =>
            {
                ShowMessage
                (
                    new BulletinBoardSession.Message
                    {
                        Poster = World.Player.Name,
                        DateTime = TazLang.Get("date_time"),
                        Kind = BulletinBoardSession.MessageKind.Compose
                    },
                    400,
                    335
                );
            };

            Add(hitbox);

            var area = new ScrollArea
            (
                127,
                159,
                241,
                BulletinBoardObject.ITEM_HEIGHT * 9,
                false
            );

            Add(area);

            _databox = new DataBox(0, 0, 1, 1);
            _databox.WantUpdateSize = true;

            area.Add(_databox);

            foreach (BulletinBoardSession.Entry entry in Session.Entries)
                _databox.Add(new BulletinBoardObject(entry.Serial, entry.Summary));

            _databox.WantUpdateSize = true;
            _databox.ReArrangeChildren();

            // TODO: buuttons
        }

        public override void OnButtonClick(int buttonID)
        {
            if (buttonID == BUTTON_SWITCH_VIEW)
            {
                SwitchToModernView();
                return;
            }

            base.OnButtonClick(buttonID);
        }

        public void RemoveBulletinObject(uint serial)
        {
            Session.RemoveEntry(serial);

            foreach (IGui child in _databox.Children)
            {
                if (child.LocalSerial == serial)
                {
                    child.Dispose();
                    _databox.WantUpdateSize = true;
                    _databox.ReArrangeChildren();

                    return;
                }
            }
        }


        public void AddBulletinObject(uint serial, string msg)
        {
            Session.AddRawEntry(serial, msg);
            AddEntryControl(serial, msg);
        }

        public void AddBulletinObject(uint serial, string poster, string subject, string dateTime)
        {
            Session.AddEntry(serial, poster, subject, dateTime);
            AddEntryControl(serial, $"{poster} - {subject} - {dateTime}");
        }

        public void ShowMessage(BulletinBoardSession.Message message)
        {
            ShowMessage(message, 40, 40);
        }

        private void ShowMessage(BulletinBoardSession.Message message, int x, int y)
        {
            UIManager.Add
            (
                new BulletinBoardItem
                (
                    World,
                    LocalSerial,
                    message.MessageSerial,
                    message.Poster,
                    message.Subject,
                    message.DateTime,
                    message.Body,
                    (byte)message.Kind
                ) { X = x, Y = y }
            );
        }

        private void AddEntryControl(uint serial, string msg)
        {
            foreach (IGui c in _databox.Children)
            {
                if (c.LocalSerial == serial)
                {
                    c.Dispose();

                    break;
                }
            }

            var obj = new BulletinBoardObject(serial, msg);
            _databox.Add(obj);

            _databox.WantUpdateSize = true;
            _databox.ReArrangeChildren();
        }

        private void SwitchToModernView()
        {
            BulletinBoardSession session = Session;
            int x = X;
            int y = Y;

            Dispose();

            if (ProfileManager.ServerSettings is { } settings)
                settings.UseModernBulletinBoard = true;

            UIManager.Add(new BulletinBoardWindow(World, session, x, y));
        }
    }

    public class BulletinBoardItem : Gump
    {
        private readonly ExpandableScroll _articleContainer;
        private readonly Button _buttonPost;
        private readonly Button _buttonRemove;
        private readonly Button _buttonReply;
        private readonly DataBox _databox;
        private readonly string _datatime;
        private readonly uint _msgSerial;
        private readonly StbTextBox _subjectTextbox;
        private readonly StbTextBox _textBox;

        public uint MessageSerial => _msgSerial;

        public BulletinBoardItem
        (
            World world,
            uint serial,
            uint msgSerial,
            string poster,
            string subject,
            string datatime,
            string data,
            byte variant
        ) : base(world, serial, 0)
        {
            _msgSerial = msgSerial;
            AcceptKeyboardInput = true;
            CanMove = true;
            CanCloseWithRightClick = true;
            _datatime = datatime;

            _articleContainer = new ExpandableScroll(0, 0, 408, 0x0820)
            {
                TitleGumpID = 0x0820,
                AcceptMouseInput = true
            };

            Add(_articleContainer);

            var area = new ScrollArea
            (
                0,
                120,
                272,
                224,
                false
            );

            Add(area);

            _databox = new DataBox(0, 0, 1, 1);
            area.Add(_databox);

            bool useUnicode = Client.Game.UO.Version >= ClientVersion.CV_305D;
            byte unicodeFontIndex = 1;
            int unicodeFontHeightOffset = 0;

            ushort textColor = 0x0386;

            if (useUnicode)
            {
                unicodeFontHeightOffset = -6;
                textColor = 0;
            }

            var text = new Label(TazLang.Get("author"), useUnicode, textColor, font: useUnicode ? unicodeFontIndex : (byte) 6)
            {
                X = 30,
                Y = 40
            };

            Add(text);

            text = new Label(poster, useUnicode, textColor, font: useUnicode ? unicodeFontIndex : (byte) 9)
            {
                X = 30 + text.Width,
                Y = 46 + unicodeFontHeightOffset
            };

            Add(text);


            text = new Label(TazLang.Get("date"), useUnicode, textColor, font: useUnicode ? unicodeFontIndex : (byte) 6)
            {
                X = 30,
                Y = 58
            };

            Add(text);

            text = new Label(datatime, useUnicode, textColor, font: useUnicode ? unicodeFontIndex : (byte) 9)
            {
                X = 32 + text.Width,
                Y = 64 + unicodeFontHeightOffset
            };

            Add(text);

            text = new Label(TazLang.Get("title"), useUnicode, textColor, font: useUnicode ? unicodeFontIndex : (byte) 6)
            {
                X = 30,
                Y = 77
            };

            Add(text);

            ushort subjectColor = textColor;

            if (variant == 0)
            {
                subjectColor = 0x0008;
            }

            Add
            (
                _subjectTextbox = new StbTextBox(useUnicode ? unicodeFontIndex : (byte) 9, maxWidth: 150, isunicode: useUnicode, hue: subjectColor)
                {
                    X = 30 + text.Width,
                    Y = 83 + unicodeFontHeightOffset,
                    Width = 150,
                    IsEditable = variant == 0
                }
            );

            _subjectTextbox.SetText(subject);

            Add
            (
                new GumpPicTiled
                (
                    30,
                    106,
                    235,
                    4,
                    0x0835
                )
            );

            _databox.Add
            (
                _textBox = new StbTextBox
                (
                    useUnicode ? unicodeFontIndex : (byte) 9,
                    -1,
                    220,
                    hue: textColor,
                    isunicode: useUnicode
                )
                {
                    X = 40,
                    Y = 0,
                    Width = 220,
                    Height = 300,
                    IsEditable = variant == 0,
                    Multiline = true
                }
            );

            _textBox.SetText(data);
            _textBox.TextChanged += _textBox_TextChanged;

            switch (variant)
            {
                case 0:
                    Add(new GumpPic(97, 12, 0x0883, 0));

                    Add
                    (
                        _buttonPost = new Button((int) ButtonType.Post, 0x0886, 0x0886)
                        {
                            X = 37,
                            Y = Height - 50,
                            ButtonAction = ButtonAction.Activate,
                            ContainsByBounds = true
                        }
                    );

                    break;

                case 1:

                    Add
                    (
                        _buttonReply = new Button((int) ButtonType.Reply, 0x0884, 0x0884)
                        {
                            X = 37,
                            Y = Height - 50,
                            ButtonAction = ButtonAction.Activate,
                            ContainsByBounds = true
                        }
                    );

                    break;

                case 2:

                    Add
                    (
                        _buttonRemove = new Button((int) ButtonType.Remove, 0x0885, 0x0885) //DISABLED
                        {
                            X = 235,
                            Y = Height - 50,
                            ButtonAction = ButtonAction.Activate,
                            ContainsByBounds = true
                        }
                    );

                    break;
            }

            _databox.WantUpdateSize = true;
            _databox.ReArrangeChildren();
        }

        private void _textBox_TextChanged(object sender, EventArgs e)
        {
            _textBox.Height = Math.Max
            (
                Client.Game.UO.FileManager.Fonts.GetHeightUnicode
                (
                    1,
                    _textBox.Text,
                    220,
                    TEXT_ALIGN_TYPE.TS_LEFT,
                    0x0
                ) + 5,
                20
            );

            foreach (Control c in _databox.Children)
            {
                if (c is BulletinBoardItem)
                {
                    c.OnPageChanged();
                }
            }
        }

        public override void Update()
        {
            if (_buttonPost != null)
            {
                _buttonPost.Y = Height - 50;
            }

            if (_buttonReply != null)
            {
                _buttonReply.Y = Height - 50;
            }

            if (_buttonRemove != null)
            {
                _buttonRemove.Y = Height - 50;
            }

            //if (!_textBox.IsDisposed && _textBox.IsChanged)
            //{
            //    _textBox.Height = System.Math.Max(Client.Game.UO.FileManager.Fonts.GetHeightUnicode(1, _textBox.TxEntry.Text, 220, TEXT_ALIGN_TYPE.TS_LEFT, 0x0) + 20, 40);

            //    foreach (Control c in _scrollArea.Children)
            //    {
            //        if (c is ScrollAreaItem)
            //            c.OnPageChanged();
            //    }
            //}

            base.Update();
        }


        public override void OnButtonClick(int buttonID)
        {
            // necessary to avoid closing
            if (_subjectTextbox == null)
            {
                return;
            }

            switch ((ButtonType) buttonID)
            {
                case ButtonType.Post:
                    AsyncNetClient.Socket.Send_BulletinBoardPostMessage(LocalSerial, _msgSerial, _subjectTextbox.Text, _textBox.Text);

                    Dispose();

                    break;

                case ButtonType.Reply:
                    UIManager.Add
                    (
                        new BulletinBoardItem
                        (
                            World,
                            LocalSerial,
                            _msgSerial,
                            World.Player.Name,
                            TazLang.Get("re") + _subjectTextbox.Text,
                            _datatime,
                            string.Empty,
                            0
                        ) { X = 400, Y = 335 }
                    );

                    Dispose();

                    break;

                case ButtonType.Remove:
                    AsyncNetClient.Socket.Send_BulletinBoardRemoveMessage(LocalSerial, _msgSerial);
                    Dispose();

                    break;
            }
        }

        public override void OnPageChanged()
        {
            Height = _articleContainer.SpecialHeight;
            _databox.Parent.Height = _databox.Height = _articleContainer.SpecialHeight - 184;

            foreach (Control c in _databox.Children)
            {
                if (c is BulletinBoardItem)
                {
                    c.OnPageChanged();
                }
            }
        }

        //public override void OnKeyboardReturn(int textID, string text)
        //{
        //    if ((MultiLineBox.PasteRetnCmdID & textID) != 0 && !string.IsNullOrEmpty(text))
        //        _textBox.TxEntry.InsertString(text.Replace("\r", string.Empty));
        //}


        private enum ButtonType
        {
            Post,
            Remove,
            Reply
        }
    }

    public class BulletinBoardObject : Control
    {
        public const int ITEM_HEIGHT = 18;

        public BulletinBoardObject(uint serial, string text)
        {
            LocalSerial = serial; //board
            CanMove = true;
            Width = 230;
            Height = ITEM_HEIGHT;

            Add(new GumpPic(0, 0, 0x1523, 0));

            if (Client.Game.UO.Version >= ClientVersion.CV_305D)
            {
                Add
                (
                    new Label
                    (
                        text,
                        true,
                        0,
                        Width - 23,
                        1,
                        FontStyle.Fixed
                    )
                    {
                        X = 23, Y = 1
                    }
                );
            }
            else
            {
                Add
                (
                    new Label
                    (
                        text,
                        false,
                        0x0386,
                        Width - 23,
                        9,
                        FontStyle.Fixed
                    )
                    {
                        X = 23,
                        Y = 1
                    }
                );
            }

            WantUpdateSize = false;
        }


        public override bool OnMouseDoubleClick(int x, int y, MouseButtonType button)
        {
            if (button != MouseButtonType.Left)
            {
                return false;
            }

            IGui root = RootParent;

            if (root != null)
            {
                AsyncNetClient.Socket.Send_BulletinBoardRequestMessage(root.LocalSerial, LocalSerial);
            }

            return true;
        }
    }
}
