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

        byte rejectReason = p.ReadUInt8();
        ItemMoveManager moveManager = ItemMoveManager.Instance;
        ItemHold itemHold = moveManager.Hold;
        bool pickupRejected = rejectReason == (byte)RejectMoveItemReason.AlreadyHoldingSomething;
        PendingItemMove pending = moveManager.TakeOldest(pickupRejected);

        uint deniedSerial = 0;
        bool deniedCurrentHold = false;
        bool hasPendingMove = false;
        ItemMoveSource pendingMove = default;

        if (pending != null)
        {
            deniedSerial = pending.Serial;
            deniedCurrentHold =
                itemHold.Serial == deniedSerial && (itemHold.Enabled || moveManager.IsHoldDropped);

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
                || (moveManager.IsHoldDropped && (firstItem == null || !firstItem.AllowedToDraw));

            if (itemHoldDenial)
            {
                deniedSerial = itemHold.Serial;
                deniedCurrentHold = true;
            }
        }

        // The server refused this item, so drop any later queued moves for it instead of
        // retrying against an item the client no longer knows the state of.
        ObjectActionQueue.Instance.CancelMovesFor(deniedSerial);

        if (deniedCurrentHold)
        {
            RestoreHeldItem(world, moveManager, deniedSerial);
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

        // Actually RejectMoveItemReason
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

        TryRecoverStuckCursor(world, moveManager, rejectReason);
    }

    private static void RestoreHeldItem(World world, ItemMoveManager moveManager, uint deniedSerial)
    {
        ItemHold itemHold = moveManager.Hold;

        if (world.ObjectToRemove == deniedSerial)
            world.ObjectToRemove = 0;

        if (SerialHelper.IsValid(itemHold.Serial) && itemHold.Graphic != 0xFFFF)
        {
            if (!moveManager.HoldUpdatedInWorld)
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
                        itemHold.Container,
                        fromServerUpdate: false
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

        moveManager.ClearHold();
    }

    private static void TryRecoverStuckCursor(World world, ItemMoveManager moveManager, byte rejectReason)
    {
        if (rejectReason != (byte)RejectMoveItemReason.AlreadyHoldingSomething)
            return;

        if (moveManager.Hold.Enabled || moveManager.IsHoldDropped || moveManager.HasPending)
            return;

        uint heldSerial = moveManager.LastHeldSerial;
        Item backpack = world.Player?.Backpack;

        if (heldSerial == 0 || backpack == null)
            return;

        GameActions.RecoverStuckCursorItem(heldSerial, backpack.Serial);
    }
}
