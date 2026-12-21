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
        uint confirmedSerial = PendingItemMoveTracker.Instance.ConfirmOldest(PendingMoveStage.Drop);

        if (confirmedSerial != 0)
            ObjectActionQueue.Instance.ClearPendingMove(confirmedSerial);
        else if (itemHold.Dropped)
            ObjectActionQueue.Instance.ClearPendingMove();

        // Only clear a drop that was actually awaiting this acknowledgement. A newer pickup may
        // already be on the cursor by the time the previous drop is acknowledged.
        if (itemHold.Dropped)
        {
            itemHold.Enabled = false;
            itemHold.Dropped = false;
        }
    }
}
