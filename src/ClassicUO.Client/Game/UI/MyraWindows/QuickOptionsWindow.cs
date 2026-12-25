#nullable enable
using System;
using System.Collections.Generic;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using Microsoft.Xna.Framework;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows;

/// <summary>
/// A reusable, lightweight options window for quick settings that don't warrant a dedicated window.
/// Build it up fluently with <see cref="AddLabel"/>, <see cref="AddCheckbox"/>, <see cref="AddInput"/>,
/// <see cref="AddSlider"/>, <see cref="AddDropdown"/>, <see cref="AddButton"/> and <see cref="AddWidget"/>,
/// each of which appends the appropriate control (wired to a callback) to a vertical stack.
/// The window is shown automatically once constructed.
/// </summary>
public class QuickOptionsWindow : MyraControl
{
    private readonly VerticalStackPanel _stack;
    private readonly List<MyraLabel> _inputLabels = new();
    private readonly List<(MyraLabel Label, Func<string> TextProvider, Func<Color>? ColorProvider)> _statusLines = new();
    private int _labelWidth;

    /// <summary>The window title, also used to match existing instances in <see cref="GetExisting"/>.</summary>
    public string Title { get; }

    /// <summary>
    /// Optional caller-owned state tied to this window instance. Use it to hold form drafts or other
    /// per-window data so values survive control updates while the user is making changes; read it
    /// back through <see cref="GetState{T}"/> or from the instance returned by <see cref="GetExisting"/>.
    /// </summary>
    public object? State { get; set; }

    /// <param name="title">The window title shown in the title bar.</param>
    public QuickOptionsWindow(string title) : base(title)
    {
        Title = title;
        _stack = new VerticalStackPanel { Spacing = MyraStyle.STANDARD_SPACING, Padding = new Thickness(8) };

        SetRootContent(_stack);
        CenterInScreen();
        UIManager.Add(this);
        BringOnTop();
    }

    /// <summary>
    /// Returns an existing, still-open <see cref="QuickOptionsWindow"/> with the given <paramref name="title"/>,
    /// or null if none is open. Useful to focus an existing window instead of opening a duplicate.
    /// </summary>
    public static QuickOptionsWindow? GetExisting(string title)
    {
        foreach (IGui g in UIManager.Gumps)
        {
            if (g is QuickOptionsWindow ow && !ow.IsDisposed && !ow.IsClosing && ow.Title == title)
                return ow;
        }

        return null;
    }

    /// <summary>Returns <see cref="State"/> as <typeparamref name="T"/>, or null when it holds another type.</summary>
    public T? GetState<T>()
        where T : class => State as T;

    /// <summary>Appends a plain text label.</summary>
    public QuickOptionsWindow AddLabel(string text, MyraLabel.TextStyle style = MyraLabel.TextStyle.P)
    {
        _stack.Widgets.Add(new MyraLabel(text, style));
        Refresh();
        return this;
    }

    /// <summary>
    /// Appends a label re-read from the providers every tick, for state that changes while the
    /// window is open, such as a connection status.
    /// </summary>
    /// <param name="textProvider">Produces the current text.</param>
    /// <param name="colorProvider">Produces the current colour; the theme's default when null.</param>
    /// <param name="style">Label style.</param>
    public QuickOptionsWindow AddStatusLabel(
        Func<string> textProvider,
        Func<Color>? colorProvider = null,
        MyraLabel.TextStyle style = MyraLabel.TextStyle.P
    )
    {
        var label = new MyraLabel(textProvider(), style);

        if (colorProvider != null)
            label.TextColor = colorProvider();

        _statusLines.Add((label, textProvider, colorProvider));
        _stack.Widgets.Add(label);
        Refresh();
        return this;
    }

    /// <summary>Appends a labeled checkbox that invokes <paramref name="onChange"/> when toggled.</summary>
    public QuickOptionsWindow AddCheckbox(string label, bool isChecked, Action<bool> onChange, string? tooltip = null)
    {
        _stack.Widgets.Add(MyraCheckButton.CreateWithCallback(isChecked, onChange, label, tooltip));
        Refresh();
        return this;
    }

    /// <summary>Appends a labeled text input that invokes <paramref name="onChange"/> as the user types.</summary>
    /// <param name="configure">Optional hook that receives the created input before its events are wired.</param>
    public QuickOptionsWindow AddInput(
        string label,
        string value,
        Action<string> onChange,
        int width = 200,
        string? tooltip = null,
        Func<char, bool>? inputFilter = null,
        bool isPassword = false,
        Action<MyraInputBox>? configure = null
    )
    {
        var labelWidget = new MyraLabel(label, MyraLabel.TextStyle.P) { Tooltip = tooltip };
        var input = new MyraInputBox { Text = value, Width = width, Tooltip = tooltip };

        // Give every labeled row the same label column width, otherwise rows with a wider input
        // (and WrapPanel's uniform sizing) push their input further right than the others.
        int labelWidth = labelWidget.Measure(new Point(100000, 100000)).X;

        if (labelWidth > _labelWidth)
        {
            _labelWidth = labelWidth;

            foreach (MyraLabel existing in _inputLabels)
                existing.Width = _labelWidth;
        }

        labelWidget.Width = _labelWidth;
        _inputLabels.Add(labelWidget);

        if (inputFilter != null)
            input.InputFilter = inputFilter;

        if (isPassword)
            input.PasswordField = true;

        configure?.Invoke(input);

        input.TextChangedByUser += (_, _) => onChange(input.Text ?? string.Empty);

        var row = new HorizontalStackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        row.Widgets.Add(labelWidget);
        row.Widgets.Add(input);

        _stack.Widgets.Add(row);
        Refresh();
        return this;
    }

    /// <summary>Appends a labeled horizontal slider that invokes <paramref name="onChange"/> as the user drags it.</summary>
    /// <param name="label">Label shown beside the slider.</param>
    /// <param name="minimum">Smallest selectable value.</param>
    /// <param name="maximum">Largest selectable value.</param>
    /// <param name="value">Initial value.</param>
    /// <param name="onChange">Callback invoked with the new value.</param>
    /// <param name="decimalPlaces">Precision to round to; zero keeps whole numbers.</param>
    /// <param name="tooltip">Optional tooltip for the slider.</param>
    public QuickOptionsWindow AddSlider(
        string label,
        float minimum,
        float maximum,
        float value,
        Action<float> onChange,
        int decimalPlaces = 0,
        string? tooltip = null
    )
    {
        HorizontalStackPanel row = LabeledHorizontalSlider.SliderWithLabel(
            label,
            out LabeledHorizontalSlider slider,
            onChange,
            minimum,
            maximum,
            value,
            labelOnLeft: true,
            decimalPlaces: decimalPlaces
        );

        if (tooltip != null)
            slider.Tooltip = tooltip;

        _stack.Widgets.Add(row);
        Refresh();
        return this;
    }

    /// <summary>Appends an arbitrary widget, for layouts the built-in helpers don't cover.</summary>
    public QuickOptionsWindow AddWidget(Widget widget)
    {
        _stack.Widgets.Add(widget);
        Refresh();
        return this;
    }

    /// <summary>Appends a button that invokes <paramref name="onClick"/> when pressed.</summary>
    public QuickOptionsWindow AddButton(string label, Action onClick)
    {
        _stack.Widgets.Add(new MyraButton(label, onClick));
        Refresh();
        return this;
    }

    /// <summary>Appends a labeled dropdown that invokes <paramref name="onChange"/> when the selection changes.</summary>
    public QuickOptionsWindow AddDropdown(string label, string[] items, int selectedIndex, Action<int> onChange, string? tooltip = null)
    {
        if (items == null || items.Length == 0)
            throw new ArgumentException("Items array cannot be null or empty.", nameof(items));

        var row = new HorizontalStackPanel { Spacing = MyraStyle.STANDARD_SPACING, VerticalAlignment = VerticalAlignment.Center };
        row.Widgets.Add(new MyraLabel(label, MyraLabel.TextStyle.P));

#pragma warning disable CS0612, CS0618
        var combo = new ComboView { VerticalAlignment = VerticalAlignment.Center };

        if (tooltip != null)
            combo.Tooltip = tooltip;

        foreach (string item in items)
            combo.Widgets.Add(new Myra.Graphics2D.UI.Label { Text = item });

        if (selectedIndex >= 0 && selectedIndex < items.Length)
            combo.SelectedIndex = selectedIndex;

        combo.SelectedIndexChanged += (_, _) =>
        {
            if (combo.SelectedIndex.HasValue)
                onChange(combo.SelectedIndex.Value);
        };
#pragma warning restore CS0612, CS0618

        row.Widgets.Add(combo);
        _stack.Widgets.Add(row);
        Refresh();
        return this;
    }

    public override void Update()
    {
        base.Update();

        if (IsDisposed)
            return;

        foreach ((MyraLabel label, Func<string> textProvider, Func<Color>? colorProvider) in _statusLines)
        {
            string text = textProvider();

            if (label.Text != text)
                label.Text = text;

            Color? color = colorProvider?.Invoke();

            if (color.HasValue && label.TextColor != color.Value)
                label.TextColor = color.Value;
        }
    }

    private void Refresh()
    {
        ForceSizeUpdate();
        CenterInViewPort();
    }
}
