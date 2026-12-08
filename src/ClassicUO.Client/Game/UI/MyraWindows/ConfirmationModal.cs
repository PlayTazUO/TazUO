#nullable enable

using System;
using ClassicUO.Configuration;
using ClassicUO.Game.UI.MyraWindows.Widgets;
using Myra.Graphics2D.UI;

namespace ClassicUO.Game.UI.MyraWindows;

/// <summary>
///     A dialog that asks the user to confirm or cancel an action. The answer arrives on the callback:
///     true on confirm, false on cancel.
/// </summary>
public class ConfirmationModal : ModalDialog
{
    #region Private members

    private readonly Action<bool> _onClose;
    private readonly string _confirmButtonLabel;
    private readonly string _cancelButtonLabel;

    #endregion

    #region Ctor

    /// <param name="title">Window title bar text, or null for a generic one</param>
    /// <param name="question">Question shown as the body, or null for a generic one</param>
    /// <param name="onClose">Receives true on confirm, false on cancel</param>
    /// <param name="confirmButtonLabel">Label for the confirm button, or null for a generic one</param>
    /// <param name="cancelButtonLabel">Label for the cancel button, or null for a generic one</param>
    /// <exception cref="ArgumentNullException">When <paramref name="onClose" /> is null</exception>
    public ConfirmationModal(
        string? title,
        string? question,
        Action<bool> onClose,
        string? confirmButtonLabel = null,
        string? cancelButtonLabel = null
    ) : this(title, QuestionLabel(question), onClose, confirmButtonLabel, cancelButtonLabel)
    {
    }

    /// <param name="title">Window title bar text, or null for a generic one</param>
    /// <param name="modalContent">Widget shown as the body, above the button row</param>
    /// <param name="onClose">Receives true on confirm, false on cancel</param>
    /// <param name="confirmButtonLabel">Label for the confirm button, or null for a generic one</param>
    /// <param name="cancelButtonLabel">Label for the cancel button, or null for a generic one</param>
    /// <exception cref="ArgumentNullException">When <paramref name="onClose" /> is null</exception>
    public ConfirmationModal(
        string? title,
        Widget modalContent,
        Action<bool> onClose,
        string? confirmButtonLabel = null,
        string? cancelButtonLabel = null
    ) : base(title)
    {
        ArgumentNullException.ThrowIfNull(onClose);

        _onClose = onClose;
        _confirmButtonLabel = confirmButtonLabel ?? TazLang.Get("uicommons_confirm");
        _cancelButtonLabel = cancelButtonLabel ?? TazLang.Get("uicommons_cancel");

        SetContent(modalContent);
    }

    #endregion

    #region Protected methods

    /// <inheritdoc />
    protected override Widget BuildButtonRow() => SplitRow(
        new MyraButton(_cancelButtonLabel, () => Answer(false)),
        new DangerButton(_confirmButtonLabel, () => Answer(true))
    );

    #endregion

    #region Private methods

    /// <summary>Closes the dialog and reports the answer</summary>
    /// <param name="confirmed">What the user picked</param>
    private void Answer(bool confirmed)
    {
        _rootWindow.Close();
        _onClose(confirmed);
    }

    #endregion
}
