#nullable enable

using ClassicUO.Game.Scenes;
using ClassicUO.Input;

namespace ClassicUO.Game.UI.Controls;

/// <summary>
/// A transparent button: it takes mouse input across its bounds and fires the same page switch or
/// activation as <see cref="Button"/>, while drawing nothing but the standard debug outline. Added
/// after other controls in a gump's command order, it sits above them for hit testing.
/// </summary>
public class HitBoxButton : Control
{
    #region Public accessors

    public int ButtonID { get; }

    public ButtonAction ButtonAction { get; set; }

    public int ToPage { get; set; }

    public override ClickPriority Priority => ClickPriority.High;

    #endregion

    #region Ctor

    /// <summary>
    /// Creates a button-shaped hit region.
    /// </summary>
    /// <param name="x">Left edge within the parent.</param>
    /// <param name="y">Top edge within the parent.</param>
    /// <param name="width">Clickable width.</param>
    /// <param name="height">Clickable height.</param>
    /// <param name="buttonID">ID sent on activation.</param>
    /// <param name="action">Whether a click switches the page or activates the button.</param>
    /// <param name="toPage">Page to switch to when <paramref name="action"/> is
    /// <see cref="ButtonAction.SwitchPage"/>.</param>
    public HitBoxButton(int x, int y, int width, int height, int buttonID, ButtonAction action, int toPage)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
        ButtonID = buttonID;
        ButtonAction = action;
        ToPage = toPage;

        CanMove = false;
        AcceptMouseInput = true;
        CanCloseWithEsc = false;
        WantUpdateSize = false;
        IsFromServer = true;
    }

    #endregion

    #region Public methods

    public override void OnMouseUp(int x, int y, MouseButtonType button)
    {
        // A press released away from the control still reaches here; Button ignores that case too.
        if (button != MouseButtonType.Left || !MouseIsOver)
            return;

        if (Client.Game.Scene is GameScene)
        {
            switch (ButtonAction)
            {
                case ButtonAction.SwitchPage:
                    ChangePage(ToPage);
                    break;

                case ButtonAction.Activate:
                    OnButtonClick(ButtonID);
                    break;
            }

            Mouse.LastLeftButtonClickTime = 0;
            Mouse.CancelDoubleClick = true;
        }
    }

    #endregion
}
