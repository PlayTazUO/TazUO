#nullable enable

using System.Collections.Generic;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Controls;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.Game.UI.MyraWindows;

namespace ClassicUO.Game.UI;

/// <summary>Finds and disposes bulletin board views and message windows across both UI styles.</summary>
internal static class BulletinBoardViews
{
    /// <summary>Returns the active board view for a serial, or null when none is open.</summary>
    public static IBulletinBoardView? Find(uint serial)
    {
        foreach (IGui gump in UIManager.Gumps)
        {
            if (gump is IBulletinBoardView board && board.LocalSerial == serial && IsActive(gump))
                return board;
        }

        return null;
    }

    /// <summary>Disposes every board view tied to the item serial.</summary>
    public static void DisposeBoards(uint serial)
    {
        List<IBulletinBoardView> boards = Collect(serial);

        foreach (IBulletinBoardView board in boards)
            board.Dispose();
    }

    /// <summary>Removes a deleted message from every open board.</summary>
    public static void RemoveObjectFromBoards(uint messageSerial)
    {
        List<IBulletinBoardView> boards = Collect(null);

        foreach (IBulletinBoardView board in boards)
            board.RemoveBulletinObject(messageSerial);
    }

    /// <summary>Closes any read or compose window showing the given message serial.</summary>
    public static void DisposeMessage(uint messageSerial)
    {
        List<IGui> matches = new();

        foreach (IGui gump in UIManager.Gumps)
        {
            if (!IsActive(gump))
                continue;

            if (gump is BulletinBoardItem item && item.MessageSerial == messageSerial)
                matches.Add(item);
            else if (gump is BulletinBoardMessageWindow window && window.MessageSerial == messageSerial)
                matches.Add(window);
        }

        foreach (IGui gump in matches)
            gump.Dispose();
    }

    private static List<IBulletinBoardView> Collect(uint? serial)
    {
        List<IBulletinBoardView> boards = new();

        foreach (IGui gump in UIManager.Gumps)
        {
            if (gump is IBulletinBoardView board && (!serial.HasValue || board.LocalSerial == serial.Value) && IsActive(gump))
                boards.Add(board);
        }

        return boards;
    }

    private static bool IsActive(IGui gump) => !gump.IsDisposed && gump is not MyraControl { IsClosing: true };
}
