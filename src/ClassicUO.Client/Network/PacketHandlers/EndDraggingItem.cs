using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.IO;

namespace ClassicUO.Network.PacketHandlers;

internal static class EndDraggingItem
{
    public static void Receive(World world, ref StackDataReader p)
    {
        if (!world.InGame)
            return;

        uint serial = p.ReadUInt32BE();

        PendingItemMoveTracker.Instance.Confirm(serial);
        ObjectActionQueue.Instance.ClearPendingMove(serial);

        ItemHold itemHold = Client.Game.UO.GameCursor.ItemHold;

        if (itemHold.Serial == serial && (itemHold.Enabled || itemHold.Dropped))
        {
            itemHold.Enabled = false;
            itemHold.Dropped = false;
        }
    }
}
