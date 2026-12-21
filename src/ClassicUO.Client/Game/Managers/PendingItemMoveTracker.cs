#nullable enable

using System.Collections.Generic;
using ClassicUO.Game.Managers.Structs;
using ClassicUO.Utility;

namespace ClassicUO.Game.Managers;

/// <summary>
/// Stage of an item move sent to the server.
/// </summary>
internal enum PendingMoveStage
{
    Pickup,
    Drop,
    Equip
}

/// <summary>
/// A move that has been sent to the server and is still waiting for a confirm or reject response.
/// </summary>
internal sealed class PendingItemMove
{
    public PendingItemMove(uint serial, ItemMoveSource source, PendingMoveStage stage)
    {
        Serial = serial;
        Source = source;
        Stage = stage;
    }

    public uint Serial { get; }
    public ItemMoveSource Source { get; }
    public PendingMoveStage Stage { get; set; }
}

/// <summary>
/// Ordered ledger of item moves sent to the server that have not been confirmed or rejected.
/// </summary>
/// <remarks>
/// <see cref="ItemHold"/> only describes the item currently on the cursor, but several moves can be
/// in flight: a drop can be awaiting a response while the player already picked up another item.
/// Reject responses (packet 0x27) carry no serial, so they are matched to the oldest outstanding move
/// here instead of mutating whatever <see cref="ItemHold"/> currently displays.
/// </remarks>
internal sealed class PendingItemMoveTracker
{
    public static PendingItemMoveTracker Instance { get; } = new();

    private readonly List<PendingItemMove> _moves = new();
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
    /// <param name="source">Snapshot of the item before the pickup.</param>
    public void RecordPickup(uint serial, ItemMoveSource source)
    {
        if (!SerialHelper.IsValid(serial))
            return;

        lock (_sync)
        {
            _lastHeldSerial = serial;

            _moves.RemoveAll(move => move.Serial == serial);
            _moves.Add(new PendingItemMove(serial, source, PendingMoveStage.Pickup));
        }
    }

    /// <summary>
    /// Mark the pending move for <paramref name="serial"/> as a drop or equip, or add a new entry
    /// when no compatible earlier stage exists for the serial.
    /// </summary>
    /// <param name="serial">Serial of the moved item.</param>
    /// <param name="source">Snapshot of the item, required when adding a new entry.</param>
    /// <param name="stage">Stage the item is now in.</param>
    public void RecordStage(uint serial, ItemMoveSource? source, PendingMoveStage stage)
    {
        if (!SerialHelper.IsValid(serial) || stage == PendingMoveStage.Pickup)
            return;

        lock (_sync)
        {
            _lastHeldSerial = serial;

            int existing = FindLastIndex(serial);
            if (existing >= 0 && (_moves[existing].Stage == stage || _moves[existing].Stage == PendingMoveStage.Pickup))
            {
                _moves[existing].Stage = stage;
                return;
            }

            if (source.HasValue)
                _moves.Add(new PendingItemMove(serial, source.Value, stage));
        }
    }

    /// <summary>
    /// Remove and return the oldest outstanding move.
    /// </summary>
    /// <returns>The oldest move, or null when no moves are pending.</returns>
    public PendingItemMove? TakeOldest()
    {
        lock (_sync)
        {
            if (_moves.Count == 0)
                return null;

            PendingItemMove move = _moves[0];
            _moves.RemoveAt(0);
            return move;
        }
    }

    /// <summary>
    /// Confirm the oldest pending move at <paramref name="stage"/>.
    /// </summary>
    /// <param name="stage">Stage the confirm packet refers to.</param>
    /// <returns>Serial of the confirmed move, or zero when no matching move was pending.</returns>
    public uint ConfirmOldest(PendingMoveStage stage)
    {
        lock (_sync)
        {
            for (int i = 0; i < _moves.Count; i++)
            {
                if (_moves[i].Stage != stage)
                    continue;

                uint serial = _moves[i].Serial;
                _moves.RemoveAt(i);
                if (_lastHeldSerial == serial)
                    _lastHeldSerial = 0;

                return serial;
            }

            return 0;
        }
    }

    /// <summary>
    /// Confirm every pending move for <paramref name="serial"/>.
    /// </summary>
    /// <param name="serial">Serial of the item that reached its destination.</param>
    public void Confirm(uint serial)
    {
        if (!SerialHelper.IsValid(serial))
            return;

        lock (_sync)
        {
            _moves.RemoveAll(move => move.Serial == serial);

            if (_lastHeldSerial == serial)
                _lastHeldSerial = 0;
        }
    }

    /// <summary>
    /// Forget all pending moves, such as when the world is unloaded.
    /// </summary>
    public void Clear()
    {
        lock (_sync)
        {
            _moves.Clear();
            _lastHeldSerial = 0;
        }
    }

    private int FindLastIndex(uint serial)
    {
        for (int i = _moves.Count - 1; i >= 0; i--)
            if (_moves[i].Serial == serial)
                return i;

        return -1;
    }
}
