// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.MyraWindows;
using ClassicUO.Input;
using ClassicUO.Assets;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.UI.Gumps
{
    /// <summary>Selectable status gump layout</summary>
    public enum StatusGumpStyle
    {
        Standard,
        Old,
        ModernVertical,
        ModernHorizontal,
        Compact,
        CompactHorizontal,
        ModernHorizontalBars
    }

    public abstract class StatusGumpBase : ScalableGump
    {
        protected const ushort LOCK_UP_GRAPHIC = 0x0984;
        protected const ushort LOCK_DOWN_GRAPHIC = 0x0986;
        protected const ushort LOCK_LOCKED_GRAPHIC = 0x082C;
        private const int STAT_BUTTON_GAP = 2;


        protected StatusGumpBase(World world) : base(world, 0, 0)
        {
            if (ProfileManager.CurrentProfile.StatusGumpBarMutuallyExclusive)
            {
                // sanity check
                UIManager.GetGump<HealthBarGump>(World.Player)?.Dispose();
            }

            CanCloseWithRightClick = true;
            CanMove = true;
            if (ProfileManager.CurrentProfile != null)
            {
                Location = ProfileManager.CurrentProfile.StatusGumpPosition;
                IsLocked = ProfileManager.CurrentProfile.StatusGumpLocked;
                GumpScale = ProfileManager.CurrentProfile.StatusGumpScale;
            }

        }

        public override GumpType GumpType => GumpType.StatusGump;
        protected Label[] _labels;
        protected readonly GumpPic[] _lockers = new GumpPic[3];
        protected Point _point;
        protected long _refreshTime;

        public override void OnButtonClick(int buttonID)
        {
            switch ((ButtonType)buttonID)
            {
                case ButtonType.BuffIcon:
                    if (ProfileManager.CurrentProfile.UseImprovedBuffBar)
                    {
                        Gump gump = UIManager.GetGump<ImprovedBuffGump>();

                        if (gump == null)
                        {
                            UIManager.Add(new ImprovedBuffGump(World));
                        }
                        else
                        {
                            gump.SetInScreen();
                            gump.BringOnTop();
                        }
                    }
                    else
                    {
                        BuffGump gump = UIManager.GetGump<BuffGump>();

                        if (gump == null)
                        {
                            UIManager.Add(new BuffGump(World, 100, 100));
                        }
                        else
                        {
                            gump.SetInScreen();
                            gump.BringOnTop();
                        }
                    }

                    break;

                case ButtonType.StatLockIcon:
                    ShowStatLockOptions();

                    break;
            }
        }


        public override void OnMouseUp(int x, int y, MouseButtonType button)
        {
            base.OnMouseUp(x, y, button);

            if (button == MouseButtonType.Left)
            {
                if (World.TargetManager.IsTargeting)
                {
                    World.TargetManager.Target(World.Player);
                    Mouse.LastLeftButtonClickTime = 0;
                }
                else if (x >= _point.X && x <= Width + ScaleHelper.Scaled(16, GumpScale) && y >= _point.Y && y <= Height + ScaleHelper.Scaled(16, GumpScale))
                {
                    Point offset = Mouse.LDragOffset;

                    if (Math.Abs(offset.X) < 5 && Math.Abs(offset.Y) < 5)
                    {
                        UIManager.GetGump<BaseHealthBarGump>(World.Player)?.Dispose();

                        if (ProfileManager.CurrentProfile.CustomBarsToggled)
                            UIManager.Add(new HealthBarGumpCustom(World, World.Player) { X = ScreenCoordinateX, Y = ScreenCoordinateY });
                        else
                            UIManager.Add(new HealthBarGump(World, World.Player) { X = ScreenCoordinateX, Y = ScreenCoordinateY });

                        if (ProfileManager.CurrentProfile.StatusGumpBarMutuallyExclusive)
                            Dispose();
                    }
                }
            }
        }

        protected override void OnMove(int x, int y)
        {
            base.OnMove(x, y);
            ProfileManager.CurrentProfile.StatusGumpPosition = Location;
        }

        public override void OnMouseDown(int x, int y, MouseButtonType button)
        {
            if (World.TargetManager.IsTargeting)
            {
                World.TargetManager.Target(World.Player);
                Mouse.LastLeftButtonClickTime = 0;
            }
        }

        public static StatusGumpBase GetStatusGump()
        {
            StatusGumpBase gump;

            switch (ProfileManager.CurrentProfile.StatusGumpStyle)
            {
                case StatusGumpStyle.Old:
                    gump = UIManager.GetGump<StatusGumpOld>();
                    break;
                case StatusGumpStyle.ModernVertical:
                    gump = UIManager.GetGump<StatusGumpModernVertical>();
                    break;
                case StatusGumpStyle.ModernHorizontal:
                    gump = UIManager.GetGump<StatusGumpModernHorizontal>();
                    break;
                case StatusGumpStyle.Compact:
                    gump = UIManager.GetGump<StatusGumpCompact>();
                    break;
                case StatusGumpStyle.CompactHorizontal:
                    gump = UIManager.GetGump<StatusGumpCompactHorizontal>();
                    break;
                case StatusGumpStyle.ModernHorizontalBars:
                    gump = UIManager.GetGump<StatusGumpModernHorizontalBars>();
                    break;
                default:
                    gump = UIManager.GetGump<StatusGumpModern>();
                    break;
            }
            return gump;
        }

        public static StatusGumpBase AddStatusGump(World world, int x, int y)
        {
            StatusGumpBase gump;

            if (Client.Game.UO.Version < ClientVersion.CV_308Z || ProfileManager.CurrentProfile.StatusGumpStyle == StatusGumpStyle.Old)
            {
                gump = new StatusGumpOld(world);
            }
            else if (ProfileManager.CurrentProfile.StatusGumpStyle == StatusGumpStyle.ModernVertical)
            {
                gump = new StatusGumpModernVertical(world);
            }
            else if (ProfileManager.CurrentProfile.StatusGumpStyle == StatusGumpStyle.ModernHorizontal)
            {
                gump = new StatusGumpModernHorizontal(world);
            }
            else if (ProfileManager.CurrentProfile.StatusGumpStyle == StatusGumpStyle.Compact)
            {
                gump = new StatusGumpCompact(world);
            }
            else if (ProfileManager.CurrentProfile.StatusGumpStyle == StatusGumpStyle.CompactHorizontal)
            {
                gump = new StatusGumpCompactHorizontal(world);
            }
            else if (ProfileManager.CurrentProfile.StatusGumpStyle == StatusGumpStyle.ModernHorizontalBars)
            {
                gump = new StatusGumpModernHorizontalBars(world);
            }
            else
            {
                gump = new StatusGumpModern(world);
            }

            gump.X = x;
            gump.Y = y;

            // The position is applied after construction, so a SetInScreen inside a constructor is a no-op.
            // Clamp here so a stale/off-screen saved position (e.g. from a resolution change) stays reachable.
            gump.SetInScreen();

            return gump;
        }

        /// <summary>
        /// Replaces the currently open status gump with the style selected in the profile,
        /// preserving its position. No-op when no status gump is open.
        /// </summary>
        public static void ReplaceStatusGump()
        {
            StatusGumpBase current = UIManager.GetGump<StatusGumpOld>();
            current ??= UIManager.GetGump<StatusGumpModernVertical>();
            current ??= UIManager.GetGump<StatusGumpModernHorizontal>();
            current ??= UIManager.GetGump<StatusGumpModern>();
            current ??= UIManager.GetGump<StatusGumpCompact>();
            current ??= UIManager.GetGump<StatusGumpCompactHorizontal>();
            current ??= UIManager.GetGump<StatusGumpModernHorizontalBars>();
            if (current == null)
                return;

            Point position = current.Location;
            World world = current.World;

            current.Dispose();
            UIManager.Add(AddStatusGump(world, position.X, position.Y));
        }

        /// <summary>
        /// Builds the buff-gump button every status bar layout carries, with its tooltip attached.
        /// Centralised so the icon and its tooltip stay identical across layouts; callers only position it.
        /// </summary>
        /// <param name="normal">Normal state graphic.</param>
        /// <param name="pressed">Pressed state graphic.</param>
        /// <param name="hover">Hover state graphic.</param>
        /// <returns>A button that opens the buff gump when activated.</returns>
        protected static Button CreateBuffButton(ushort normal, ushort pressed, ushort hover)
        {
            var button = new Button((int)ButtonType.BuffIcon, normal, pressed, hover)
            {
                ButtonAction = ButtonAction.Activate
            };

            button.SetTooltip(TazLang.Get("status_gump_open_buffs", "Open Buff Gump"));

            return button;
        }

        /// <summary>
        /// Creates and adds the buff and stat-lock buttons as a pair, so every layout shares the same
        /// spacing and the lock button always sits beside the buff one.
        /// </summary>
        /// <param name="x">Left position of the buff button.</param>
        /// <param name="y">Top position of the buff button.</param>
        /// <param name="buffNormal">Normal buff button graphic.</param>
        /// <param name="buffPressed">Pressed buff button graphic.</param>
        /// <param name="buffHover">Hover buff button graphic.</param>
        /// <returns>Both buttons, so layouts that reposition them later can keep the pair together.</returns>
        protected (Button Buff, Button StatLock) AddStatusButtons(
            int x,
            int y,
            ushort buffNormal,
            ushort buffPressed,
            ushort buffHover
        )
        {
            Button buff = CreateBuffButton(buffNormal, buffPressed, buffHover);
            buff.X = x;
            buff.Y = y;
            Add(buff);

            var statLock = new Button(
                (int)ButtonType.StatLockIcon,
                LOCK_LOCKED_GRAPHIC,
                LOCK_LOCKED_GRAPHIC,
                LOCK_LOCKED_GRAPHIC
            )
            {
                ButtonAction = ButtonAction.Activate
            };

            statLock.SetTooltip(TazLang.Get("status_gump_stat_locks", "Stat Locks"));
            PlaceBeside(buff, statLock);
            Add(statLock);

            return (buff, statLock);
        }

        /// <summary>
        /// Places <paramref name="control"/> to the right of <paramref name="anchor"/>, vertically
        /// centred against it.
        /// </summary>
        /// <param name="anchor">Control the position is derived from.</param>
        /// <param name="control">Control to move.</param>
        protected static void PlaceBeside(Control anchor, Control control)
        {
            control.X = anchor.X + anchor.Width + STAT_BUTTON_GAP;
            control.Y = anchor.Y + ((anchor.Height - control.Height) >> 1);
        }

        /// <summary>
        /// Opens the stat lock quick options, or focuses it when already open. Each stat offers the
        /// three lock states and applies a new choice to the player and the server immediately.
        /// </summary>
        private void ShowStatLockOptions()
        {
            string title = TazLang.Get("status_gump_stat_locks", "Stat Locks");

            var existing = QuickOptionsWindow.GetExisting(title);

            if (existing != null)
            {
                existing.CenterInScreen();
                existing.BringOnTop();

                return;
            }

            var player = World.Player;

            if (player == null)
            {
                return;
            }

            string[] states =
            [
                TazLang.Get("status_gump_lock_up", "Up"),
                TazLang.Get("status_gump_lock_down", "Down"),
                TazLang.Get("status_gump_lock_locked", "Locked")
            ];

            var window = new QuickOptionsWindow(title);

            AddStatLockRow(
                window,
                states,
                TazLang.Get("strength", "Strength"),
                0,
                player.StrLock,
                state => player.StrLock = state
            );
            AddStatLockRow(
                window,
                states,
                TazLang.Get("dexterity", "Dexterity"),
                1,
                player.DexLock,
                state => player.DexLock = state
            );
            AddStatLockRow(
                window,
                states,
                TazLang.Get("intelligence", "Intelligence"),
                2,
                player.IntLock,
                state => player.IntLock = state
            );
        }

        /// <summary>
        /// Adds one stat's lock dropdown to <paramref name="window"/>. It starts on <paramref name="current"/>
        /// and forwards a new choice to <paramref name="assign"/> and to the server.
        /// </summary>
        /// <param name="window">Window the row is added to.</param>
        /// <param name="states">Localized lock state labels, in <see cref="Lock"/> order.</param>
        /// <param name="label">Stat name shown beside the dropdown.</param>
        /// <param name="statIndex">Stat index sent to the server when the lock changes.</param>
        /// <param name="current">Lock state the dropdown starts on.</param>
        /// <param name="assign">Applies the chosen state to the player locally.</param>
        private static void AddStatLockRow(
            QuickOptionsWindow window,
            string[] states,
            string label,
            byte statIndex,
            Lock current,
            Action<Lock> assign
        )
        {
            window.AddDropdown(label, states, (int)current, index =>
            {
                var state = (Lock)index;
                assign(state);
                GameActions.ChangeStatLock(statIndex, state);
            });
        }

        protected static ushort GetStatLockGraphic(Lock lockStatus)
        {
            switch (lockStatus)
            {
                case Lock.Up: return LOCK_UP_GRAPHIC;

                case Lock.Down: return LOCK_DOWN_GRAPHIC;

                case Lock.Locked: return LOCK_LOCKED_GRAPHIC;

                default: return 0xFFFF;
            }
        }

        protected override void UpdateContents()
        {
            for (int i = 0; i < 3; i++)
            {
                Lock status = i == 0 ? World.Player.StrLock : i == 1 ? World.Player.DexLock : World.Player.IntLock;

                if (_lockers != null && _lockers[i] != null)
                {
                    _lockers[i].Graphic = GetStatLockGraphic(status);
                }
            }
        }

        protected enum ButtonType
        {
            BuffIcon,
            MinimizeMaximize,
            StatLockIcon
        }

        protected enum StatType
        {
            Str,
            Dex,
            Int
        }
    }

    public class StatusGumpOld : StatusGumpBase
    {
        public StatusGumpOld(World world) : base(world)
        {
            Point p = Point.Zero;
            _labels = new Label[(int)MobileStats.NumStats];

            Add(new GumpPic(0, 0, 0x0802, 0));
            p.X = 244;
            p.Y = 112;

            var text = new Label(!string.IsNullOrEmpty(World.Player.Name) ? World.Player.Name : string.Empty, false, 0x0386, font: 1)
            {
                X = 86,
                Y = 42
            };

            _labels[(int)MobileStats.Name] = text;
            Add(text);

            int xOffset = 0;

            if (Client.Game.UO.Version >= ClientVersion.CV_5020)
            {
                Button buffButton = CreateBuffButton(0x7538, 0x7539, 0x7539);
                buffButton.X = 20;
                buffButton.Y = 42;
                Add(buffButton);
            }

            Lock status = World.Player.StrLock;
            xOffset = Client.Game.UO.FileManager.Gumps.UseUOPGumps ? 28 : 40;
            ushort gumpID = GetStatLockGraphic(status);

            Add(_lockers[0] = new GumpPic(xOffset, 62, gumpID, 0));

            _lockers[0].MouseUp += (sender, e) =>
            {
                World.Player.StrLock = (Lock)(((byte)World.Player.StrLock + 1) % 3);
                GameActions.ChangeStatLock(0, World.Player.StrLock);
                ushort gumpid = GetStatLockGraphic(World.Player.StrLock);

                _lockers[0].Graphic = gumpid;
            };

            text = new Label(World.Player.Strength.ToString(), false, 0x0386, font: 1)
            {
                X = 86,
                Y = 62
            };

            _labels[(int)MobileStats.Strength] = text;
            Add(text);

            status = World.Player.DexLock;
            xOffset = Client.Game.UO.FileManager.Gumps.UseUOPGumps ? 28 : 40;
            gumpID = GetStatLockGraphic(status);

            Add(_lockers[1] = new GumpPic(xOffset, 74, gumpID, 0));

            _lockers[1].MouseUp += (sender, e) =>
            {
                World.Player.DexLock = (Lock)(((byte)World.Player.DexLock + 1) % 3);
                GameActions.ChangeStatLock(1, World.Player.DexLock);
                ushort gumpid = GetStatLockGraphic(World.Player.DexLock);

                _lockers[1].Graphic = gumpid;
            };

            text = new Label(World.Player.Dexterity.ToString(), false, 0x0386, font: 1)
            {
                X = 86,
                Y = 74
            };

            _labels[(int)MobileStats.Dexterity] = text;
            Add(text);

            status = World.Player.IntLock;
            xOffset = Client.Game.UO.FileManager.Gumps.UseUOPGumps ? 28 : 40;
            gumpID = GetStatLockGraphic(status);

            Add(_lockers[2] = new GumpPic(xOffset, 86, gumpID, 0));

            _lockers[2].MouseUp += (sender, e) =>
            {
                World.Player.IntLock = (Lock)(((byte)World.Player.IntLock + 1) % 3);
                GameActions.ChangeStatLock(2, World.Player.IntLock);
                ushort gumpid = GetStatLockGraphic(World.Player.IntLock);

                _lockers[2].Graphic = gumpid;
            };

            text = new Label(World.Player.Intelligence.ToString(), false, 0x0386, font: 1)
            {
                X = 86,
                Y = 86
            };

            _labels[(int)MobileStats.Intelligence] = text;
            Add(text);

            text = new Label(World.Player.IsFemale ? TazLang.Get("female") : TazLang.Get("male"), false, 0x0386, font: 1)
            {
                X = 86,
                Y = 98
            };

            _labels[(int)MobileStats.Sex] = text;
            Add(text);

            text = new Label(World.Player.PhysicalResistance.ToString(), false, 0x0386, font: 1)
            {
                X = 86,
                Y = 110
            };

            _labels[(int)MobileStats.AR] = text;
            Add(text);

            text = new Label($"{World.Player.Hits}/{World.Player.HitsMax}", false, 0x0386, font: 1)
            {
                X = 171,
                Y = 62
            };

            _labels[(int)MobileStats.HealthCurrent] = text;
            Add(text);

            text = new Label($"{World.Player.Mana}/{World.Player.ManaMax}", false, 0x0386, font: 1)
            {
                X = 171,
                Y = 74
            };

            _labels[(int)MobileStats.ManaCurrent] = text;
            Add(text);

            text = new Label($"{World.Player.Stamina}/{World.Player.StaminaMax}", false, 0x0386, font: 1)
            {
                X = 171,
                Y = 86
            };

            _labels[(int)MobileStats.StaminaCurrent] = text;
            Add(text);

            text = new Label(World.Player.Gold.ToString(), false, 0x0386, font: 1)
            {
                X = 171,
                Y = 98
            };

            _labels[(int)MobileStats.Gold] = text;
            Add(text);

            text = new Label($"{World.Player.Weight}/{World.Player.WeightMax}", false, 0x0386, font: 1)
            {
                X = 171,
                Y = 110
            };

            _labels[(int)MobileStats.WeightCurrent] = text;
            Add(text);


            Add
            (
                new HitBox
                (
                    86,
                    61,
                    34,
                    12,
                    Client.Game.UO.FileManager.Clilocs.GetString(3000077, TazLang.Get("strength")),
                    0
                )
                { CanMove = true }
            );

            Add
            (
                new HitBox
                (
                    86,
                    73,
                    34,
                    12,
                    Client.Game.UO.FileManager.Clilocs.GetString(3000078, TazLang.Get("dex")),
                    0
                )
                { CanMove = true }
            );

            Add
            (
                new HitBox
                (
                    86,
                    85,
                    34,
                    12,
                    Client.Game.UO.FileManager.Clilocs.GetString(3000079, TazLang.Get("intelligence")),
                    0
                )
                { CanMove = true }
            );

            Add
            (
                new HitBox
                (
                    86,
                    97,
                    34,
                    12,
                    Client.Game.UO.FileManager.Clilocs.GetString(3000076, TazLang.Get("sex")),
                    0
                )
                { CanMove = true }
            );

            Add
            (
                new HitBox
                (
                    86,
                    109,
                    34,
                    12,
                    Client.Game.UO.FileManager.Clilocs.GetString(1062760, TazLang.Get("armor")),
                    0
                )
                { CanMove = true }
            );

            Add
            (
                new HitBox
                (
                    171,
                    61,
                    66,
                    12,
                    Client.Game.UO.FileManager.Clilocs.GetString(3000080, TazLang.Get("hits")),
                    0
                )
                { CanMove = true }
            );

            Add
            (
                new HitBox
                (
                    171,
                    73,
                    66,
                    12,
                    Client.Game.UO.FileManager.Clilocs.GetString(1061151, TazLang.Get("mana")),
                    0
                )
                { CanMove = true }
            );

            Add
            (
                new HitBox
                (
                    171,
                    85,
                    66,
                    12,
                    Client.Game.UO.FileManager.Clilocs.GetString(1061150, TazLang.Get("stamina")),
                    0
                )
                { CanMove = true }
            );

            Add
            (
                new HitBox
                (
                    171,
                    97,
                    66,
                    12,
                    Client.Game.UO.FileManager.Clilocs.GetString(1061156, TazLang.Get("gold")),
                    0
                )
                { CanMove = true }
            );

            Add
            (
                new HitBox
                (
                    171,
                    109,
                    66,
                    12,
                    Client.Game.UO.FileManager.Clilocs.GetString(1061154, TazLang.Get("weight")),
                    0
                )
                { CanMove = true }
            );

            _point = ScaleHelper.Scaled(p, GumpScale);
        }

        public override void Update()
        {
            if (IsDisposed)
            {
                return;
            }

            if (_refreshTime < Time.Ticks)
            {
                _refreshTime = (long)Time.Ticks + 250;

                _labels[(int)MobileStats.Name].Text = !string.IsNullOrEmpty(World.Player.Name) ? World.Player.Name : string.Empty;

                _labels[(int)MobileStats.Strength].Text = World.Player.Strength.ToString();

                _labels[(int)MobileStats.Dexterity].Text = World.Player.Dexterity.ToString();

                _labels[(int)MobileStats.Intelligence].Text = World.Player.Intelligence.ToString();

                _labels[(int)MobileStats.Sex].Text = World.Player.IsFemale ? TazLang.Get("female") : TazLang.Get("male");

                _labels[(int)MobileStats.AR].Text = World.Player.PhysicalResistance.ToString();

                _labels[(int)MobileStats.HealthCurrent].Text = $"{World.Player.Hits}/{World.Player.HitsMax}";

                _labels[(int)MobileStats.ManaCurrent].Text = $"{World.Player.Mana}/{World.Player.ManaMax}";

                _labels[(int)MobileStats.StaminaCurrent].Text = $"{World.Player.Stamina}/{World.Player.StaminaMax}";

                _labels[(int)MobileStats.Gold].Text = World.Player.Gold.ToString();

                _labels[(int)MobileStats.WeightCurrent].Text = $"{World.Player.Weight}/{World.Player.WeightMax}";
            }

            base.Update();
        }
    }

    public class StatusGumpModern : StatusGumpBase
    {
        private bool useExtendedStatus{ get; init; }

        public StatusGumpModern(World world) : base(world)
        {
            Point p = Point.Zero;
            int xOffset = 0;
            _labels = new Label[(int)MobileStats.NumStats];
            useExtendedStatus = Client.Game.UO.Version >= ClientVersion.CV_70300;

            Add(new GumpPic(0, 0, Settings.Graphic_Background, Settings.Hue_Background));

            if (Client.Game.UO.Version >= ClientVersion.CV_308Z)
            {
                p.X = 389;
                p.Y = 152;


                AddStatTextLabel
                (
                    !string.IsNullOrEmpty(World.Player.Name) ? World.Player.Name : string.Empty,
                    MobileStats.Name,
                    useExtendedStatus ? 90 : 58,
                    50,
                    320,
                    Settings.Hue_CharacterName,
                    TEXT_ALIGN_TYPE.TS_CENTER
                );


                if (Client.Game.UO.Version >= ClientVersion.CV_5020)
                {
                    Button buffButton = CreateBuffButton(Settings.Graphic_BuffIcon_Normal, Settings.Graphic_BuffIcon_Pressed, Settings.Graphic_BuffIcon_Hover);
                    buffButton.X = 40;
                    buffButton.Y = 50;
                    Add(buffButton);
                }

                Lock status = World.Player.StrLock;
                xOffset = useExtendedStatus ? 28 : 40;
                ushort gumpID = GetStatLockGraphic(status);

                Add(_lockers[0] = new GumpPic(xOffset, 76, gumpID, 0));

                _lockers[0].MouseUp += (sender, e) =>
                {
                    World.Player.StrLock = (Lock)(((byte)World.Player.StrLock + 1) % 3);
                    GameActions.ChangeStatLock(0, World.Player.StrLock);
                    ushort gumpid = GetStatLockGraphic(World.Player.StrLock);

                    _lockers[0].Graphic = gumpid;
                };

                //AddChildren(_lockers[0] = new Button((int)ButtonType.LockerStr, gumpID, gumpID)
                //{
                //    X = xOffset,
                //    Y = 76,
                //    ButtonAction = ButtonAction.Activate,
                //});
                status = World.Player.DexLock;
                xOffset = useExtendedStatus ? 28 : 40;
                gumpID = GetStatLockGraphic(status);

                Add(_lockers[1] = new GumpPic(xOffset, 102, gumpID, 0));

                _lockers[1].MouseUp += (sender, e) =>
                {
                    World.Player.DexLock = (Lock)(((byte)World.Player.DexLock + 1) % 3);
                    GameActions.ChangeStatLock(1, World.Player.DexLock);
                    ushort gumpid = GetStatLockGraphic(World.Player.DexLock);

                    _lockers[1].Graphic = gumpid;
                };

                //AddChildren(_lockers[1] = new Button((int)ButtonType.LockerDex, gumpID, gumpID)
                //{
                //    X = xOffset,
                //    Y = 102,
                //    ButtonAction = ButtonAction.Activate
                //});
                status = World.Player.IntLock;
                xOffset = useExtendedStatus ? 28 : 40;
                gumpID = GetStatLockGraphic(status);

                Add(_lockers[2] = new GumpPic(xOffset, 132, gumpID, 0));

                _lockers[2].MouseUp += (sender, e) =>
                {
                    World.Player.IntLock = (Lock)(((byte)World.Player.IntLock + 1) % 3);
                    GameActions.ChangeStatLock(2, World.Player.IntLock);
                    ushort gumpid = GetStatLockGraphic(World.Player.IntLock);

                    _lockers[2].Graphic = gumpid;
                };
                //AddChildren(_lockers[2] = new Button((int)ButtonType.LockerInt, gumpID, gumpID)
                //{
                //    X = xOffset,
                //    Y = 132,
                //    ButtonAction = ButtonAction.Activate
                //});

                if (useExtendedStatus)
                {
                    xOffset = 80;
                    AddStatTextLabel(World.Player.HitChanceIncrease.ToString(), MobileStats.HitChanceInc, xOffset, 161);

                    Add
                    (
                        new HitBox
                        (
                            58,
                            154,
                            59,
                            24,
                            Client.Game.UO.FileManager.Clilocs.GetString(1075616, TazLang.Get("hit_chance_increase")),
                            0
                        )
                        { CanMove = true }
                    );
                }
                else
                {
                    xOffset = 88;
                }


                AddStatTextLabel(World.Player.Strength.ToString(), MobileStats.Strength, xOffset, 77);
                AddStatTextLabel(World.Player.Dexterity.ToString(), MobileStats.Dexterity, xOffset, 105);
                AddStatTextLabel(World.Player.Intelligence.ToString(), MobileStats.Intelligence, xOffset, 133);


                Add
                (
                    new HitBox
                    (
                        58,
                        70,
                        59,
                        24,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061146, TazLang.Get("strength")),
                        0
                    )
                    { CanMove = true }
                );

                Add
                (
                    new HitBox
                    (
                        58,
                        98,
                        59,
                        24,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061147, TazLang.Get("dexterity")),
                        0
                    )
                    { CanMove = true }
                );

                Add
                (
                    new HitBox
                    (
                        58,
                        126,
                        59,
                        24,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061148, TazLang.Get("intelligence")),
                        0
                    )
                    { CanMove = true }
                );

                int textWidth = 40;

                if (useExtendedStatus)
                {
                    xOffset = 150;

                    AddStatTextLabel($"{World.Player.DefenseChanceIncrease}/{World.Player.MaxDefenseChanceIncrease}", MobileStats.DefenseChanceInc, xOffset, 161);

                    Add
                    (
                        new HitBox
                        (
                            124,
                            154,
                            59,
                            24,
                            Client.Game.UO.FileManager.Clilocs.GetString(1075620, TazLang.Get("defense_chance_increase")),
                            0
                        )
                        { CanMove = true }
                    );
                }
                else
                {
                    xOffset = 146;
                }


                xOffset -= 5;

                AddStatTextLabel
                (
                    World.Player.Hits.ToString(),
                    MobileStats.HealthCurrent,
                    xOffset,
                    70,
                    textWidth,
                    alignment: TEXT_ALIGN_TYPE.TS_CENTER
                );

                AddStatTextLabel
                (
                    World.Player.HitsMax.ToString(),
                    MobileStats.HealthMax,
                    xOffset,
                    83,
                    textWidth,
                    alignment: TEXT_ALIGN_TYPE.TS_CENTER
                );

                AddStatTextLabel
                (
                    World.Player.Stamina.ToString(),
                    MobileStats.StaminaCurrent,
                    xOffset,
                    98,
                    textWidth,
                    alignment: TEXT_ALIGN_TYPE.TS_CENTER
                );

                AddStatTextLabel
                (
                    World.Player.StaminaMax.ToString(),
                    MobileStats.StaminaMax,
                    xOffset,
                    111,
                    textWidth,
                    alignment: TEXT_ALIGN_TYPE.TS_CENTER
                );

                AddStatTextLabel
                (
                    World.Player.Mana.ToString(),
                    MobileStats.ManaCurrent,
                    xOffset,
                    126,
                    textWidth,
                    alignment: TEXT_ALIGN_TYPE.TS_CENTER
                );

                AddStatTextLabel
                (
                    World.Player.ManaMax.ToString(),
                    MobileStats.ManaMax,
                    xOffset,
                    139,
                    textWidth,
                    alignment: TEXT_ALIGN_TYPE.TS_CENTER
                );

                xOffset += 5;

                Add
                (
                    new Line
                    (
                        xOffset,
                        138,
                        Math.Abs(xOffset - 185),
                        1,
                        0xFF383838
                    )
                );

                Add
                (
                    new Line
                    (
                        xOffset,
                        110,
                        Math.Abs(xOffset - 185),
                        1,
                        0xFF383838
                    )
                );

                Add
                (
                    new Line
                    (
                        xOffset,
                        82,
                        Math.Abs(xOffset - 185),
                        1,
                        0xFF383838
                    )
                );

                Add
                (
                    new HitBox
                    (
                        124,
                        70,
                        59,
                        24,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061149, TazLang.Get("hit_points")),
                        0
                    )
                    { CanMove = true }
                );

                Add
                (
                    new HitBox
                    (
                        124,
                        98,
                        59,
                        24,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061150, TazLang.Get("stamina")),
                        0
                    )
                    { CanMove = true }
                );

                Add
                (
                    new HitBox
                    (
                        124,
                        126,
                        59,
                        24,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061151, TazLang.Get("mana")),
                        0
                    )
                    { CanMove = true }
                );

                if (useExtendedStatus)
                {
                    xOffset = 240;

                    AddStatTextLabel(World.Player.LowerManaCost.ToString(), MobileStats.LowerManaCost, xOffset, 162);

                    Add
                    (
                        new HitBox
                        (
                            205,
                            154,
                            65,
                            24,
                            Client.Game.UO.FileManager.Clilocs.GetString(1075621, TazLang.Get("lower_mana_cost")),
                            0
                        )
                        { CanMove = true }
                    );
                }
                else
                {
                    xOffset = 220;
                }

                AddStatTextLabel(World.Player.StatsCap.ToString(), MobileStats.StatCap, xOffset, 77);
                AddStatTextLabel(World.Player.Luck.ToString(), MobileStats.Luck, xOffset, 105);

                xOffset -= 10;

                AddStatTextLabel
                (
                    World.Player.Weight.ToString(),
                    MobileStats.WeightCurrent,
                    xOffset,
                    126,
                    textWidth,
                    alignment: TEXT_ALIGN_TYPE.TS_CENTER
                );

                int lineX = useExtendedStatus ? 236 : 216;

                Add
                (
                    new Line
                    (
                        lineX,
                        138,
                        Math.Abs(lineX - (useExtendedStatus ? 270 : 250)),
                        1,
                        0xFF383838
                    )
                );

                AddStatTextLabel
                (
                    World.Player.WeightMax.ToString(),
                    MobileStats.WeightMax,
                    xOffset,
                    139,
                    textWidth,
                    alignment: TEXT_ALIGN_TYPE.TS_CENTER
                );

                xOffset = useExtendedStatus ? 205 : 188;

                Add
                (
                    new HitBox
                    (
                        xOffset,
                        70,
                        65,
                        24,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061152, TazLang.Get("maximum_stats")),
                        0
                    )
                    { CanMove = true }
                );

                Add
                (
                    new HitBox
                    (
                        xOffset,
                        98,
                        65,
                        24,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061153, TazLang.Get("luck")),
                        0
                    )
                    { CanMove = true }
                );

                Add
                (
                    new HitBox
                    (
                        xOffset,
                        126,
                        65,
                        24,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061154, TazLang.Get("weight")),
                        0
                    )
                    { CanMove = true }
                );

                if (useExtendedStatus)
                {
                    xOffset = 320;

                    AddStatTextLabel(World.Player.DamageIncrease.ToString(), MobileStats.DamageChanceInc, xOffset, 105);

                    AddStatTextLabel(World.Player.SwingSpeedIncrease.ToString(), MobileStats.SwingSpeedInc, xOffset, 161);

                    Add
                    (
                        new HitBox
                        (
                            285,
                            98,
                            69,
                            24,
                            Client.Game.UO.FileManager.Clilocs.GetString(1075619, TazLang.Get("weapon_damage_increase")),
                            0
                        )
                        { CanMove = true }
                    );

                    Add
                    (
                        new HitBox
                        (
                            285,
                            154,
                            69,
                            24,
                            Client.Game.UO.FileManager.Clilocs.GetString(1075629, TazLang.Get("swing_speed_increase")),
                            0
                        )
                        { CanMove = true }
                    );
                }
                else
                {
                    xOffset = 280;

                    AddStatTextLabel(World.Player.Gold.ToString(), MobileStats.Gold, xOffset, 105);

                    Add
                    (
                        new HitBox
                        (
                            260,
                            98,
                            69,
                            24,
                            Client.Game.UO.FileManager.Clilocs.GetString(1061156, TazLang.Get("gold")),
                            0
                        )
                        { CanMove = true }
                    );
                }

                AddStatTextLabel($"{World.Player.DamageMin}-{World.Player.DamageMax}", MobileStats.Damage, xOffset, 77);

                AddStatTextLabel($"{World.Player.Followers}-{World.Player.FollowersMax}", MobileStats.Followers, xOffset, 133);

                xOffset = useExtendedStatus ? 285 : 260;

                Add
                (
                    new HitBox
                    (
                        xOffset,
                        70,
                        69,
                        24,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061155, TazLang.Get("damage")),
                        0
                    )
                    { CanMove = true }
                );

                Add
                (
                    new HitBox
                    (
                        xOffset,
                        126,
                        69,
                        24,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061157, TazLang.Get("followers")),
                        0
                    )
                    { CanMove = true }
                );

                if (useExtendedStatus)
                {
                    xOffset = 400;

                    AddStatTextLabel(World.Player.LowerReagentCost.ToString(), MobileStats.LowerReagentCost, xOffset, 77);

                    AddStatTextLabel(World.Player.SpellDamageIncrease.ToString(), MobileStats.SpellDamageInc, xOffset, 105);

                    AddStatTextLabel(World.Player.FasterCasting.ToString(), MobileStats.FasterCasting, xOffset, 133);

                    AddStatTextLabel(World.Player.FasterCastRecovery.ToString(), MobileStats.FasterCastRecovery, xOffset, 161);

                    xOffset = 365;

                    Add
                    (
                        new HitBox
                        (
                            xOffset,
                            70,
                            55,
                            24,
                            Client.Game.UO.FileManager.Clilocs.GetString(1075625, TazLang.Get("lower_reagent_cost")),
                            0
                        )
                        { CanMove = true }
                    );

                    Add
                    (
                        new HitBox
                        (
                            xOffset,
                            98,
                            55,
                            24,
                            Client.Game.UO.FileManager.Clilocs.GetString(1075628, TazLang.Get("spell_damage_increase")),
                            0
                        )
                        { CanMove = true }
                    );

                    Add
                    (
                        new HitBox
                        (
                            xOffset,
                            126,
                            55,
                            24,
                            Client.Game.UO.FileManager.Clilocs.GetString(1075617, TazLang.Get("faster_casting")),
                            0
                        )
                        { CanMove = true }
                    );

                    Add
                    (
                        new HitBox
                        (
                            xOffset,
                            154,
                            55,
                            24,
                            Client.Game.UO.FileManager.Clilocs.GetString(1075618, TazLang.Get("faster_cast_recovery")),
                            0
                        )
                        { CanMove = true }
                    );

                    xOffset = 480;

                    AddStatTextLabel(World.Player.Gold.ToString(), MobileStats.Gold, xOffset, 161);

                    Add
                    (
                        new HitBox
                        (
                            445,
                            154,
                            55,
                            24,
                            Client.Game.UO.FileManager.Clilocs.GetString(1061156, TazLang.Get("gold")),
                            0
                        )
                        { CanMove = true }
                    );

                    xOffset = 475;

                    AddStatTextLabel($"{World.Player.PhysicalResistance}/{World.Player.MaxPhysicResistence}", MobileStats.AR, xOffset, 74);

                    AddStatTextLabel($"{World.Player.FireResistance}/{World.Player.MaxFireResistence}", MobileStats.RF, xOffset, 92);

                    AddStatTextLabel($"{World.Player.ColdResistance}/{World.Player.MaxColdResistence}", MobileStats.RC, xOffset, 106);

                    AddStatTextLabel($"{World.Player.PoisonResistance}/{World.Player.MaxPoisonResistence}", MobileStats.RP, xOffset, 120);

                    AddStatTextLabel($"{World.Player.EnergyResistance}/{World.Player.MaxEnergyResistence}", MobileStats.RE, xOffset, 134);
                }
                else
                {
                    xOffset = 354;

                    AddStatTextLabel(World.Player.PhysicalResistance.ToString(), MobileStats.AR, xOffset, 76);
                    AddStatTextLabel(World.Player.FireResistance.ToString(), MobileStats.RF, xOffset, 92);
                    AddStatTextLabel(World.Player.ColdResistance.ToString(), MobileStats.RC, xOffset, 106);
                    AddStatTextLabel(World.Player.PoisonResistance.ToString(), MobileStats.RP, xOffset, 120);
                    AddStatTextLabel(World.Player.EnergyResistance.ToString(), MobileStats.RE, xOffset, 134);
                }


                xOffset = useExtendedStatus ? 445 : 334;

                Add
                (
                    new HitBox
                    (
                        xOffset,
                        76,
                        40,
                        14,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061158, TazLang.Get("physical_resistance")),
                        0
                    )
                    { CanMove = true }
                );

                Add
                (
                    new HitBox
                    (
                        xOffset,
                        92,
                        40,
                        14,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061159, TazLang.Get("fire_resistance")),
                        0
                    )
                    { CanMove = true }
                );

                Add
                (
                    new HitBox
                    (
                        xOffset,
                        106,
                        40,
                        14,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061160, TazLang.Get("cold_resistance")),
                        0
                    )
                    { CanMove = true }
                );

                Add
                (
                    new HitBox
                    (
                        xOffset,
                        120,
                        40,
                        14,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061161, TazLang.Get("poison_resistance")),
                        0
                    )
                    { CanMove = true }
                );

                Add
                (
                    new HitBox
                    (
                        xOffset,
                        134,
                        40,
                        14,
                        Client.Game.UO.FileManager.Clilocs.GetString(1061162, TazLang.Get("energy_resistance")),
                        0
                    )
                    { CanMove = true }
                );
            }
            else
            {
                if (Client.Game.UO.Version == ClientVersion.CV_308D)
                {
                    AddStatTextLabel(World.Player.StatsCap.ToString(), MobileStats.StatCap, 171, 124);

                    Add
                    (
                        new HitBox
                        (
                            171,
                            124,
                            34,
                            12,
                            Client.Game.UO.FileManager.Clilocs.GetString(1061152, TazLang.Get("max_stats")),
                            0
                        )
                        { CanMove = true }
                    );
                }
                else if (Client.Game.UO.Version == ClientVersion.CV_308J)
                {
                    AddStatTextLabel(World.Player.StatsCap.ToString(), MobileStats.StatCap, 180, 131);

                    AddStatTextLabel($"{World.Player.Followers}/{World.Player.FollowersMax}", MobileStats.Followers, 180, 144);

                    Add
                    (
                        new HitBox
                        (
                            180,
                            131,
                            34,
                            12,
                            Client.Game.UO.FileManager.Clilocs.GetString(1061152, TazLang.Get("max_stats")),
                            0
                        )
                        { CanMove = true }
                    );

                    Add
                    (
                        new HitBox
                        (
                            171,
                            144,
                            34,
                            12,
                            Client.Game.UO.FileManager.Clilocs.GetString(1061157, TazLang.Get("followers")),
                            0
                        )
                        { CanMove = true }
                    );
                }
            }

            if (useExtendedStatus)
            {
                p.X = 540;
                p.Y = 180;
            }


            Add
            (
                new HitBox
                (
                    p.X,
                    p.Y,
                    16,
                    16,
                    ProfileManager.CurrentProfile.StatusGumpBarMutuallyExclusive
                        ? TazLang.Get("minimize") : TazLang.Get("status_gump_open_bar"),
                    0
                )
                { CanMove = true }
            );

            _point = ScaleHelper.Scaled(p, GumpScale);
        }

        private void AddStatTextLabel
        (
            string text,
            MobileStats stat,
            int x,
            int y,
            int maxWidth = 0,
            ushort hue = 0x0386,
            TEXT_ALIGN_TYPE alignment = TEXT_ALIGN_TYPE.TS_LEFT
        )
        {
            if (hue == 0x0386)
            {
                hue = Settings.Hue_Text;
            }

            var label = new Label
            (
                text,
                false,
                hue,
                maxWidth,
                align: alignment,
                font: 1
            )
            {
                X = x,
                Y = y
            };

            _labels[(int)stat] = label;
            Add(label);
        }

        protected new static ushort GetStatLockGraphic(Lock lockStatus)
        {
            switch (lockStatus)
            {
                case Lock.Up: return Settings.Graphic_LockIcon_Up;

                case Lock.Down: return Settings.Graphic_LockIcon_Down;

                case Lock.Locked: return Settings.Graphic_LockIcon_Locked;

                default: return 0xFFFF;
            }
        }

        public override void Update()
        {
            if (IsDisposed)
            {
                return;
            }

            if (_refreshTime < Time.Ticks)
            {
                _refreshTime = (long)Time.Ticks + 250;

                _labels[(int)MobileStats.Name].Text = !string.IsNullOrEmpty(World.Player.Name) ? World.Player.Name : string.Empty;

                if (useExtendedStatus)
                {
                    _labels[(int)MobileStats.HitChanceInc].Text = World.Player.HitChanceIncrease.ToString();
                }

                _labels[(int)MobileStats.Strength].Text = World.Player.Strength.ToString();

                _labels[(int)MobileStats.Dexterity].Text = World.Player.Dexterity.ToString();

                _labels[(int)MobileStats.Intelligence].Text = World.Player.Intelligence.ToString();

                if (useExtendedStatus)
                {
                    _labels[(int)MobileStats.DefenseChanceInc].Text = $"{World.Player.DefenseChanceIncrease}/{World.Player.MaxDefenseChanceIncrease}";
                }

                _labels[(int)MobileStats.HealthCurrent].Text = World.Player.Hits.ToString();

                _labels[(int)MobileStats.HealthMax].Text = World.Player.HitsMax.ToString();

                _labels[(int)MobileStats.StaminaCurrent].Text = World.Player.Stamina.ToString();

                _labels[(int)MobileStats.StaminaMax].Text = World.Player.StaminaMax.ToString();

                _labels[(int)MobileStats.ManaCurrent].Text = World.Player.Mana.ToString();

                _labels[(int)MobileStats.ManaMax].Text = World.Player.ManaMax.ToString();

                if (useExtendedStatus)
                {
                    _labels[(int)MobileStats.LowerManaCost].Text = World.Player.LowerManaCost.ToString();
                }

                _labels[(int)MobileStats.StatCap].Text = World.Player.StatsCap.ToString();

                _labels[(int)MobileStats.Luck].Text = World.Player.Luck.ToString();

                _labels[(int)MobileStats.WeightCurrent].Text = World.Player.Weight.ToString();

                _labels[(int)MobileStats.WeightMax].Text = World.Player.WeightMax.ToString();

                if (useExtendedStatus)
                {
                    _labels[(int)MobileStats.DamageChanceInc].Text = World.Player.DamageIncrease.ToString();

                    _labels[(int)MobileStats.SwingSpeedInc].Text = World.Player.SwingSpeedIncrease.ToString();
                }

                _labels[(int)MobileStats.Gold].Text = World.Player.Gold.ToString();

                _labels[(int)MobileStats.Damage].Text = $"{World.Player.DamageMin}-{World.Player.DamageMax}";

                _labels[(int)MobileStats.Followers].Text = $"{World.Player.Followers}/{World.Player.FollowersMax}";

                if (useExtendedStatus)
                {
                    _labels[(int)MobileStats.LowerReagentCost].Text = World.Player.LowerReagentCost.ToString();

                    _labels[(int)MobileStats.SpellDamageInc].Text = World.Player.SpellDamageIncrease.ToString();

                    _labels[(int)MobileStats.FasterCasting].Text = World.Player.FasterCasting.ToString();

                    _labels[(int)MobileStats.FasterCastRecovery].Text = World.Player.FasterCastRecovery.ToString();

                    _labels[(int)MobileStats.AR].Text = $"{World.Player.PhysicalResistance}/{World.Player.MaxPhysicResistence}";

                    _labels[(int)MobileStats.RF].Text = $"{World.Player.FireResistance}/{World.Player.MaxFireResistence}";

                    _labels[(int)MobileStats.RC].Text = $"{World.Player.ColdResistance}/{World.Player.MaxColdResistence}";

                    _labels[(int)MobileStats.RP].Text = $"{World.Player.PoisonResistance}/{World.Player.MaxPoisonResistence}";

                    _labels[(int)MobileStats.RE].Text = $"{World.Player.EnergyResistance}/{World.Player.MaxEnergyResistence}";
                }
                else
                {
                    _labels[(int)MobileStats.AR].Text = World.Player.PhysicalResistance.ToString();

                    _labels[(int)MobileStats.RF].Text = World.Player.FireResistance.ToString();

                    _labels[(int)MobileStats.RC].Text = World.Player.ColdResistance.ToString();

                    _labels[(int)MobileStats.RP].Text = World.Player.PoisonResistance.ToString();

                    _labels[(int)MobileStats.RE].Text = World.Player.EnergyResistance.ToString();
                }
            }

            base.Update();
        }

        public static class Settings
        {
            public static ushort Graphic_Background { get; set; } = 0x2A6C;
            public static ushort Graphic_BuffIcon_Normal { get; set; } = 0x7538;
            public static ushort Graphic_BuffIcon_Pressed { get; set; } = 0x7539;
            public static ushort Graphic_BuffIcon_Hover { get; set; } = 0x7539;
            public static ushort Graphic_LockIcon_Up { get; set; } = 0x0984;
            public static ushort Graphic_LockIcon_Down { get; set; } = 0x0986;
            public static ushort Graphic_LockIcon_Locked { get; set; } = 0x082C;

            public static ushort Hue_Background { get; set; } = 0;
            public static ushort Hue_CharacterName { get; set; } = 0x0386;
            public static ushort Hue_Text { get; set; } = 0x0386;
        }

        private readonly GumpPicWithWidth[] _fillBars = new GumpPicWithWidth[3];
    }

    /// <summary>
    /// Identifies the player stats the status gumps display, used to index per-stat label arrays.
    /// </summary>
    internal enum MobileStats
    {
        Name,
        Strength,
        Dexterity,
        Intelligence,
        HealthCurrent,
        HealthMax,
        StaminaCurrent,
        StaminaMax,
        ManaCurrent,
        ManaMax,
        WeightMax,
        Followers,
        WeightCurrent,
        LowerReagentCost,
        SpellDamageInc,
        FasterCasting,
        FasterCastRecovery,
        StatCap,
        HitChanceInc,
        DefenseChanceInc,
        LowerManaCost,
        DamageChanceInc,
        SwingSpeedInc,
        Luck,
        Gold,
        AR,
        RF,
        RC,
        RP,
        RE,
        Damage,
        Sex,
        NumStats
    }
}
