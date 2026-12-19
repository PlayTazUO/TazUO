// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Input;
using ClassicUO.Assets;
using ClassicUO.Network;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using SDL3;
using System.Diagnostics;

namespace ClassicUO.Game.UI.Gumps
{
    public class StandardSkillsGump : ScalableGump
    {
        private const int _diffY = 22;

        /// <summary>Scale a design-space value into this gump's scaled (logical) space.</summary>
        private int S(int v) => ScaleHelper.Scaled(v, GumpScale);

        /// <summary>Exposes the gump scale to the nested skill/group controls.</summary>
        internal double UIScale => GumpScale;

        private readonly ScrollArea _area;
        private readonly GumpPic _bottomComment;
        private readonly GumpPic _bottomLine;
        private readonly DataBox _container;
        private readonly GumpPic _gumpPic;
        private readonly HitBox _hitBox;
        private bool _isMinimized;
        private readonly Button _newGroupButton;
        private readonly ExpandableScroll _scrollArea;

        private readonly List<SkillsGroupControl> _skillsControl = new List<SkillsGroupControl>();
        private readonly Label _skillsLabelSum;
        private readonly NiceButton _resetGroups;

        private static int last_x = 100, last_y = 100;

        public StandardSkillsGump(World world) : base(world, 0, 0)
        {
            AcceptMouseInput = false;
            CanMove = true;
            CanCloseWithRightClick = true;

            GumpScale = ProfileManager.CurrentProfile?.SkillsGumpScale ?? 1.0;
            // Built directly in scaled space (it reads the self-scaled ExpandableScroll's dimensions and
            // scales the composite skill/group controls itself), so the base Add() must not scale again.
            AutoScaleChildren = false;

            Height = S(200 + _diffY);

            Add(_gumpPic = new GumpPic(S(160), 0, 0x82D, 0));
            _gumpPic.ApplyScale(GumpScale, scalePosition: false);
            _gumpPic.MouseDoubleClick += _picBase_MouseDoubleClick;

            // SpecialHeight stays in design space; ExpandableScroll scales its own graphics internally.
            _scrollArea = new ExpandableScroll(0, S(_diffY), 200 + _diffY, 0x1F40, true, GumpScale)
            {
                TitleGumpID = 0x0834,
                AcceptMouseInput = true
            };

            _scrollArea.SizeChanged += OnScrollSizeChanged;

            Add(_scrollArea);

            GumpPic topLine = new GumpPic(S(50), S(35 + _diffY), 0x082B, 0);
            topLine.ApplyScale(GumpScale, scalePosition: false);
            Add(topLine);

            Add(_bottomLine = new GumpPic(S(50), Height - S(98), 0x082B, 0));
            _bottomLine.ApplyScale(GumpScale, scalePosition: false);

            Add(_bottomComment = new GumpPic(S(25), Height - S(85), 0x0836, 0));
            _bottomComment.ApplyScale(GumpScale, scalePosition: false);

            _area = new ScrollArea
            (
                S(22),
                S(45 + _diffY) + _bottomLine.Height - S(10),
                _scrollArea.Width - S(14 + 44),
                _scrollArea.Height - S(83 + _diffY),
                false
            ) { AcceptMouseInput = true, CanMove = true };

            Add(_area);

            _container = new DataBox(0, 0, 1, 1);
            _container.WantUpdateSize = true;
            _container.AcceptMouseInput = true;
            _container.CanMove = true;

            _area.Add(_container);

            Add
            (
                _skillsLabelSum = new Label
                (
                    World.Player.Skills.Sum(s => s.Value).ToString("F1"),
                    false,
                    600,
                    0,
                    3
                ) { X = _bottomComment.X + _bottomComment.Width + S(5), Y = _bottomComment.Y - S(5) }
            );
            _skillsLabelSum.SetInternalScale(GumpScale);

            //new group
            int x = S(60);

            Add
            (
                _newGroupButton = new Button(0, 0x083A, 0x083A, 0x083A)
                {
                    X = x,
                    Y = Height,
                    ContainsByBounds = true,
                    ButtonAction = ButtonAction.Activate
                }
            );
            _newGroupButton.ApplyScale(GumpScale, scalePosition: false);

            Add
            (
                _checkReal = new Checkbox
                (
                    0x938,
                    0x939,
                    TazLang.Get("show_real"),
                    1,
                    0x0386,
                    false
                ) { X = _newGroupButton.X + _newGroupButton.Width + S(30), Y = _newGroupButton.Y - S(6) }
            );
            _checkReal.ApplyScale(GumpScale, scalePosition: false);

            Add
            (
                _checkCaps = new Checkbox
                (
                    0x938,
                    0x939,
                    TazLang.Get("show_caps"),
                    1,
                    0x0386,
                    false
                ) { X = _newGroupButton.X + _newGroupButton.Width + S(30), Y = _newGroupButton.Y + S(7) }
            );
            _checkCaps.ApplyScale(GumpScale, scalePosition: false);

            _checkReal.ValueChanged += UpdateSkillsValues;
            _checkCaps.ValueChanged += UpdateSkillsValues;


            LoadSkills();

            Add(_resetGroups = new NiceButton(_scrollArea.X + S(25), _scrollArea.Y + S(7), S(100), S(18),
                                              ButtonAction.Activate, TazLang.Get("reset_groups"),
                                              unicode: false,
                                              font: 6)
            {
                ButtonParameter = 1,
                IsSelectable = false,
                //Alpha = 1f
            });
            // NiceButton renders its label through a child control; scale that subtree (size only,
            // the position above is already in scaled space).
            ApplyScaleRecursive(_resetGroups, scaleRootPosition: false);

            _hitBox = new HitBox(S(160), 0, S(23), S(24));
            Add(_hitBox);
            _hitBox.MouseUp += _hitBox_MouseUp;

            RepositionElements();

            _container.ReArrangeChildren();

            X = last_x;
            Y = last_y;
        }

        protected override void OnMove(int x, int y)
        {
            base.OnMove(x, y);
            last_x = X;
            last_y = Y;
        }

        private void OnScrollSizeChanged(object sender, EventArgs e) => RepositionElements();

        public override GumpType GumpType => GumpType.SkillMenu;

        public bool IsMinimized
        {
            get => _isMinimized;
            set
            {
                if (_isMinimized != value)
                {
                    _isMinimized = value;

                    _gumpPic.Graphic = value ? (ushort) 0x839 : (ushort) 0x82D;

                    if (value)
                    {
                        _gumpPic.X = 0;
                    }
                    else
                    {
                        _gumpPic.X = S(160);
                    }

                    foreach (Control c in Children)
                    {
                        c.IsVisible = !value;
                    }

                    _gumpPic.IsVisible = true;
                    WantUpdateSize = true;

                    _container.ReArrangeChildren();
                }
            }
        }

        internal Checkbox _checkReal, _checkCaps;


        private void _picBase_MouseDoubleClick(object sender, MouseDoubleClickEventArgs e)
        {
            if (e.Button == MouseButtonType.Left && IsMinimized)
            {
                IsMinimized = false;
            }
        }

        private void _hitBox_MouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtonType.Left && !IsMinimized)
            {
                IsMinimized = true;
            }
        }

        public override void OnButtonClick(int buttonID)
        {
            if (buttonID == 0)
            {
                var g = new SkillsGroup
                {
                    Name = TazLang.Get("new_group")
                };

                World.SkillsGroupManager.Add(g);

                var control = new SkillsGroupControl(this, g, 3, 3);
                _skillsControl.Add(control);
                _container.Add(control);
                control.IsMinimized = !g.IsMaximized;

                _container.ReArrangeChildren();
            }
            else if (buttonID == 1) // reset
            {
                UIManager.Add(
                    new MessageBoxGump(World, 300, 200,
                                       "Skills will be placed in default groups.\nDo you want reset all groups?",
                                               b =>
                                               {
                                                   if (b)
                                                   {
                                                       _skillsControl.Clear();
                                                       _container.Clear();

                                                       World.SkillsGroupManager.Groups.Clear();
                                                       World.SkillsGroupManager.MakeDefault();

                                                       LoadSkills();

                                                       _container.ReArrangeChildren();
                                                   }
                                               }, false, MessageButtonType.OK_CANCEL));
            }
        }

        private void LoadSkills()
        {
            if (World.Player != null)
            {
                foreach (SkillsGroup g in World.SkillsGroupManager.Groups)
                {
                    var control = new SkillsGroupControl(this, g, 3, 3);
                    _skillsControl.Add(control);
                    _container.Add(control);

                    control.IsMinimized = true;

                    int count = g.Count;

                    for (int i = 0; i < count; i++)
                    {
                        byte index = g.GetSkill(i);

                        if (index < Client.Game.UO.FileManager.Skills.SkillsCount)
                        {
                            control.AddSkill(index, 0, 17 + i * 17);
                        }
                    }
                }
            }
        }

        private void SkillGroupMinimizedChanged(object sender, EventArgs e)
        {
            _container.ReArrangeChildren();
            RepositionElements();
        }

        protected void RepositionElements()
        {
            WantUpdateSize = true;

            _bottomLine.Y = Height - S(98);
            _bottomComment.Y = Height - S(85);
            _area.Height = Height - S(150 + _diffY);
            _newGroupButton.Y = Height - S(52);
            _skillsLabelSum.Y = _bottomComment.Y + S(2);
            _checkReal.Y = _newGroupButton.Y - S(6);
            _checkCaps.Y = _newGroupButton.Y + S(7);
        }

        public override void Update()
        {
            bool wantUpdateSize = _container.WantUpdateSize;

            base.Update();

            if (wantUpdateSize)
            {
                _container.ReArrangeChildren();
                _container.ForceSizeUpdate(false);
                RepositionElements();
            }
        }

        public override void Dispose()
        {
            base.Dispose();
            _scrollArea.SizeChanged -= OnScrollSizeChanged;
        }

        public void Update(int skillIndex)
        {
            foreach (SkillsGroupControl c in _skillsControl)
            {
                if (c.UpdateSkillValue(skillIndex, _checkReal.IsChecked, _checkCaps.IsChecked))
                {
                    break;
                }
            }

            SumTotalSkills();
        }

        private void UpdateSkillsValues(object sender, EventArgs e)
        {
            var checkbox = (Checkbox) sender;

            if (_checkReal.IsChecked && _checkCaps.IsChecked)
            {
                if (checkbox == _checkReal)
                {
                    _checkCaps.IsChecked = false;
                }
                else
                {
                    _checkReal.IsChecked = false;
                }
            }

            foreach (SkillsGroupControl c in _skillsControl)
            {
                c.UpdateAllSkillsValues(_checkReal.IsChecked, _checkCaps.IsChecked);
            }

            SumTotalSkills();
        }

        public override void Save(XmlTextWriter writer)
        {
            base.Save(writer);
            writer.WriteAttributeString("isminimized", IsMinimized.ToString());
            writer.WriteAttributeString("height", _scrollArea.SpecialHeight.ToString());
        }

        public override void Restore(XmlElement xml)
        {
            base.Restore(xml);
            _scrollArea.Height = _scrollArea.SpecialHeight = int.Parse(xml.GetAttribute("height"));
            RepositionElements();
        }

        private void SumTotalSkills() => _skillsLabelSum.Text = World.Player.Skills.Sum(s => _checkReal.IsChecked ? s.Base : s.Value).ToString("F1");


        private class SkillsGroupControl : Control
        {
            private readonly StandardSkillsGump _gump;
            private readonly DataBox _box;
            private readonly Button _button;
            private readonly SkillsGroup _group;
            private readonly GumpPicTiled _gumpPic;
            private bool _isMinimized;

            private readonly List<SkillItemControl> _skills = new List<SkillItemControl>();
            private byte _status;
            private readonly StbTextBox _textbox;

            private int S(int v) => ScaleHelper.Scaled(v, _gump.UIScale);

            public SkillsGroupControl(StandardSkillsGump gump, SkillsGroup group, int x, int y)
            {
                _gump = gump;
                CanMove = false;
                AcceptMouseInput = true;
                WantUpdateSize = true;
                AcceptKeyboardInput = true;

                X = S(x);
                Y = S(y);
                Width = S(200);
                Height = S(20);

                _group = group;

                _button = new Button(1000, 0x0827, 0x0827, 0x0827)
                {
                    ButtonAction = ButtonAction.Activate,
                    ContainsByBounds = true,
                    IsVisible = false
                };

                Add(_button);
                _button.ApplyScale(_gump.UIScale, scalePosition: false);

                int width = Client.Game.UO.FileManager.Fonts.GetWidthASCII(6, group.Name);

                Add
                (
                    _textbox = new StbTextBox
                    (
                        6,
                        -1,
                        S(200),
                        false,
                        FontStyle.Fixed
                    )
                    {
                        X = S(16),
                        Y = S(-3),
                        Width = S(200),
                        Height = S(17),
                        IsEditable = false
                    }
                );

                _textbox.SetInternalScale(_gump.UIScale);
                _textbox.SetText(group.Name);

                int xx = width + 11 + 16;

                _gumpPic = new GumpPicTiled(0x0835)
                {
                    X = S(xx),
                    Y = S(5),
                    Width = S(215 - xx),
                    AcceptMouseInput = false
                };

                Add(_gumpPic);

                Add(_box = new DataBox(0, 0, 0, 0));

                _textbox.IsEditable = false;

                _textbox.MouseDown += (s, e) =>
                {
                    if (_textbox.IsEditable && _status == 2)
                    {
                        return;
                    }

                    _status++;

                    if (_status >= 3)
                    {
                        _status = 0;
                    }

                    switch (_status)
                    {
                        default:
                        case 0:
                            _gumpPic.IsVisible = true;
                            _textbox.IsEditable = false;
                            _textbox.AllowSelection = false;
                            //UIManager.KeyboardFocusControl = null;
                            //UIManager.SystemChat.SetFocus();

                            break;

                        case 1:
                            _gumpPic.IsVisible = true;
                            _textbox.IsEditable = false;
                            _textbox.AllowSelection = false;
                            UIManager.KeyboardFocusControl = this;
                            break;

                        case 2:
                            UIManager.KeyboardFocusControl = null;
                            _gumpPic.IsVisible = false;
                            _textbox.IsEditable = true;
                            _textbox.AllowSelection = true;
                            _textbox.SetKeyboardFocus();
                            break;
                    }
                };

                _textbox.FocusLost += (s, e) =>
                {
                    _status = 0;
                    _gumpPic.IsVisible = true;
                    _textbox.IsEditable = false;
                    _textbox.AllowSelection = false;
                    UIManager.KeyboardFocusControl = null;
                    UIManager.SystemChat.SetFocus();
                };
            }


            public int Count => _skills.Count;

            public bool IsMinimized
            {
                get => _isMinimized;
                set
                {
                    ushort graphic = (ushort) (value ? 0x0827 : 0x826);

                    _button.ButtonGraphicNormal = graphic;
                    _button.ButtonGraphicOver = graphic;
                    _button.ButtonGraphicPressed = graphic;

                    _box.IsVisible = !value;
                    _box.WantUpdateSize = true;

                    Parent.WantUpdateSize = true;

                    _isMinimized = value;
                    WantUpdateSize = true;
                }
            }


            public void AddSkill(int index, int x, int y)
            {
                var c = new SkillItemControl(_gump, index, x, y);
                _skills.Add(c);
                _box.Add(c);
                _box.WantUpdateSize = true;
                WantUpdateSize = true;

                if (!_button.IsVisible)
                {
                    _button.IsVisible = true;
                }
            }

            public void UpdateAllSkillsValues(bool showReal, bool showCaps)
            {
                foreach (SkillItemControl skill in _skills)
                {
                    skill.UpdateValueText(showReal, showCaps);
                }
            }

            public bool UpdateSkillValue(int index, bool showReal, bool showCaps)
            {
                foreach (SkillItemControl c in _skills)
                {
                    if (c.Index == index && index >= 0 && index < _gump.World.Player.Skills.Length)
                    {
                        Skill skill = _gump.World.Player.Skills[index];

                        if (skill == null)
                        {
                            return true;
                        }

                        c.UpdateValueText(showReal, showCaps);
                        c.SetStatus(skill.Lock);

                        return true;
                    }
                }

                return false;
            }

            public override void OnMouseOver(int x, int y)
            {
                if (UIManager.LastControlMouseDown(MouseButtonType.Left) is SkillItemControl skillControl)
                {
                    if (skillControl.Parent // databox
                                    .Parent // skillgruop
                        != this)
                    {
                        var originalGroup = (SkillsGroupControl) skillControl.Parent.Parent;

                        if (originalGroup != null)
                        {
                            // remove from original control the skillcontrol
                            if (!_group.Contains((byte) skillControl.Index))
                            {
                                byte index = (byte) skillControl.Index;

                                originalGroup._skills.Remove(skillControl);

                                // update groups
                                originalGroup._group.Remove(index);
                                _group.Add(index);
                                _group.Sort();

                                originalGroup._button.IsVisible = originalGroup._skills.Count != 0;

                                // insert skillcontrol at the right index
                                int itemCount = _group.Count;

                                for (int i = 0; i < itemCount; i++)
                                {
                                    if (_group.GetSkill(i) == index)
                                    {
                                        _skills.Insert(i, skillControl);
                                        _box.Insert(i, skillControl);

                                        if (!_button.IsVisible)
                                        {
                                            _button.IsVisible = true;
                                        }

                                        break;
                                    }
                                }

                                // update gump positions
                                UpdateSkillsPosition();
                                originalGroup.UpdateSkillsPosition();
                            }
                        }
                    }
                }

                base.OnMouseOver(x, y);
            }

            public override void OnKeyboardReturn(int textID, string text)
            {
                if (string.IsNullOrWhiteSpace(text))
                {
                    UIManager.KeyboardFocusControl = null;

                    if (DeleteGroup())
                    {
                        UIManager.SystemChat.SetFocus();
                        return;
                    }

                    _textbox.SetText(_group.Name);
                    return;
                }

                int width = Client.Game.UO.FileManager.Fonts.GetWidthASCII(6, text);
                int xx = width + 11 + 16;

                if (xx > 0)
                {
                    _gumpPic.IsVisible = true;
                    _gumpPic.X = S(xx);
                    _gumpPic.Width = S(215 - xx);
                }
                else
                {
                    _gumpPic.IsVisible = false;
                }

                UIManager.KeyboardFocusControl = null;
                UIManager.SystemChat.SetFocus();

                _group.Name = text;

                base.OnKeyboardReturn(textID, text);
            }

            public override void OnKeyUp(SDL.SDL_Keycode key, SDL.SDL_Keymod mod)
            {
                base.OnKeyUp(key, mod);

                if (key == SDL.SDL_Keycode.SDLK_DELETE && _status == 1)
                {
                    DeleteGroup();
                }
            }

            private bool DeleteGroup()
            {
                if (!_gump.World.SkillsGroupManager.Remove(_group))
                {
                    return false;
                }

                SkillsGroupControl first = _gump._skillsControl[0];

                while (_box.Children.Count != 0)
                {
                    var skillControl = (SkillItemControl) _box.Children[0];

                    int itemCount = first._group.Count;

                    for (int i = 0; i < itemCount; i++)
                    {
                        if (first._group.GetSkill(i) == skillControl.Index)
                        {
                            first._skills.Insert(i, skillControl);
                            first._box.Insert(i, skillControl);

                            if (!first._button.IsVisible)
                            {
                                first._button.IsVisible = true;
                            }

                            break;
                        }
                    }
                }

                _skills.Clear();
                _gump._skillsControl.Remove(this);

                if (UIManager.KeyboardFocusControl == this)
                {
                    UIManager.KeyboardFocusControl = null;
                    UIManager.SystemChat.SetFocus();
                }

                Dispose();

                first.UpdateSkillsPosition();
                return true;
            }

            public override void OnButtonClick(int buttonID)
            {
                if (buttonID == 1000)
                {
                    IsMinimized = !IsMinimized;
                }
            }

            private void UpdateSkillsPosition()
            {
                int currY = S(17);

                foreach (SkillItemControl c in _skills)
                {
                    c.Y = currY;
                    currY += S(17);
                }

                _box.WantUpdateSize = true;
                WantUpdateSize = true;
            }

            public override bool Draw(UltimaBatcher2D batcher, int x, int y)
            {
                Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

                if (_status == 2)
                {
                    batcher.Draw
                    (
                        SolidColorTextureCache.GetTexture(Color.Beige),
                        new Rectangle
                        (
                            x,
                            y,
                            Width,
                            S(17)
                        ),
                        hueVector
                    );
                }
                else if (_status == 1)
                {
                    batcher.Draw
                    (
                        SolidColorTextureCache.GetTexture(Color.Bisque),
                        new Rectangle
                        (
                            x + S(16),
                            y,
                            S(200),
                            S(17)
                        ),
                        hueVector
                    );
                }

                return base.Draw(batcher, x, y);
            }
        }

        private class SkillItemControl : Control
        {
            private readonly StandardSkillsGump _gump;
            private readonly Button _buttonStatus;
            private Lock _status;
            private readonly Label _value;


            private int S(int v) => ScaleHelper.Scaled(v, _gump.UIScale);

            public SkillItemControl(StandardSkillsGump gump, int index, int x, int y)
            {
                _gump = gump;
                Index = index;
                X = S(x);
                Y = S(y);

                if (index < 0 || index >= Client.Game.UO.FileManager.Skills.Skills.Count)
                {
                    Dispose();

                    return;
                }

                Skill skill = gump.World.Player.Skills[Index];

                if (skill != null)
                {
                    if (skill.IsClickable)
                    {
                        var buttonUse = new Button(0, 0x0837, 0x0838, 0x0838)
                        {
                            ButtonAction = ButtonAction.Activate,
                            X = S(8)
                        };

                        Add(buttonUse);
                        buttonUse.ApplyScale(_gump.UIScale, scalePosition: false);
                    }

                    _status = skill.Lock;

                    ushort graphic = GetStatusButtonGraphic();

                    _buttonStatus = new Button(1, graphic, graphic, graphic)
                    {
                        ButtonAction = ButtonAction.Activate,
                        X = S(251),
                        ContainsByBounds = true
                    };

                    Add(_buttonStatus);
                    _buttonStatus.ApplyScale(_gump.UIScale, scalePosition: false);

                    Label name;
                    Add(name = new Label(skill.Name, false, 0x0288, font: 9));
                    name.X = S(22);
                    name.SetInternalScale(_gump.UIScale);

                    Add(_value = new Label("", false, 0x0288, font: 9));
                    _value.SetInternalScale(_gump.UIScale);

                    UpdateValueText(false, false);
                }
                else
                {
                    Dispose();

                    return;
                }


                Width = S(255);
                Height = S(17);
                WantUpdateSize = true;
                AcceptMouseInput = true;
                CanMove = false;
            }

            public readonly int Index;


            public override void OnButtonClick(int buttonID)
            {
                if (buttonID == 0) // use
                {
                    GameActions.UseSkill(Index);
                }
                else if (buttonID == 1) // change status
                {
                    if (_gump.World.Player == null)
                    {
                        return;
                    }

                    Skill skill = _gump.World.Player.Skills[Index];
                    byte newStatus = (byte) skill.Lock;

                    if (newStatus < 2)
                    {
                        newStatus++;
                    }
                    else
                    {
                        newStatus = 0;
                    }

                    AsyncNetClient.Socket.Send_SkillStatusChangeRequest((ushort)Index, newStatus);

                    skill.Lock = (Lock) newStatus;
                    SetStatus((Lock) newStatus);
                }
            }

            public void SetStatus(Lock status)
            {
                _status = status;
                ushort graphic = GetStatusButtonGraphic();

                _buttonStatus.ButtonGraphicNormal = graphic;
                _buttonStatus.ButtonGraphicOver = graphic;
                _buttonStatus.ButtonGraphicPressed = graphic;
            }

            public void UpdateValueText(bool showReal, bool showCap)
            {
                if (_gump.World.Player == null || Index < 0 || Index >= _gump.World.Player.Skills.Length)
                {
                    return;
                }

                Skill skill = _gump.World.Player.Skills[Index];

                if (skill != null)
                {
                    double val = skill.Value;

                    if (showReal)
                    {
                        val = skill.Base;
                    }
                    else if (showCap)
                    {
                        val = skill.Cap;
                    }

                    _value.Text = $"{val:F1}";
                    _value.X = S(250) - _value.Width;
                }
            }

            private ushort GetStatusButtonGraphic()
            {
                switch (_status)
                {
                    default:
                    case Lock.Up: return 0x0984;

                    case Lock.Down: return 0x0986;

                    case Lock.Locked: return 0x082C;
                }
            }

            public override void OnMouseUp(int x, int y, MouseButtonType button)
            {
                if (button != MouseButtonType.Left)
                {
                    return;
                }

                Client.Game.UO.GameCursor.IsDraggingCursorForced = false;

                if (UIManager.LastControlMouseDown(MouseButtonType.Left) == this && _gump.World.Player.Skills[Index].IsClickable)
                {
                    if (UIManager.MouseOverControl == null || UIManager.MouseOverControl.RootParent != RootParent)
                    {
                        GetSpellFloatingButton(Index)?.Dispose();

                        if (Index >= 0 && Index < _gump.World.Player.Skills.Length)
                        {
                            UIManager.Add(new SkillButtonGump(_gump.World, _gump.World.Player.Skills[Index], Mouse.Position.X - 44, Mouse.Position.Y - 22));
                        }
                    }
                }
            }

            private static SkillButtonGump GetSpellFloatingButton(int id)
            {
                for (LinkedListNode<IGui> i = UIManager.Gumps.Last; i != null; i = i.Previous)
                {
                    if (i.Value is SkillButtonGump g && g.SkillID == id)
                    {
                        return g;
                    }
                }

                return null;
            }

            public override void OnMouseDown(int x, int y, MouseButtonType button)
            {
                if (button == MouseButtonType.Left)
                {
                    Client.Game.UO.GameCursor.IsDraggingCursorForced = true;
                }
            }

            public override bool Draw(UltimaBatcher2D batcher, int x, int y)
            {
                if (UIManager.LastControlMouseDown(MouseButtonType.Left) == this)
                {
                    Vector3 hueVector = ShaderHueTranslator.GetHueVector(0);

                    batcher.Draw
                    (
                        SolidColorTextureCache.GetTexture(Color.Wheat),
                        new Rectangle
                        (
                            x,
                            y,
                            Width,
                            Height
                        ),
                        hueVector
                    );
                }

                return base.Draw(batcher, x, y);
            }
        }
    }
}
