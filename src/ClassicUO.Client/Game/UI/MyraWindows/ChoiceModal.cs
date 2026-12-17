#nullable enable

using System;
using ClassicUO.Configuration;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows;

/// <summary>Which button closed a <see cref="ChoiceModal" /></summary>
public enum ModalChoice
{
    /// <summary>The accented answer, for the one that does the most</summary>
    Primary,

    /// <summary>The second answer</summary>
    Alternate,

    /// <summary>Dismissed; the only answer that means "do nothing"</summary>
    Cancel
}

/// <summary>A dialog for a question whose answer is not yes-or-no</summary>
public class ChoiceModal : ModalDialog
{
    #region Private members

    private readonly Action<ModalChoice> _onClose;
    private readonly string _primaryLabel;
    private readonly string _alternateLabel;
    private readonly string _cancelLabel;

    #endregion

    #region Ctor

    /// <param name="title">Window title bar text, or null for a generic one</param>
    /// <param name="question">Question shown as the body, or null for a generic one</param>
    /// <param name="onClose">Receives the answer the user picked</param>
    /// <param name="primaryLabel">Label for the accented answer</param>
    /// <param name="alternateLabel">Label for the second answer</param>
    /// <param name="cancelLabel">Label for the dismiss button, or null for a generic one</param>
    /// <exception cref="ArgumentNullException">When <paramref name="onClose" /> is null</exception>
    public ChoiceModal(
        string? title,
        string? question,
        Action<ModalChoice> onClose,
        string primaryLabel,
        string alternateLabel,
        string? cancelLabel = null
    ) : base(title)
    {
        ArgumentNullException.ThrowIfNull(onClose);

        _onClose = onClose;
        _primaryLabel = primaryLabel;
        _alternateLabel = alternateLabel;
        _cancelLabel = cancelLabel ?? TazLang.Get("uicommons_cancel");

        SetContent(QuestionLabel(question));
    }

    #endregion

    #region Protected methods

    /// <inheritdoc />
    protected override Widget BuildButtonRow()
    {
        var answers = new HorizontalStackPanel { Spacing = MyraStyle.STANDARD_SPACING };

        answers.Widgets.Add(new MyraButton(_alternateLabel, () => Answer(ModalChoice.Alternate)));
        answers.Widgets.Add(new DangerButton(_primaryLabel, () => Answer(ModalChoice.Primary)));

        return SplitRow(new MyraButton(_cancelLabel, () => Answer(ModalChoice.Cancel)), answers);
    }

    #endregion

    #region Private methods

    /// <summary>Closes the dialog and reports the answer</summary>
    /// <param name="choice">What the user picked</param>
    private void Answer(ModalChoice choice)
    {
        _rootWindow.Close();
        _onClose(choice);
    }

    #endregion
}
