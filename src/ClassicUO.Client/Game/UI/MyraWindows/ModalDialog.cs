#nullable enable

using ClassicUO.Configuration;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using Myra.Graphics2D;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows;

/// <summary>
///     A question with a fixed set of answers: a body, a row of buttons across the bottom, and a frame
///     the user cannot close, minimize or resize. Answering is the only way out, so the callback a
///     subclass holds fires exactly once.
/// </summary>
/// <remarks>
///     Despite the name, nothing is blocked - whatever sits underneath stays live, so an answer has to
///     re-check the state it acts on rather than trust what was true when the dialog opened.
/// </remarks>
public abstract class ModalDialog : MyraControl
{
    /// <summary>Floor on the title bar, so a terse question does not shrink the dialog to a sliver</summary>
    private const int MIN_TITLE_WIDTH = 300;

    /// <param name="title">Window title bar text, or null for a generic one</param>
    protected ModalDialog(string? title) : base(title ?? TazLang.Get("uicommons_modal_title"))
    {
        _rootWindow.TitlePanel.HorizontalAlignment = HorizontalAlignment.Stretch;
        _rootWindow.TitlePanel.VerticalAlignment = VerticalAlignment.Center;
        _rootWindow.TitlePanel.MinWidth = MIN_TITLE_WIDTH;
        _rootWindow.TitleLabelAlignment = HorizontalAlignment.Center;

        _rootWindow.CloseButton.Visible = false;
        _rootWindow.Props.Minimizable = false;
        _rootWindow.Props.Resize.Enabled = false;
    }

    #region Protected methods

    /// <summary>Installs the dialog's body above its buttons</summary>
    /// <param name="body">Widget shown above the button row</param>
    /// <remarks>
    ///     For the subclass constructor to call once it is ready: <see cref="BuildButtonRow" /> reads
    ///     labels and callbacks this constructor has no way to know.
    /// </remarks>
    protected void SetContent(Widget body)
    {
        var content = new VerticalStackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };

        content.Widgets.Add(body);
        content.Widgets.Add(BuildButtonRow());

        _rootWindow.Content = content;
    }

    /// <summary>The dialog's answers, laid out across the bottom</summary>
    /// <returns>The button row</returns>
    protected abstract Widget BuildButtonRow();

    /// <summary>The body of a dialog that asks nothing but a plain question</summary>
    /// <param name="question">Question text, or null for a generic one</param>
    /// <returns>The label</returns>
    protected static MyraLabel QuestionLabel(string? question) =>
        new(question ?? TazLang.Get("uicommons_modal_question"), MyraLabel.TextStyle.H2)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(2, 4, 2, 4)
        };

    /// <summary>A row holding one widget against the left edge and another against the right</summary>
    /// <param name="left">Widget pinned left - by convention the way out that does nothing</param>
    /// <param name="right">Widget pinned right - the answers that act</param>
    /// <returns>The row</returns>
    protected static Grid SplitRow(Widget left, Widget right)
    {
        var row = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };

        row.ColumnsProportions.Add(new Proportion(ProportionType.Auto));
        row.ColumnsProportions.Add(new Proportion(ProportionType.Fill));
        row.ColumnsProportions.Add(new Proportion(ProportionType.Auto));

        row.Widgets.Add(left);
        Grid.SetColumn(left, 0);

        var spacer = new MyraSpacer(1, 4);
        row.Widgets.Add(spacer);
        Grid.SetColumn(spacer, 1);

        row.Widgets.Add(right);
        Grid.SetColumn(right, 2);

        return row;
    }

    #endregion
}
