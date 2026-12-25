#nullable enable

using ClassicUO.Game.Managers;

namespace ClassicUO.Game.UI;

/// <summary>
/// A window that shows a <see cref="BulletinBoardSession"/>; implemented by the classic gump and
/// the modern Myra window.
/// </summary>
public interface IBulletinBoardView : IGui
{
    /// <summary>Board state shared across view switches.</summary>
    BulletinBoardSession Session { get; }

    /// <summary>Adds or replaces a summary row.</summary>
    void AddBulletinObject(uint serial, string poster, string subject, string dateTime);

    /// <summary>Removes the summary row for a deleted message.</summary>
    void RemoveBulletinObject(uint serial);

    /// <summary>Opens a read or compose window for a message.</summary>
    void ShowMessage(BulletinBoardSession.Message message);
}
