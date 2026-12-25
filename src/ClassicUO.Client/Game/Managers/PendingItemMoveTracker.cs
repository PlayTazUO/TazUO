#nullable enable

using System.Collections.Generic;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers.Structs;
using ClassicUO.Utility;

namespace ClassicUO.Game.Managers;

/// <summary>
/// Ordered ledger of item moves sent to the server that have not been confirmed or rejected.
/// </summary>
/// <remarks>
/// <see cref="ItemHold"/> only describes the item currently on the cursor, but several moves can
/// be in flight: a drop can be awaiting a response while the player already picked up another item.
/// Reject responses (packet 0x27) carry no serial, so they are matched to the oldest outstanding move
/// here instead of mutating whatever <see cref="ItemHold"/> currently displays. Per-item state lives
/// on <see cref="Item"/>; this ledger only keeps the ordering, drop tombstones, and last held serial.
/// </remarks>
internal sealed class PendingItemMoveTracker
{
    public static PendingItemMoveTracker Instance { get; } = new();

    // Bounds tombstones for servers that resolve drops through item updates and never send 0x29.
    private const int MAX_CONFIRMED_DROPS = 32;

    private readonly List<ItemPendingMove> _moves = new();

    // A placement update can resolve a drop before its serial-less 0x29 arrives; keep the serial
    // briefly so that acknowledgement does not consume the next pending drop instead.
    private readonly Queue<uint> _confirmedDrops = new();
    private readonly object _sync = new();
    private uint _lastHeldSerial;

    private PendingItemMoveTracker() { }

    /// <summary>
    /// Most recent serial sent to the server's cursor, used to recover an item left held server-side
    /// when the client has already cleared its local hold.
    /// </summary>
    public uint LastHeldSerial
    {
        get
        {
            lock (_sync)
                return _lastHeldSerial;
        }
    }

    /// <summary>
    /// Whether any sent move is still awaiting a confirm or reject response.
    /// </summary>
    public bool HasPending
    {
        get
        {
            lock (_sync)
                return _moves.Count > 0;
        }
    }

    /// <summary>
    /// Record a pickup request sent to the server.
    /// </summary>
    /// <param name="serial">Serial of the picked up item.</param>
    /// <param name="source">Snapshot of the item before the pickup, when known.</param>
    public void RecordPickup(uint serial, ItemMoveSource? source)
    {
        if (!SerialHelper.IsValid(serial))
            return;

        lock (_sync)
        {
            Item item = ResolveItem(serial, source);
            uint previousHeldSerial = _lastHeldSerial;
            _lastHeldSerial = serial;

            for (int i = item.PendingMoves.Count - 1; i >= 0; i--)
            {
                ItemPendingMove existing = item.PendingMoves[i];

                if (existing.Stage == PendingMoveStage.Pickup)
                {
                    existing.Source = source;
                    return;
                }
            }

            _moves.Add(item.AddPendingMove(PendingMoveStage.Pickup, source, previousHeldSerial));
        }
    }

    /// <summary>
    /// Mark the pending move for <paramref name="serial"/> as a drop or equip, or add a new entry
    /// when no compatible earlier stage exists for the serial.
    /// </summary>
    /// <param name="serial">Serial of the moved item.</param>
    /// <param name="source">Snapshot of the item, when known.</param>
    /// <param name="stage">Stage the item is now in.</param>
    public void RecordStage(uint serial, ItemMoveSource? source, PendingMoveStage stage)
    {
        if (!SerialHelper.IsValid(serial) || stage == PendingMoveStage.Pickup)
            return;

        lock (_sync)
        {
            Item item = ResolveItem(serial, source);
            _lastHeldSerial = serial;

            for (int i = item.PendingMoves.Count - 1; i >= 0; i--)
            {
                ItemPendingMove existing = item.PendingMoves[i];

                if (existing.Stage == stage || existing.Stage == PendingMoveStage.Pickup)
                {
                    existing.Stage = stage;
                    return;
                }
            }

            _moves.Add(item.AddPendingMove(stage, source));
        }
    }

    /// <summary>
    /// Record an automatic recovery drop sent for an item the server still holds on its cursor.
    /// </summary>
    /// <param name="serial">Serial sent with the drop request.</param>
    public void RecordRecoveryDrop(uint serial)
    {
        if (!SerialHelper.IsValid(serial))
            return;

        lock (_sync)
        {
            Item item = ResolveItem(serial, null);
            AddRecoveryDrop(item);
        }
    }

    /// <summary>
    /// Record an automatic recovery drop for a specific item.
    /// </summary>
    /// <param name="item">Item the server still holds on its cursor.</param>
    public void RecordRecoveryDrop(Item item)
    {
        if (item == null || !SerialHelper.IsValid(item.Serial))
            return;

        lock (_sync)
            AddRecoveryDrop(item);
    }

    /// <summary>
    /// Remove and return the oldest outstanding move.
    /// </summary>
    /// <returns>The oldest move, or null when no moves are pending.</returns>
    public ItemPendingMove? TakeOldest()
    {
        lock (_sync)
        {
            if (_moves.Count == 0)
                return null;

            ItemPendingMove move = _moves[0];
            RemoveMoveAt(0);

            if (move.Stage == PendingMoveStage.Pickup)
                _lastHeldSerial = move.PreviousHeldSerial;

            return move;
        }
    }

    /// <summary>
    /// Confirm an item placement observed through an inventory or world update.
    /// </summary>
    /// <param name="serial">Serial of the item that reached its observed location.</param>
    /// <returns>The stage of the pending move that was confirmed, or null if none matched.</returns>
    public PendingMoveStage? ConfirmPlacement(uint serial)
    {
        if (!SerialHelper.IsValid(serial))
            return null;

        lock (_sync)
        {
            int index = FindPlacementIndex(serial);

            if (index < 0)
            {
                if (_lastHeldSerial == serial)
                    _lastHeldSerial = 0;

                return null;
            }

            ItemPendingMove confirmed = _moves[index];
            RemoveMoveAt(index);

            if (confirmed.Stage == PendingMoveStage.Drop)
                RememberConfirmedDrop(serial);

            if (_lastHeldSerial == serial)
                _lastHeldSerial = 0;

            return confirmed.Stage;
        }
    }

    /// <summary>
    /// Confirm the oldest pending move for <paramref name="serial"/> at <paramref name="stage"/>.
    /// </summary>
    /// <param name="serial">Serial of the moved item.</param>
    /// <param name="stage">Stage the confirm packet refers to.</param>
    /// <returns>True when a matching move was removed.</returns>
    public bool ConfirmStage(uint serial, PendingMoveStage stage)
    {
        if (!SerialHelper.IsValid(serial))
            return false;

        lock (_sync)
        {
            for (int i = 0; i < _moves.Count; i++)
            {
                if (_moves[i].Serial != serial || _moves[i].Stage != stage)
                    continue;

                RemoveMoveAt(i);

                if (stage == PendingMoveStage.Drop)
                    RememberConfirmedDrop(serial);

                if (_lastHeldSerial == serial)
                    _lastHeldSerial = 0;

                return true;
            }

            return false;
        }
    }

    /// <summary>
    /// Confirm every pending move for <paramref name="serial"/>.
    /// </summary>
    /// <param name="serial">Serial of the item that was resolved.</param>
    public void Confirm(uint serial)
    {
        if (!SerialHelper.IsValid(serial))
            return;

        lock (_sync)
        {
            bool removedDrop = false;

            for (int i = _moves.Count - 1; i >= 0; i--)
            {
                if (_moves[i].Serial != serial)
                    continue;

                if (_moves[i].Stage == PendingMoveStage.Drop)
                    removedDrop = true;

                RemoveMoveAt(i);
            }

            if (removedDrop)
                RememberConfirmedDrop(serial);

            if (_lastHeldSerial == serial)
                _lastHeldSerial = 0;
        }
    }

    /// <summary>
    /// Consume the response to a serial-less drop acknowledgement (packet 0x29).
    /// </summary>
    /// <returns>Serial of the acknowledged drop, or zero when no drop was pending.</returns>
    public uint ConfirmOldestDrop()
    {
        lock (_sync)
        {
            if (_confirmedDrops.Count > 0)
            {
                uint placedSerial = _confirmedDrops.Dequeue();

                if (_lastHeldSerial == placedSerial)
                    _lastHeldSerial = 0;

                return placedSerial;
            }

            for (int i = 0; i < _moves.Count; i++)
            {
                if (_moves[i].Stage != PendingMoveStage.Drop)
                    continue;

                uint serial = _moves[i].Serial;
                RemoveMoveAt(i);

                if (_lastHeldSerial == serial)
                    _lastHeldSerial = 0;

                return serial;
            }

            return 0;
        }
    }

    /// <summary>
    /// Forget all pending moves, such as when the world is unloaded.
    /// </summary>
    public void Clear()
    {
        lock (_sync)
        {
            for (int i = 0; i < _moves.Count; i++)
                _moves[i].Item.ClearPendingMoves();

            _moves.Clear();
            _confirmedDrops.Clear();
            _lastHeldSerial = 0;
        }
    }

    private Item ResolveItem(uint serial, ItemMoveSource? source)
    {
        if (source is { Item: { } sourceItem } && sourceItem.Serial == serial)
            return sourceItem;

        for (int i = _moves.Count - 1; i >= 0; i--)
            if (_moves[i].Serial == serial)
                return _moves[i].Item;

        World world = World.Instance;
        Item? item = world != null ? world.Items.Get(serial) : null;

        return item ?? new Item(world) { Serial = serial };
    }

    private int FindPlacementIndex(uint serial)
    {
        for (int i = 0; i < _moves.Count; i++)
        {
            if (_moves[i].Serial == serial && _moves[i].Stage != PendingMoveStage.Equip)
                return i;
        }

        for (int i = 0; i < _moves.Count; i++)
        {
            if (_moves[i].Serial == serial && _moves[i].Stage == PendingMoveStage.Equip)
                return i;
        }

        return -1;
    }

    private void RemoveMoveAt(int index)
    {
        ItemPendingMove move = _moves[index];
        _moves.RemoveAt(index);
        move.Item.RemovePendingMove(move);
    }

    private void AddRecoveryDrop(Item item)
    {
        _lastHeldSerial = item.Serial;
        _moves.Add(item.AddPendingMove(PendingMoveStage.Drop, null));
    }

    private void RememberConfirmedDrop(uint serial)
    {
        if (_confirmedDrops.Count >= MAX_CONFIRMED_DROPS)
            _confirmedDrops.Dequeue();

        _confirmedDrops.Enqueue(serial);
    }
}
