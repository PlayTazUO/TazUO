using System;
using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Managers.Structs;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.IO;
using ClassicUO.Utility.Logging;

namespace ClassicUO.Network.PacketHandlers;

/// <summary>
///     Reason byte the server sends with a rejected item move (packet 0x27).
///     <see cref="EmptyMessageOnClient" /> and anything above it produce no client-side message.
/// </summary>
internal enum RejectMoveItemReason : byte
{
    /// <summary>The item cannot be lifted at all.</summary>
    CannotLiftItem = 0,

    /// <summary>The item is too far away to reach.</summary>
    OutOfRange = 1,

    /// <summary>Line of sight to the item is blocked.</summary>
    OutOfSight = 2,

    /// <summary>The item belongs to someone else.</summary>
    BelongsToAnother = 3,

    /// <summary>Something is already being held on the cursor.</summary>
    AlreadyHoldingSomething = 4,

    /// <summary>Rejected without a reason to display; the client shows nothing.</summary>
    EmptyMessageOnClient = 5
}

internal static class DenyMoveItem
{
    public static void Receive(World world, ref StackDataReader p)
    {
        if (!world.InGame)
            return;

        ItemHold itemHold = Client.Game.UO.GameCursor.ItemHold;
        PendingItemMove pending = PendingItemMoveTracker.Instance.TakeOldest();

        uint deniedSerial = 0;
        bool deniedCurrentHold = false;
        bool hasPendingMove = false;
        ItemMoveSource pendingMove = default;

        if (pending != null)
        {
            deniedSerial = pending.Serial;
            deniedCurrentHold =
                itemHold.Serial == deniedSerial && (itemHold.Enabled || itemHold.Dropped);

            if (!deniedCurrentHold && pending.Source.HasValue)
            {
                pendingMove = pending.Source.Value;
                hasPendingMove = true;
            }
        }
        else
        {
            Item firstItem = world.Items.Get(itemHold.Serial);
            bool itemHoldDenial =
                itemHold.Enabled
                || (itemHold.Dropped && (firstItem == null || !firstItem.AllowedToDraw));

            if (itemHoldDenial)
            {
                deniedSerial = itemHold.Serial;
                deniedCurrentHold = true;
            }
            else if (ObjectActionQueue.Instance.TryGetPendingMove(out pendingMove))
            {
                deniedSerial = pendingMove.Serial;
                hasPendingMove = true;
            }
        }

        // The server refused this item, so drop any later queued moves for it instead of
        // retrying against an item the client no longer knows the state of.
        ObjectActionQueue.Instance.CancelMovesFor(deniedSerial);

        if (deniedCurrentHold)
        {
            RestoreHeldItem(world, itemHold, deniedSerial);
        }
        else if (hasPendingMove)
        {
            if (world.ObjectToRemove == deniedSerial)
                world.ObjectToRemove = 0;

            pendingMove.Restore(world);
        }
        else if (pending == null)
        {
            Log.Warn("There was a problem with ItemHold object. It was cleared before :|");
        }

        if (SerialHelper.IsValid(deniedSerial))
            UIManager.GetGump<SplitMenuGump>(deniedSerial)?.Dispose();

        ObjectActionQueue.Instance.ClearPendingMove(deniedSerial);

        // Actually RejectMoveItemReason
        byte rejectReason = p.ReadUInt8();

        if (rejectReason < 5)
            world.MessageManager.HandleMessage(
                null,
                ServerErrorMessages.GetError(p[0], rejectReason),
                string.Empty,
                0x03b2,
                MessageType.System,
                3,
                TextType.SYSTEM
            );

        TryRecoverStuckCursor(world, itemHold, rejectReason);
    }

    private static void RestoreHeldItem(World world, ItemHold itemHold, uint deniedSerial)
    {
        if (world.ObjectToRemove == deniedSerial)
            world.ObjectToRemove = 0;

        if (SerialHelper.IsValid(itemHold.Serial) && itemHold.Graphic != 0xFFFF)
        {
            if (!itemHold.UpdatedInWorld)
            {
                if (itemHold.Layer == Layer.Invalid && SerialHelper.IsValid(itemHold.Container))
                {
                    // Server should send an UpdateContainedItem after this packet.
                    Console.WriteLine("=== DENY === ADD TO CONTAINER");

                    Helpers.ItemHelpers.AddItemToContainer(
                        world,
                        itemHold.Serial,
                        itemHold.Graphic,
                        itemHold.TotalAmount,
                        itemHold.X,
                        itemHold.Y,
                        itemHold.Hue,
                        itemHold.Container
                    );

                    UIManager.GetGump<ContainerGump>(itemHold.Container)?.RequestUpdateContents();
                }
                else
                {
                    Item item = world.GetOrCreateItem(itemHold.Serial);

                    item.Graphic = itemHold.Graphic;
                    item.Hue = itemHold.Hue;
                    item.Amount = itemHold.TotalAmount;
                    item.Flags = itemHold.Flags;
                    item.Layer = itemHold.Layer;
                    item.X = itemHold.X;
                    item.Y = itemHold.Y;
                    item.Z = itemHold.Z;
                    item.CheckGraphicChange();

                    Entity container = world.Get(itemHold.Container);

                    if (container != null)
                    {
                        if (SerialHelper.IsMobile(container.Serial))
                        {
                            Console.WriteLine("=== DENY === ADD TO PAPERDOLL");

                            world.RemoveItemFromContainer(item);
                            container.PushToBack(item);
                            item.Container = container.Serial;

                            UIManager.GetGump<PaperDollGump>(item.Container)?.RequestUpdateContents();
                            UIManager.GetGump<ModernPaperdoll>(item.Container)?.RequestUpdateContents();
                        }
                        else
                        {
                            Console.WriteLine("=== DENY === SOMETHING WRONG");

                            world.RemoveItem(item, true);
                        }
                    }
                    else
                    {
                        Console.WriteLine("=== DENY === ADD TO TERRAIN");

                        world.RemoveItemFromContainer(item);

                        item.SetInWorldTile(item.X, item.Y, item.Z);
                    }
                }
            }
        }
        else
            Log.Error($"Wrong data: serial = {itemHold.Serial:X8}  -  graphic = {itemHold.Graphic:X4}");

        itemHold.Clear();
    }

    private static void TryRecoverStuckCursor(World world, ItemHold itemHold, byte rejectReason)
    {
        if (rejectReason != (byte)RejectMoveItemReason.AlreadyHoldingSomething)
            return;

        if (itemHold.Enabled || itemHold.Dropped || PendingItemMoveTracker.Instance.HasPending)
            return;

        uint heldSerial = PendingItemMoveTracker.Instance.LastHeldSerial;
        Item backpack = world.Player?.Backpack;

        if (heldSerial == 0 || backpack == null)
            return;

        GameActions.RecoverStuckCursorItem(heldSerial, backpack.Serial);
    }
}
