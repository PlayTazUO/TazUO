#nullable enable

using System;
using ClassicUO.Game.UI.MyraWindows.Theme;
using FontStashSharp;
using Myra.Graphics2D;
using Myra.Graphics2D.Brushes;

namespace ClassicUO.Game.UI.MyraWindows.Widgets;

/// <summary>A button for an action that destroys something, painted from the palette in force</summary>
/// <remarks>Reads the palette as it builds, so a theme change wants the window rebuilt</remarks>
public class DangerButton : MyraButton
{
    /// <summary>Depth of the underline that marks the button out from an ordinary one</summary>
    private const int ACCENT_THICKNESS = 3;

    /// <param name="text">Button label</param>
    /// <param name="onClick">Raised when the button is clicked</param>
    /// <param name="style">Label text style</param>
    /// <param name="labelFont">Font for the label, or null for the UI font</param>
    public DangerButton(
        string text,
        Action? onClick = null,
        MyraLabel.TextStyle style = MyraLabel.TextStyle.P,
        SpriteFontBase? labelFont = null
    ) : base(text, onClick, style, labelFont)
    {
        MyraPalette.DangerColors danger = MyraTheme.Current.Danger;

        BorderThickness = new Thickness(0, 0, 0, ACCENT_THICKNESS);
        Border = new SolidBrush(danger.ButtonAccent);
        Background = new SolidBrush(danger.ButtonMain);
        OverBackground = new SolidBrush(danger.ButtonHighlight);
    }
}
