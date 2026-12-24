using Myra.Events;
using System;
using ClassicUO.Common;
using ClassicUO.Configuration;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows.Widgets;

public class LabeledIntegerInput : Widget
{
    private readonly IntegerInputBox _inputBox;
    private readonly SettingsScope? _scope;
    private string _label;
    private MyraLabel.TextStyle _labelStyle;

    public string Label
    {
        get => _label;
        set
        {
            _label = value;
            BuildJustifyContentNone();
        }
    }

    public MyraLabel.TextStyle LabelStyle
    {
        get => _labelStyle;
        set
        {
            _labelStyle = value;
            BuildJustifyContentNone();
        }
    }

    public int Value { get => _inputBox.Value; set => _inputBox.Value = value; }
    public int? InputBoxMinWidth { get => _inputBox.MinWidth; set => _inputBox.MinWidth = value; }
    public int? InputBoxWidth { get => _inputBox.Width; set => _inputBox.Width = value; }
    public int? InputBoxMaxWidth { get => _inputBox.MaxWidth; set => _inputBox.MaxWidth = value; }
    public int? MinValue { get => _inputBox.MinValue; set => _inputBox.MinValue = value; }
    public int? MaxValue { get => _inputBox.MaxValue; set => _inputBox.MaxValue = value; }

    public LabeledIntegerInput(string label, Accessor<int> backingProperty) : this(label, backingProperty.Get(), backingProperty.Set, scope: backingProperty.Scope) { }

    public LabeledIntegerInput(
        string label,
        int value,
        Action<int> onChanged,
        MyraLabel.TextStyle labelStyle = MyraLabel.TextStyle.P,
        SettingsScope? scope = null
    )
    {
        EnabledChanged += OnEnabledChanged;
        _inputBox = new IntegerInputBox(onChanged) { Value = value };
        _scope = scope;
        _label = label;
        _labelStyle = labelStyle;
        BuildJustifyContentNone();
    }

    private void BuildJustifyContentNone()
    {
        Children.Clear();
        if (!string.IsNullOrWhiteSpace(Label))
            Children.Add(
                SettingScopeBadge.Append(
                    new MyraLabel(Label, _labelStyle)
                    {
                        Margin = new Thickness(0, 0,
                            MyraStyle.STANDARD_SPACING,
                            0
                        )
                    },
                    _scope
                )
            );


        Children.Add(_inputBox);
        ChildrenLayout = new StackPanelLayout(Orientation.Horizontal);
    }

    protected void OnEnabledChanged(object sender, MyraEventArgs e) => _inputBox.Enabled = Enabled;
}
