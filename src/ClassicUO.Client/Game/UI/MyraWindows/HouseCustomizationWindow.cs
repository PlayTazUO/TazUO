#nullable enable

using System;
using System.Collections.Generic;
using ClassicUO.Configuration;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Game.UI.MyraWindows.Theme;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using ClassicUO.Game.UI.MyraWindows.Widgets.ArtTexture;
using ClassicUO.Network;
using ClassicUO.Renderer;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.Brushes;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows;

/// <summary>
/// Scroll-based alternative to <see cref="HouseCustomizationGump"/>.
/// </summary>
/// <remarks>
/// Shares the active <see cref="HouseCustomizationManager"/> with the classic gump; switching views
/// detaches one without ending the session. Items are laid out in scroll areas instead of pages.
/// </remarks>
public sealed class HouseCustomizationWindow : MyraControl, IHouseCustomizationView
{
    #region Nested Types

    private readonly record struct SelectableCell(MyraButton Button, ushort Graphic, int StyleIndex);

    private readonly record struct FloorControls(int Story, ComboView VisibilityCombo);

    #endregion

    #region Constants

    private const int CONTENT_MAX_WIDTH = 820;
    private const int CONTENT_MAX_HEIGHT = 440;
    private const int ITEM_CELL_SIZE = 50;
    private const int CATEGORY_CELL_SIZE = 58;
    private const int MENU_BUTTON_WIDTH = 140;
    private const int ROOF_Z_MIN = 1;
    private const int ROOF_Z_MAX = 6;

    #endregion

    #region Private Members

    private readonly World _world;
    private readonly HouseCustomizationManager _manager;

    private readonly WrapPanel _headerPanel = new()
    {
        Orientation = Orientation.Horizontal,
        UniformSizing = false,
        HorizontalSpacing = 4,
        VerticalSpacing = 4,
        MaxWidth = CONTENT_MAX_WIDTH
    };

    private readonly WrapPanel _floorPanel = new()
    {
        Orientation = Orientation.Horizontal,
        UniformSizing = false,
        HorizontalSpacing = 10,
        VerticalSpacing = 4,
        MaxWidth = CONTENT_MAX_WIDTH
    };

    private readonly WrapPanel _contentHeader = new()
    {
        Orientation = Orientation.Horizontal,
        UniformSizing = false,
        HorizontalSpacing = 4,
        VerticalSpacing = 4,
        MaxWidth = CONTENT_MAX_WIDTH
    };

    private readonly ScrollViewer _contentScroller = new()
    {
        MaxWidth = CONTENT_MAX_WIDTH,
        MaxHeight = CONTENT_MAX_HEIGHT,
        ShowHorizontalScrollBar = false,
        ShowVerticalScrollBar = true,
        HorizontalAlignment = HorizontalAlignment.Left,
        VerticalAlignment = VerticalAlignment.Top
    };

    private readonly WrapPanel _statusPanel = new()
    {
        Orientation = Orientation.Horizontal,
        UniformSizing = false,
        HorizontalSpacing = 14,
        VerticalSpacing = 2
    };

    private readonly Dictionary<CUSTOM_HOUSE_GUMP_STATE, ToggleTextButton> _stateButtons = new();
    private readonly List<FloorControls> _floorControls = new();
    private readonly List<SelectableCell> _selectableCells = new();

    private readonly SolidBrush _cardBackground = new(MyraTheme.Current.PanelFill);
    private readonly SolidBrush _cardBorder = new(MyraTheme.Current.PanelBorder);
    private readonly SolidBrush _cellBackground = new(Color.FromNonPremultiplied(255, 255, 255, 12));
    private readonly SolidBrush _cellHoverBackground = new(Color.FromNonPremultiplied(255, 255, 255, 35));
    private readonly SolidBrush _selectedBorder = new(Color.Gold);

    private ToggleTextButton _eraseButton = null!;
    private ToggleTextButton _eyedropperButton = null!;
    private ComboView _storyCombo = null!;
    private bool _suppressFloorComboEvents;

    private MyraLabel _componentsLabel = null!;
    private MyraLabel _fixturesLabel = null!;
    private MyraLabel _costLabel = null!;
    private Color _defaultTextColor;

    private MyraLabel? _roofLevelLabel;
    private MyraButton? _roofDownButton;
    private MyraButton? _roofUpButton;

    private bool _builtContent;
    private CUSTOM_HOUSE_GUMP_STATE _builtState;
    private int _builtCategory;
    private bool _builtShowWindow;
    private bool _switchingView;

    #endregion

    #region Ctor

    /// <summary>Builds the alternative view over an existing customization session.</summary>
    /// <param name="world">The active world.</param>
    /// <param name="manager">Session state shared with the classic gump.</param>
    /// <param name="x">Window left position.</param>
    /// <param name="y">Window top position.</param>
    /// <param name="page">Page/item index carried over when switching from the classic gump.</param>
    internal HouseCustomizationWindow(World world, HouseCustomizationManager manager, int x, int y, int page)
        : base(TazLang.Get("house_customization_title"))
    {
        _world = world;
        _manager = manager;
        LocalSerial = manager.Serial;
        Page = page;
        world.CustomHouseManager = manager;
        manager.View = this;
        manager.SetOtherHousesState(false);

        Build();
        RefreshView();
        SetPosition(x, y);
    }

    #endregion

    #region Public Methods

    /// <inheritdoc />
    public void RefreshView()
    {
        if (IsDisposed || _disposeRequested)
            return;

        if (
            !_builtContent
            || _builtState != _manager.State
            || _builtCategory != _manager.Category
            || _builtShowWindow != _manager.ShowWindow
        )
        {
            RebuildContent();
        }

        RefreshHeaderState();
        RefreshFloorState();
        RefreshRoofControls();
        RefreshSelectionVisuals();
        RefreshStatus();
    }

    /// <inheritdoc />
    public void UpdateMaxPage()
    {
        // The scroll-based layout shows every item at once, so there are no pages to count.
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        if (IsDisposed || _disposeRequested)
            return;

        if (!_switchingView)
            _manager.CloseView(this);
        else if (ReferenceEquals(_manager.View, this))
            _manager.View = null;

        base.Dispose();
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

        BuildHeader();
        BuildFloorControls();
        BuildStatusBar();

        root.Widgets.Add(_headerPanel);
        root.Widgets.Add(_floorPanel);
        root.Widgets.Add(_contentHeader);
        root.Widgets.Add(_contentScroller);
        root.Widgets.Add(_statusPanel);

        SetRootContent(root);

        _rootWindow.MinWidth = 480;
        _rootWindow.MinHeight = 300;
        _rootWindow.MaxWidth = 1400;
        _rootWindow.MaxHeight = 1200;
        _rootWindow.Props.Resize.MinWidth = 480;
        _rootWindow.Props.Resize.MinHeight = 300;
        _rootWindow.Props.Resize.MaxWidth = 1400;
        _rootWindow.Props.Resize.MaxHeight = 1200;
    }

    private void BuildHeader()
    {
        AddStateButton(CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL, TazLang.Get("walls"));
        AddStateButton(CUSTOM_HOUSE_GUMP_STATE.CHGS_DOOR, TazLang.Get("doors"));
        AddStateButton(CUSTOM_HOUSE_GUMP_STATE.CHGS_FLOOR, TazLang.Get("floors"));
        AddStateButton(CUSTOM_HOUSE_GUMP_STATE.CHGS_STAIR, TazLang.Get("stairs"));
        AddStateButton(CUSTOM_HOUSE_GUMP_STATE.CHGS_ROOF, TazLang.Get("roofs"));
        AddStateButton(CUSTOM_HOUSE_GUMP_STATE.CHGS_MISC, TazLang.Get("miscellaneous"));
        AddStateButton(CUSTOM_HOUSE_GUMP_STATE.CHGS_MENU, TazLang.Get("system_menu"));

        _eraseButton = new ToggleTextButton(TazLang.Get("erase"), _ => ToggleErase())
        {
            Tooltip = TazLang.Get("house_customization_erase_tooltip")
        };
        _headerPanel.Widgets.Add(_eraseButton);

        _eyedropperButton = new ToggleTextButton(
            TazLang.Get("eyedropper_tool"),
            _ => ToggleEyedropper()
        )
        {
            Tooltip = TazLang.Get("eyedropper_tool")
        };
        _headerPanel.Widgets.Add(_eyedropperButton);

        _headerPanel.Widgets.Add(new MyraSpacer(8, 1));

        _headerPanel.Widgets.Add(
            new MyraButton(TazLang.Get("house_customization_use_classic_ui"), SwitchToClassicView)
            {
                Tooltip = TazLang.Get("house_customization_switch_to_classic_tooltip")
            }
        );
    }

    private void AddStateButton(CUSTOM_HOUSE_GUMP_STATE state, string label)
    {
        var button = new ToggleTextButton(label, _ => SetState(state))
        {
            Tooltip = label
        };

        _stateButtons[state] = button;
        _headerPanel.Widgets.Add(button);
    }

    private void BuildFloorControls()
    {
        _floorPanel.Widgets.Add(
            new MyraLabel(TazLang.Get("house_customization_floor_selector"), MyraLabel.TextStyle.P)
        );

        _storyCombo = new ComboView
        {
            MinWidth = 110,
            VerticalAlignment = VerticalAlignment.Center,
            Tooltip = string.Format(TazLang.Get("go_to_story0"), _manager.CurrentFloor)
        };

        for (int story = 1; story <= _manager.FloorCount; story++)
        {
            _storyCombo.ListView.Widgets.Add(
                new Myra.Graphics2D.UI.Label
                {
                    Text = string.Format(TazLang.Get("house_customization_story"), story)
                }
            );
        }

        _storyCombo.ListView.SelectedIndex = Math.Clamp(
            _manager.CurrentFloor - 1,
            0,
            Math.Max(0, _manager.FloorCount - 1)
        );
        _storyCombo.ListView.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressFloorComboEvents || _storyCombo.ListView.SelectedIndex is not int index)
                return;

            int floor = index + 1;

            if (floor >= 1 && floor <= _manager.FloorCount && floor != _manager.CurrentFloor)
                GoToFloor(floor);
        };
        _floorPanel.Widgets.Add(_storyCombo);

        int visionStateCount = (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_HIDE_ALL + 1;

        for (int story = 1; story <= _manager.FloorCount; story++)
        {
            int capturedStory = story;
            var group = new HorizontalStackPanel
            {
                Spacing = 2,
                VerticalAlignment = VerticalAlignment.Center
            };

            group.Widgets.Add(
                new MyraLabel(
                    string.Format(TazLang.Get("house_customization_story"), story),
                    MyraLabel.TextStyle.P
                )
            );

            var visibilityCombo = new ComboView
            {
                MinWidth = 110,
                VerticalAlignment = VerticalAlignment.Center,
                Tooltip = string.Format(TazLang.Get("store0_visibility"), story)
            };

            for (int state = 0; state < visionStateCount; state++)
            {
                visibilityCombo.ListView.Widgets.Add(
                    new Myra.Graphics2D.UI.Label { Text = GetVisionStateLabel(state) }
                );
            }

            visibilityCombo.ListView.SelectedIndex = Math.Clamp(
                _manager.FloorVisionState[story - 1],
                0,
                visionStateCount - 1
            );
            visibilityCombo.ListView.SelectedIndexChanged += (_, _) =>
            {
                if (_suppressFloorComboEvents || visibilityCombo.ListView.SelectedIndex is not int state)
                    return;

                if (state >= 0 && state < visionStateCount)
                    SetFloorVision(capturedStory, state);
            };

            group.Widgets.Add(visibilityCombo);
            _floorPanel.Widgets.Add(group);
            _floorControls.Add(new FloorControls(story, visibilityCombo));
        }
    }

    private void BuildStatusBar()
    {
        _componentsLabel = new MyraLabel(string.Empty, MyraLabel.TextStyle.P);
        _fixturesLabel = new MyraLabel(string.Empty, MyraLabel.TextStyle.P);
        _costLabel = new MyraLabel(string.Empty, MyraLabel.TextStyle.P)
        {
            Tooltip = TazLang.Get("cost")
        };

        _defaultTextColor = _componentsLabel.TextColor;

        _statusPanel.Widgets.Add(_componentsLabel);
        _statusPanel.Widgets.Add(_fixturesLabel);
        _statusPanel.Widgets.Add(_costLabel);
    }

    private void RebuildContent()
    {
        _selectableCells.Clear();
        _contentHeader.Widgets.Clear();
        _roofLevelLabel = null;
        _roofDownButton = null;
        _roofUpButton = null;

        switch (_manager.State)
        {
            case CUSTOM_HOUSE_GUMP_STATE.CHGS_WALL:
                BuildWallContent();
                break;

            case CUSTOM_HOUSE_GUMP_STATE.CHGS_DOOR:
                BuildDoorContent();
                break;

            case CUSTOM_HOUSE_GUMP_STATE.CHGS_FLOOR:
                BuildFloorContent();
                break;

            case CUSTOM_HOUSE_GUMP_STATE.CHGS_STAIR:
                BuildStairContent();
                break;

            case CUSTOM_HOUSE_GUMP_STATE.CHGS_ROOF:
                BuildRoofContent();
                break;

            case CUSTOM_HOUSE_GUMP_STATE.CHGS_MISC:
                BuildMiscContent();
                break;

            case CUSTOM_HOUSE_GUMP_STATE.CHGS_MENU:
                BuildMenuContent();
                break;

            default:
                _contentScroller.Content = new MyraLabel(
                    TazLang.Get("house_customization_empty"),
                    MyraLabel.TextStyle.P
                );
                break;
        }

        _builtContent = true;
        _builtState = _manager.State;
        _builtCategory = _manager.Category;
        _builtShowWindow = _manager.ShowWindow;
    }

    private void BuildWallContent()
    {
        if (_manager.Category != -1)
        {
            CustomHouseWallCategory? category = FindCategory<CustomHouseWall, CustomHouseWallCategory>(
                _manager.Walls,
                _manager.Category
            );

            if (category != null)
            {
                AddCategoryHeader(category.Index);

                var windowToggle = new MyraCheckButton(TazLang.Get("window_toggle"), _manager.ShowWindow)
                {
                    Tooltip = TazLang.Get("window_toggle")
                };
                windowToggle.IsCheckedChanged += (_, _) =>
                {
                    _manager.ShowWindow = windowToggle.IsChecked;
                    RefreshView();
                };
                _contentHeader.Widgets.Add(windowToggle);

                BuildStyleListContent(
                    category.Items,
                    (item, index) =>
                    {
                        ushort[] graphics = _manager.ShowWindow ? item.WindowGraphics : item.Graphics;
                        WrapPanel row = BuildVariantRow(graphics, 0, graphics.Length, index);
                        return row.Widgets.Count > 0 ? CreateStyleCard(index, row) : null;
                    }
                );
                return;
            }

            _manager.Category = -1;
        }

        _contentHeader.Widgets.Add(
            new MyraLabel(TazLang.Get("house_customization_select_category"), MyraLabel.TextStyle.P)
        );
        _contentScroller.Content = BuildCategoryGrid<CustomHouseWall, CustomHouseWallCategory>(
            _manager.Walls,
            category => category.Items.Count > 0 ? (ushort)category.Items[0].East1 : (ushort)0,
            category => EnterCategory(category.Index)
        );
    }

    private void BuildDoorContent()
    {
        BuildStyleListContent(
            _manager.Doors,
            (item, index) =>
            {
                WrapPanel row = BuildVariantRow(item.Graphics, 0, item.Graphics.Length, index);
                return row.Widgets.Count > 0 ? CreateStyleCard(index, row) : null;
            }
        );
    }

    private void BuildFloorContent()
    {
        BuildStyleListContent(
            _manager.Floors,
            (item, index) =>
            {
                WrapPanel row = BuildVariantRow(item.Graphics, 0, item.Graphics.Length, index);
                return row.Widgets.Count > 0 ? CreateStyleCard(index, row) : null;
            }
        );
    }

    private void BuildStairContent()
    {
        BuildStyleListContent(
            _manager.Stairs,
            (item, index) =>
            {
                WrapPanel combinedRow = BuildVariantRow(item.Graphics, 5, 9, index, combinedStair: true);
                WrapPanel singleRow = BuildVariantRow(item.Graphics, 0, 6, index);

                if (combinedRow.Widgets.Count == 0 && singleRow.Widgets.Count == 0)
                    return null;

                var rows = new List<Widget>();

                if (combinedRow.Widgets.Count > 0)
                {
                    rows.Add(
                        new MyraLabel(
                            Client.Game.UO.FileManager.Clilocs.GetString(1062113) ?? string.Empty,
                            MyraLabel.TextStyle.P
                        )
                    );
                    rows.Add(combinedRow);
                }

                if (singleRow.Widgets.Count > 0)
                {
                    rows.Add(
                        new MyraLabel(
                            Client.Game.UO.FileManager.Clilocs.GetString(1062114) ?? string.Empty,
                            MyraLabel.TextStyle.P
                        )
                    );
                    rows.Add(singleRow);
                }

                return CreateStyleCard(index, [.. rows]);
            }
        );
    }

    private void BuildRoofContent()
    {
        if (_manager.Category != -1)
        {
            CustomHouseRoofCategory? category = FindCategory<CustomHouseRoof, CustomHouseRoofCategory>(
                _manager.Roofs,
                _manager.Category
            );

            if (category != null)
            {
                AddCategoryHeader(category.Index);
                AddRoofControls();

                BuildStyleListContent(
                    category.Items,
                    (item, index) =>
                    {
                        WrapPanel row = BuildVariantRow(item.Graphics, 0, item.Graphics.Length, index);
                        return row.Widgets.Count > 0 ? CreateStyleCard(index, row) : null;
                    }
                );
                return;
            }

            _manager.Category = -1;
        }

        _contentHeader.Widgets.Add(
            new MyraLabel(TazLang.Get("house_customization_select_category"), MyraLabel.TextStyle.P)
        );
        _contentScroller.Content = BuildCategoryGrid<CustomHouseRoof, CustomHouseRoofCategory>(
            _manager.Roofs,
            category => category.Items.Count > 0 ? (ushort)category.Items[0].NSCrosspiece : (ushort)0,
            category => EnterCategory(category.Index)
        );
    }

    private void BuildMiscContent()
    {
        if (_manager.Category != -1)
        {
            CustomHouseMiscCategory? category = FindCategory<CustomHouseMisc, CustomHouseMiscCategory>(
                _manager.Miscs,
                _manager.Category
            );

            if (category != null)
            {
                AddCategoryHeader(category.Index);

                BuildStyleListContent(
                    category.Items,
                    (item, index) =>
                    {
                        WrapPanel row = BuildVariantRow(item.Graphics, 0, item.Graphics.Length, index);
                        return row.Widgets.Count > 0 ? CreateStyleCard(index, row) : null;
                    }
                );
                return;
            }

            _manager.Category = -1;
        }

        _contentHeader.Widgets.Add(
            new MyraLabel(TazLang.Get("house_customization_select_category"), MyraLabel.TextStyle.P)
        );
        _contentScroller.Content = BuildCategoryGrid<CustomHouseMisc, CustomHouseMiscCategory>(
            _manager.Miscs,
            category => category.Items.Count > 0 ? (ushort)category.Items[0].Piece5 : (ushort)0,
            category => EnterCategory(category.Index)
        );
    }

    private void BuildMenuContent()
    {
        var grid = new MyraGrid();
        grid.AddColumn();
        grid.AddColumn();
        grid.AddColumn();
        grid.AddRow();
        grid.AddRow();

        AddMenuButton(
            grid,
            0,
            0,
            "backup",
            "store_design_in_progress",
            () => AsyncNetClient.Socket.Send_CustomHouseBackup(_world)
        );
        AddMenuButton(
            grid,
            1,
            0,
            "restore",
            "restore_your_design",
            () => AsyncNetClient.Socket.Send_CustomHouseRestore(_world)
        );
        AddMenuButton(
            grid,
            0,
            1,
            "sync",
            "synchronize_design_state_with_server",
            () => AsyncNetClient.Socket.Send_CustomHouseSync(_world)
        );
        AddMenuButton(
            grid,
            1,
            1,
            "clear",
            "clear_all_changes",
            () => AsyncNetClient.Socket.Send_CustomHouseClear(_world),
            danger: true
        );
        AddMenuButton(
            grid,
            0,
            2,
            "commit",
            "save_existing_changes",
            CommitDesign
        );
        AddMenuButton(
            grid,
            1,
            2,
            "revert",
            "revert_your_design",
            () => AsyncNetClient.Socket.Send_CustomHouseRevert(_world)
        );

        _contentScroller.Content = grid;
    }

    private static void AddMenuButton(
        MyraGrid grid,
        int row,
        int column,
        string labelKey,
        string tooltipKey,
        Action onClick,
        bool danger = false
    )
    {
        var button = new MyraButton(TazLang.Get(labelKey), onClick)
        {
            Tooltip = TazLang.Get(tooltipKey),
            Width = MENU_BUTTON_WIDTH
        };

        if (danger)
            MyraStyle.ApplyButtonDangerStyle(button);

        grid.AddWidget(button, row, column);
    }

    private void AddCategoryHeader(int categoryIndex)
    {
        var backButton = new MyraButton(
            TazLang.Get("house_customization_back"),
            GoBackToCategories
        );
        _contentHeader.Widgets.Add(backButton);
        _contentHeader.Widgets.Add(
            new MyraLabel(
                string.Format(TazLang.Get("house_customization_category"), categoryIndex),
                MyraLabel.TextStyle.P
            )
        );
    }

    private void AddRoofControls()
    {
        _roofLevelLabel = new MyraLabel(string.Empty, MyraLabel.TextStyle.P);
        _roofDownButton = new MyraButton("-", () => AdjustRoofZ(-1))
        {
            Tooltip = TazLang.Get("lower_roof_placement_level")
        };
        _roofUpButton = new MyraButton("+", () => AdjustRoofZ(1))
        {
            Tooltip = TazLang.Get("raise_roof_placement_level")
        };

        _contentHeader.Widgets.Add(_roofLevelLabel);
        _contentHeader.Widgets.Add(_roofDownButton);
        _contentHeader.Widgets.Add(_roofUpButton);
    }

    private void BuildStyleListContent<T>(List<T> items, Func<T, int, Widget?> buildStyleCard)
    {
        var list = new VerticalStackPanel
        {
            Spacing = 2,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        for (int i = 0; i < items.Count; i++)
        {
            Widget? card = buildStyleCard(items[i], i);

            if (card != null)
                list.Widgets.Add(card);
        }

        if (list.Widgets.Count == 0)
            list.Widgets.Add(new MyraLabel(TazLang.Get("house_customization_empty"), MyraLabel.TextStyle.P));

        _contentScroller.Content = list;
    }

    private Widget BuildCategoryGrid<TItem, TCategory>(
        List<TCategory> categories,
        Func<TCategory, ushort> previewGraphic,
        Action<TCategory> onSelect
    )
        where TItem : CustomHouseObject
        where TCategory : CustomHouseObjectCategory<TItem>
    {
        var wrap = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            UniformSizing = false,
            HorizontalSpacing = 4,
            VerticalSpacing = 4
        };

        foreach (TCategory category in categories)
        {
            if (category.Items.Count == 0)
                continue;

            ushort graphic = previewGraphic(category);

            if (graphic == 0)
                continue;

            TCategory capturedCategory = category;
            var button = new MyraButton("", () => onSelect(capturedCategory))
            {
                Content = CreateArtPreview(graphic, CATEGORY_CELL_SIZE),
                Tooltip = string.Format(TazLang.Get("house_customization_category"), category.Index),
                MinWidth = CATEGORY_CELL_SIZE,
                MinHeight = CATEGORY_CELL_SIZE,
                Padding = new Thickness(3),
                Margin = new Thickness(2),
                Background = _cellBackground,
                OverBackground = _cellHoverBackground,
                PressedBackground = _cellHoverBackground
            };

            wrap.Widgets.Add(button);
        }

        if (wrap.Widgets.Count == 0)
            wrap.Widgets.Add(new MyraLabel(TazLang.Get("house_customization_empty"), MyraLabel.TextStyle.P));

        return wrap;
    }

    private WrapPanel BuildVariantRow(
        ushort[] graphics,
        int start,
        int end,
        int styleIndex,
        bool combinedStair = false
    )
    {
        var row = new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            UniformSizing = false,
            HorizontalSpacing = 2,
            VerticalSpacing = 2
        };

        start = Math.Max(0, start);
        end = Math.Min(end, graphics.Length);

        for (int i = start; i < end; i++)
        {
            ushort graphic = graphics[i];

            if (graphic == 0)
                continue;

            row.Widgets.Add(CreateVariantButton(graphic, styleIndex, combinedStair));
        }

        return row;
    }

    private MyraButton CreateVariantButton(ushort graphic, int styleIndex, bool combinedStair)
    {
        var button = new MyraButton("", () => SelectGraphic(graphic, styleIndex, combinedStair))
        {
            Content = CreateArtPreview(graphic, ITEM_CELL_SIZE),
            Tooltip = string.Format(
                TazLang.Get("house_customization_graphic_tooltip"),
                $"0x{graphic:X4}"
            ),
            MinWidth = ITEM_CELL_SIZE,
            MinHeight = ITEM_CELL_SIZE,
            Padding = new Thickness(3),
            Margin = new Thickness(1),
            Background = _cellBackground,
            OverBackground = _cellHoverBackground,
            PressedBackground = _cellHoverBackground
        };

        _selectableCells.Add(new SelectableCell(button, graphic, styleIndex));
        return button;
    }

    private Widget CreateStyleCard(int styleIndex, params Widget[] content)
    {
        var stack = new VerticalStackPanel
        {
            Spacing = 2,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        stack.Widgets.Add(MyraLabel.Hint(string.Format(TazLang.Get("style0"), styleIndex + 1)));

        foreach (Widget widget in content)
            stack.Widgets.Add(widget);

        var card = new Panel
        {
            Background = _cardBackground,
            Border = _cardBorder,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            Margin = new Thickness(0, 2),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        card.Widgets.Add(stack);
        return card;
    }

    private static Widget CreateArtPreview(ushort graphic, int fallbackSize)
    {
        ref readonly SpriteInfo artInfo = ref Client.Game.UO.Arts.GetArt(graphic);

        if (artInfo.Texture == null)
            return new Image { Width = fallbackSize, Height = fallbackSize };

        return new MyraArtTexture(graphic, maxSize: null)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    #endregion

    #region State Updates

    private void RefreshHeaderState()
    {
        foreach (KeyValuePair<CUSTOM_HOUSE_GUMP_STATE, ToggleTextButton> pair in _stateButtons)
            pair.Value.IsToggled = _manager.State == pair.Key;

        _eraseButton.IsToggled = _manager.Erasing;
        _eyedropperButton.IsToggled = _manager.SeekTile;
    }

    private void RefreshFloorState()
    {
        _suppressFloorComboEvents = true;

        try
        {
            _storyCombo.ListView.SelectedIndex = Math.Clamp(
                _manager.CurrentFloor - 1,
                0,
                Math.Max(0, _manager.FloorCount - 1)
            );
            _storyCombo.Tooltip = string.Format(TazLang.Get("go_to_story0"), _manager.CurrentFloor);

            foreach (FloorControls controls in _floorControls)
            {
                controls.VisibilityCombo.ListView.SelectedIndex = Math.Clamp(
                    _manager.FloorVisionState[controls.Story - 1],
                    0,
                    (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_HIDE_ALL
                );
            }
        }
        finally
        {
            _suppressFloorComboEvents = false;
        }
    }

    private void RefreshRoofControls()
    {
        if (_roofLevelLabel == null)
            return;

        _roofLevelLabel.Text = string.Format(
            TazLang.Get("house_customization_roof_level"),
            _manager.RoofZ
        );

        if (_roofDownButton != null)
            _roofDownButton.Enabled = _manager.RoofZ > ROOF_Z_MIN;

        if (_roofUpButton != null)
            _roofUpButton.Enabled = _manager.RoofZ < ROOF_Z_MAX;
    }

    private void RefreshSelectionVisuals()
    {
        foreach (SelectableCell cell in _selectableCells)
        {
            bool selected = cell.Graphic == _manager.SelectedGraphic && cell.StyleIndex == Page;
            cell.Button.Border = selected ? _selectedBorder : null;
            cell.Button.BorderThickness = selected ? new Thickness(2) : new Thickness(0);
        }
    }

    private void RefreshStatus()
    {
        _manager.Components = 0;
        _manager.Fixtures = 0;

        Item foundationItem = _world.Items.Get(_manager.Serial);

        if (
            foundationItem != null
            && _world.HouseManager.TryGetHouse(_manager.Serial, out House house)
        )
        {
            foreach (Multi item in house.Components)
            {
                if (
                    item.IsCustom
                    && (item.State & CUSTOM_HOUSE_MULTI_OBJECT_FLAGS.CHMOF_GENERIC_INTERNAL) == 0
                )
                {
                    CUSTOM_HOUSE_GUMP_STATE state = 0;
                    (int res1, int res2) = _manager.ExistsInList(ref state, item.Graphic);

                    if (res1 != -1 && res2 != -1)
                    {
                        if (
                            state == CUSTOM_HOUSE_GUMP_STATE.CHGS_DOOR
                            || state == CUSTOM_HOUSE_GUMP_STATE.CHGS_FIXTURE
                        )
                        {
                            _manager.Fixtures++;
                        }
                        else
                        {
                            _manager.Components++;
                        }
                    }
                }
            }
        }

        _componentsLabel.Text = string.Format(
            TazLang.Get("house_customization_components"),
            _manager.Components,
            _manager.MaxComponets
        );
        _fixturesLabel.Text = string.Format(
            TazLang.Get("house_customization_fixtures"),
            _manager.Fixtures,
            _manager.MaxFixtures
        );
        _costLabel.Text = string.Format(
            TazLang.Get("house_customization_cost"),
            (_manager.Components + _manager.Fixtures) * 500
        );

        Color danger = MyraTheme.Current.Danger.Text;
        _componentsLabel.TextColor = _manager.Components >= _manager.MaxComponets
            ? danger
            : _defaultTextColor;
        _fixturesLabel.TextColor = _manager.Fixtures >= _manager.MaxFixtures
            ? danger
            : _defaultTextColor;

        string tooltip = Client.Game.UO.FileManager.Clilocs.Translate(
            1061039,
            $"{_manager.MaxComponets}\t{_manager.MaxFixtures}",
            true
        );
        _componentsLabel.Tooltip = tooltip;
        _fixturesLabel.Tooltip = tooltip;
    }

    #endregion

    #region Actions

    private void CommitDesign()
    {
        bool canRequest = _manager.CanRequestCommit(out string message);

        if (message != null)
        {
            GameActions.Print(_world, message, canRequest ? (ushort)0x0035 : (ushort)0x0021);
        }

        if (canRequest)
        {
            AsyncNetClient.Socket.Send_CustomHouseCommit(_world);
        }
    }

    private void SetState(CUSTOM_HOUSE_GUMP_STATE state)
    {
        _manager.Category = -1;
        _manager.State = state;
        Page = 0;
        _manager.SelectedGraphic = 0;
        _manager.CombinedStair = false;
        _manager.Erasing = false;
        _manager.SeekTile = false;
        _world.TargetManager.CancelTarget();
        RefreshView();
    }

    private void EnterCategory(int categoryIndex)
    {
        _manager.Category = categoryIndex;
        Page = 0;
        _manager.SelectedGraphic = 0;
        _manager.CombinedStair = false;
        _manager.Erasing = false;
        _manager.SeekTile = false;
        _world.TargetManager.CancelTarget();
        RefreshView();
    }

    private void GoBackToCategories()
    {
        _manager.Category = -1;
        Page = 0;
        _manager.SelectedGraphic = 0;
        _manager.CombinedStair = false;
        _manager.Erasing = false;
        _manager.SeekTile = false;
        _world.TargetManager.CancelTarget();
        RefreshView();
    }

    private void SelectGraphic(ushort graphic, int styleIndex, bool combinedStair)
    {
        if (graphic == 0)
            return;

        Page = styleIndex;
        _manager.SetTargetMulti();
        _manager.CombinedStair = combinedStair;
        _manager.SelectedGraphic = graphic;
        RefreshView();
    }

    private void ToggleErase()
    {
        if (_manager.Erasing)
        {
            _manager.Erasing = false;
            _manager.SelectedGraphic = 0;
            _manager.CombinedStair = false;
            _world.TargetManager.CancelTarget();
        }
        else
        {
            _manager.SetTargetMulti();
            _manager.Erasing = true;
        }

        RefreshView();
    }

    private void ToggleEyedropper()
    {
        if (_manager.SeekTile)
        {
            _manager.SeekTile = false;
            _manager.SelectedGraphic = 0;
            _manager.CombinedStair = false;
            _world.TargetManager.CancelTarget();
        }
        else
        {
            _manager.SetTargetMulti();
            _manager.SeekTile = true;
        }

        RefreshView();
    }

    private void GoToFloor(int floor)
    {
        _manager.CurrentFloor = floor;
        AsyncNetClient.Socket.Send_CustomHouseGoToFloor(_world, (byte)floor);

        for (int i = 0; i < _manager.FloorVisionState.Length; i++)
            _manager.FloorVisionState[i] = (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_NORMAL;

        RefreshView();
    }

    private void SetFloorVision(int story, int state)
    {
        int index = story - 1;

        if (index < 0 || index >= _manager.FloorVisionState.Length)
            return;

        if (_manager.FloorVisionState[index] == state)
            return;

        _manager.FloorVisionState[index] = state;
        _manager.GenerateFloorPlace();
        RefreshView();
    }

    private void AdjustRoofZ(int delta)
    {
        int roofZ = _manager.RoofZ + delta;

        if (roofZ < ROOF_Z_MIN || roofZ > ROOF_Z_MAX)
            return;

        _manager.RoofZ = roofZ;
        RefreshView();
    }

    private void SwitchToClassicView()
    {
        HouseCustomizationManager manager = _manager;
        int x = X;
        int y = Y;
        int page = Page;

        _switchingView = true;
        Dispose();

        if (ProfileManager.ServerSettings is { } settings)
            settings.UseModernHouseCustomization = false;

        UIManager.Add(new HouseCustomizationGump(_world, manager.Serial, x, y, manager, page));
    }

    private static TCategory? FindCategory<TItem, TCategory>(
        List<TCategory> categories,
        int categoryIndex
    )
        where TItem : CustomHouseObject
        where TCategory : CustomHouseObjectCategory<TItem>
    {
        foreach (TCategory category in categories)
        {
            if (category.Index == categoryIndex)
                return category;
        }

        if (categoryIndex >= 0 && categoryIndex < categories.Count)
            return categories[categoryIndex];

        return null;
    }

    private static string GetVisionStateLabel(int state)
    {
        return state switch
        {
            (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_NORMAL => TazLang.Get(
                "house_customization_visibility_normal"
            ),
            (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_TRANSPARENT_CONTENT => TazLang.Get(
                "house_customization_visibility_transparent_content"
            ),
            (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_HIDE_CONTENT => TazLang.Get(
                "house_customization_visibility_hide_content"
            ),
            (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_TRANSPARENT_FLOOR => TazLang.Get(
                "house_customization_visibility_transparent_floor"
            ),
            (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_HIDE_FLOOR => TazLang.Get(
                "house_customization_visibility_hide_floor"
            ),
            (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_TRANSLUCENT_FLOOR => TazLang.Get(
                "house_customization_visibility_translucent_floor"
            ),
            (int)CUSTOM_HOUSE_FLOOR_VISION_STATE.CHGVS_HIDE_ALL => TazLang.Get(
                "house_customization_visibility_hide_all"
            ),
            _ => TazLang.Get("house_customization_visibility_normal")
        };
    }

    #endregion
}
