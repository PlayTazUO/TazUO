using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.IO;

namespace ClassicUO.Network.PacketHandlers;

internal static class DropItemAccepted
{
    public static void Receive(World world, ref StackDataReader p)
    {
        if (!world.InGame)
            return;

        ItemHold itemHold = Client.Game.UO.GameCursor.ItemHold;
        uint confirmedSerial = PendingItemMoveTracker.Instance.ConfirmOldestDrop();

        // Only clear a drop that was actually awaiting this acknowledgement. A newer pickup or drop
        // may already be active by the time the previous drop is acknowledged.
        if (confirmedSerial != 0)
        {
            ObjectActionQueue.Instance.ClearPendingMove(confirmedSerial);

            if (itemHold.Dropped && itemHold.Serial == confirmedSerial)
            {
                itemHold.Enabled = false;
                itemHold.Dropped = false;
            }
        }
        else if (itemHold.Dropped)
        {
            ObjectActionQueue.Instance.ClearPendingMove();
            itemHold.Enabled = false;
            itemHold.Dropped = false;
        }
    }
}
