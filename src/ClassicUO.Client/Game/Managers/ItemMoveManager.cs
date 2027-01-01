#nullable enable

using System;
using System.Collections.Generic;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers.Structs;
using ClassicUO.Network;
using ClassicUO.Utility;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.Managers;

/// <summary>Stage of an item move sent to the server.</summary>
internal enum PendingMoveStage
{
    /// <summary>Pickup request sent; item is on the server's cursor.</summary>
    Pickup,

    /// <summary>Drop request sent; awaiting confirmation or rejection.</summary>
    Drop,

    /// <summary>Equip request sent; awaiting confirmation or rejection.</summary>
    Equip
}

/// <summary>A sent item move awaiting a confirm or reject response.</summary>
internal sealed class PendingItemMove
{
    /// <summary>Create a pending move entry.</summary>
    /// <param name="serial">Serial of the moved item.</param>
    /// <param name="stage">Stage the move is currently in.</param>
    /// <param name="source">Snapshot before the move, when known.</param>
    /// <param name="sequence">Send order of this move.</param>
    /// <param name="previousHeldSerial">Server-held serial before a pickup, restored if rejected.</param>
    public PendingItemMove(
        uint serial,
        PendingMoveStage stage,
        ItemMoveSource? source,
        long sequence,
        uint previousHeldSerial = 0,
        uint destination = 0,
        ushort destinationAmount = 0,
        uint destinationContainer = 0,
        ushort sourceGraphic = 0,
        ushort movedAmount = 0,
        PendingMergeCandidate[]? mergeCandidates = null,
        bool mergeCandidatesTruncated = false
    )
    {
        Serial = serial;
        Stage = stage;
        Source = source;
        Sequence = sequence;
        PreviousHeldSerial = previousHeldSerial;
        Destination = destination;
        DestinationAmount = destinationAmount;
        DestinationContainer = destinationContainer;
        SourceGraphic = sourceGraphic;
        MovedAmount = movedAmount;
        MergeCandidates = mergeCandidates;
        MergeCandidatesTruncated = mergeCandidatesTruncated;
        CreatedAt = Environment.TickCount64;
    }

    /// <summary>Serial of the moved item.</summary>
    public uint Serial { get; }

    /// <summary>Send order of this move, oldest first.</summary>
    public long Sequence { get; }

    /// <summary>Stage the move is currently in.</summary>
    public PendingMoveStage Stage { get; set; }

    /// <summary>Snapshot before the move, when known.</summary>
    public ItemMoveSource? Source { get; set; }

    /// <summary>Server-held serial before this pickup was sent, restored if the pickup is rejected.</summary>
    public uint PreviousHeldSerial { get; }

    /// <summary>Target item serial for a stack merge drop, if any.</summary>
    public uint Destination { get; set; }

    /// <summary>Target stack amount before the merge drop; the target must exceed it to confirm.</summary>
    public ushort DestinationAmount { get; set; }

    /// <summary>Container serial for a drop, used to confirm server-side auto-stacking.</summary>
    public uint DestinationContainer { get; set; }

    /// <summary>Graphic of the moved item, used to match an auto-stack target in the destination container.</summary>
    public ushort SourceGraphic { get; set; }

    /// <summary>Amount carried by the drop request, used to validate an auto-stack target not known to the client.</summary>
    public ushort MovedAmount { get; set; }

    /// <summary>Known matching stacks in the destination container at drop time, with their pre-drop amounts.</summary>
    public PendingMergeCandidate[]? MergeCandidates { get; set; }

    /// <summary>Whether more matching stacks existed than <see cref="MergeCandidates" /> captured.</summary>
    public bool MergeCandidatesTruncated { get; set; }

    /// <summary>Monotonic timestamp when the move was last sent, used to expire unanswered ledger entries.</summary>
    public long CreatedAt { get; set; }
}

/// <summary>A stack in the destination container that a server-side auto-merge could target.</summary>
internal readonly struct PendingMergeCandidate
{
    public PendingMergeCandidate(uint serial, ushort amount)
    {
        Serial = serial;
        Amount = amount;
    }

    public uint Serial { get; }
    public ushort Amount { get; }
}

/// <summary>
/// Owns the cursor item and the ordered ledger of item moves sent to the server.
/// </summary>
/// <remarks>
/// Several moves can be in flight: a drop can await a response while another item is already on
/// the cursor. Rejections (packet 0x27) carry no serial and drop acknowledgements are serial-less,
/// so they resolve against this ledger oldest-first. All hold, pickup, drop and equip transitions
/// go through this manager.
/// </remarks>
internal sealed class ItemMoveManager
{
    public static ItemMoveManager Instance { get; } = new();

    // Bounds tombstones for servers that resolve drops through item updates and never send 0x29.
    private const int MAX_CONFIRMED_DROPS = 32;

    // Bound silently unanswered moves so a later rejection cannot restore a stale ghost item.
    private const long MAX_PENDING_MOVE_AGE_MS = 30_000;
    private const int MAX_MERGE_CANDIDATES = 16;

    private readonly List<PendingItemMove> _moves = new();

    // A placement update can resolve a drop before its serial-less 0x29 arrives; keep the serial
    // and send order briefly so that acknowledgement resolves the matching drop instead.
    private readonly List<ConfirmedDrop> _confirmedDrops = new();
    private long _nextSequence;
    private uint _lastHeldSerial;

    private ItemMoveManager() { }

    /// <summary>Item currently shown on the cursor, including its pre-move snapshot.</summary>
    public ItemHold Hold { get; } = new();

    /// <summary>Whether the current hold's pickup packet was sent to the server.</summary>
    public bool IsHoldPickupSent { get; private set; }

    /// <summary>Whether the current hold's drop or equip packet is awaiting a response.</summary>
    public bool IsHoldDropped { get; private set; }

    /// <summary>Whether an item update for the current hold has arrived since pickup.</summary>
    public bool HoldUpdatedInWorld { get; private set; }

    /// <summary>Whether any sent move is still awaiting a confirm or reject response.</summary>
    public bool HasPending => _moves.Count > 0;

    /// <summary>
    /// Most recent serial sent to the server's cursor, used to recover an item left held server-side
    /// when the client has already cleared its local hold.
    /// </summary>
    public uint LastHeldSerial => _lastHeldSerial;

    /// <summary>Whether <paramref name="serial"/> is the item currently on the cursor.</summary>
    /// <param name="serial">Item serial to check.</param>
    /// <returns>True when the enabled hold is for <paramref name="serial"/>.</returns>
    public bool IsHolding(uint serial) => Hold.Enabled && Hold.Serial == serial;

    /// <summary>Whether <paramref name="serial"/> has an unconfirmed move.</summary>
    /// <param name="serial">Item serial to check.</param>
    /// <returns>True when at least one pending move targets <paramref name="serial"/>.</returns>
    public bool HasPendingMove(uint serial)
    {
        for (int i = 0; i < _moves.Count; i++)
            if (_moves[i].Serial == serial)
                return true;

        return false;
    }

    /// <summary>Put an item on the cursor without sending a pickup.</summary>
    /// <param name="item">Item to display on the cursor.</param>
    /// <param name="amount">Stack amount being held.</param>
    /// <param name="offset">Mouse offset within the item graphic.</param>
    /// <param name="isGump">Whether the displayed graphic comes from the gump atlas.</param>
    public void HoldItem(Item item, ushort amount, Point? offset = null, bool isGump = false)
    {
        Hold.Clear();
        Hold.Set(item, amount, offset);
        Hold.IsGumpTexture = isGump;

        IsHoldPickupSent = false;
        IsHoldDropped = false;
        HoldUpdatedInWorld = false;
    }

    /// <summary>Clear the cursor item and its move state.</summary>
    public void ClearHold()
    {
        Hold.Clear();

        IsHoldPickupSent = false;
        IsHoldDropped = false;
        HoldUpdatedInWorld = false;
    }

    /// <summary>Clear the cursor item and every pending move, such as when the world unloads.</summary>
    public void Reset()
    {
        _moves.Clear();
        _confirmedDrops.Clear();
        _nextSequence = 0;
        _lastHeldSerial = 0;
        ClearHold();
    }

    /// <summary>Snapshot the current hold's pre-move location.</summary>
    /// <returns>Snapshot suitable for restoring the item if the server rejects the move.</returns>
    public ItemMoveSource HoldSource() => Hold.ToMoveSource();

    /// <summary>Send a pickup request and record it when the packet is queued.</summary>
    /// <param name="serial">Item serial to lift.</param>
    /// <param name="amount">Stack amount to lift.</param>
    /// <param name="source">Snapshot before pickup, when known.</param>
    /// <returns>True when the packet was queued for sending.</returns>
    public bool SendPickup(uint serial, ushort amount, ItemMoveSource? source = null)
    {
        if (!AsyncNetClient.Socket.Send_PickUpRequest(serial, amount))
            return false;

        if (IsHolding(serial))
            IsHoldPickupSent = true;

        RecordPickup(serial, source, amount);
        return true;
    }

    /// <summary>Send a drop request, mark the held item dropped, and record the move when sent.</summary>
    /// <param name="serial">Item serial being dropped.</param>
    /// <param name="x">Target X coordinate.</param>
    /// <param name="y">Target Y coordinate.</param>
    /// <param name="z">Target Z coordinate.</param>
    /// <param name="container">Target container or ground tile serial.</param>
    /// <param name="source">Snapshot before the move, when known.</param>
    /// <returns>True when the packet was queued for sending.</returns>
    public bool SendDrop(uint serial, int x, int y, int z, uint container, ItemMoveSource? source = null)
    {
        bool sent =
            Client.Game.UO.Version >= ClientVersion.CV_6017
                ? AsyncNetClient.Socket.Send_DropRequest(
                    serial,
                    (ushort)x,
                    (ushort)y,
                    (sbyte)z,
                    0,
                    container
                )
                : AsyncNetClient.Socket.Send_DropRequest_Old(
                    serial,
                    (ushort)x,
                    (ushort)y,
                    (sbyte)z,
                    container
                );

        if (!sent)
            return false;

        if (!source.HasValue && Hold.Serial == serial && Hold.Graphic != 0xFFFF)
            source = Hold.ToMoveSource();

        MarkHoldDropped(serial);

        uint mergeTarget = 0;
        ushort mergeTargetAmount = 0;
        uint destinationContainer = 0;
        PendingMergeCandidate[]? mergeCandidates = null;
        bool mergeCandidatesTruncated = false;
        ushort sourceGraphic = source?.Graphic ?? 0;
        ushort movedAmount =
            Hold.Serial == serial && Hold.Amount > 0 ? Hold.Amount : FindPickupAmount(serial);

        if (movedAmount == 0)
            movedAmount = source?.Amount ?? 0;

        if (SerialHelper.IsItem(container) && container != serial && World.Instance?.Items.Get(container) is Item target)
        {
            if (target.ItemData.IsStackable)
            {
                mergeTarget = target.Serial;
                mergeTargetAmount = target.Amount;
            }
            else if (target.ItemData.IsContainer && source.HasValue)
            {
                destinationContainer = target.Serial;
                mergeCandidates = CaptureMergeCandidates(
                    target,
                    sourceGraphic,
                    serial,
                    out mergeCandidatesTruncated
                );
            }
        }

        RecordStage(
            serial,
            source,
            PendingMoveStage.Drop,
            mergeTarget,
            mergeTargetAmount,
            destinationContainer,
            sourceGraphic,
            movedAmount,
            mergeCandidates,
            mergeCandidatesTruncated
        );
        return true;
    }

    /// <summary>Send an equip request, mark the held item dropped, and record the move when sent.</summary>
    /// <param name="serial">Item serial to equip.</param>
    /// <param name="layer">Equipment layer to occupy.</param>
    /// <param name="container">Mobile or container serial to equip onto.</param>
    /// <param name="source">Snapshot before the move, when known.</param>
    /// <returns>True when the packet was queued for sending.</returns>
    public bool SendEquip(uint serial, Layer layer, uint container, ItemMoveSource? source = null)
    {
        if (!AsyncNetClient.Socket.Send_EquipRequest(serial, layer, container))
            return false;

        MarkHoldDropped(serial);
        RecordStage(serial, source, PendingMoveStage.Equip);
        return true;
    }

    /// <summary>Record a pickup request sent to the server.</summary>
    /// <param name="serial">Serial of the picked up item.</param>
    /// <param name="source">Snapshot of the item before the pickup, when known.</param>
    /// <param name="amount">Amount requested by the pickup, when known.</param>
    public void RecordPickup(uint serial, ItemMoveSource? source, ushort amount = 0)
    {
        if (!SerialHelper.IsValid(serial))
            return;

        PruneExpired();

        uint previousHeldSerial = _lastHeldSerial;
        _lastHeldSerial = serial;

        for (int i = _moves.Count - 1; i >= 0; i--)
        {
            PendingItemMove existing = _moves[i];

            if (existing.Serial == serial && existing.Stage == PendingMoveStage.Pickup)
            {
                existing.Source = source;

                if (amount != 0)
                    existing.MovedAmount = amount;

                existing.CreatedAt = Environment.TickCount64;

                return;
            }
        }

        _moves.Add(
            new PendingItemMove(
                serial,
                PendingMoveStage.Pickup,
                source,
                _nextSequence++,
                previousHeldSerial,
                movedAmount: amount
            )
        );
    }

    /// <summary>
    /// Mark the pending move for <paramref name="serial"/> as a drop or equip, or add a new entry
    /// when no compatible earlier stage exists for the serial.
    /// </summary>
    /// <param name="serial">Serial of the moved item.</param>
    /// <param name="source">Snapshot of the item, when known.</param>
    /// <param name="stage">Stage the item is now in.</param>
    /// <param name="destination">Target item serial for a stack merge drop, if any.</param>
    /// <param name="destinationAmount">Target stack amount before the merge drop.</param>
    /// <param name="destinationContainer">Destination container serial for an auto-stack drop.</param>
    /// <param name="sourceGraphic">Graphic of the moved item.</param>
    /// <param name="movedAmount">Amount carried by the drop.</param>
    /// <param name="mergeCandidates">Known matching stacks in the destination container.</param>
    /// <param name="mergeCandidatesTruncated">Whether the candidate capture hit its size limit.</param>
    public void RecordStage(
        uint serial,
        ItemMoveSource? source,
        PendingMoveStage stage,
        uint destination = 0,
        ushort destinationAmount = 0,
        uint destinationContainer = 0,
        ushort sourceGraphic = 0,
        ushort movedAmount = 0,
        PendingMergeCandidate[]? mergeCandidates = null,
        bool mergeCandidatesTruncated = false
    )
    {
        if (!SerialHelper.IsValid(serial) || stage == PendingMoveStage.Pickup)
            return;

        PruneExpired();
        _lastHeldSerial = serial;

        int latestIndex = FindLastIndex(serial);

        if (latestIndex >= 0)
        {
            PendingItemMove latest = _moves[latestIndex];

            if (latest.Stage == stage || latest.Stage == PendingMoveStage.Pickup)
            {
                latest.Stage = stage;

                if (latest.Source is null && source is not null)
                    latest.Source = source;

                latest.Destination = destination;
                latest.DestinationAmount = destinationAmount;
                latest.DestinationContainer = destinationContainer;
                latest.SourceGraphic = sourceGraphic;

                if (movedAmount != 0)
                    latest.MovedAmount = movedAmount;

                latest.MergeCandidates = mergeCandidates;
                latest.MergeCandidatesTruncated = mergeCandidatesTruncated;
                latest.CreatedAt = Environment.TickCount64;

                return;
            }
        }

        _moves.Add(
            new PendingItemMove(
                serial,
                stage,
                source,
                _nextSequence++,
                destination: destination,
                destinationAmount: destinationAmount,
                destinationContainer: destinationContainer,
                sourceGraphic: sourceGraphic,
                movedAmount: movedAmount,
                mergeCandidates: mergeCandidates,
                mergeCandidatesTruncated: mergeCandidatesTruncated
            )
        );
    }

    /// <summary>Remove and return the oldest outstanding move.</summary>
    /// <param name="pickupRejected">
    /// True when the rejection is a pickup conflict, so a promoted entry still restores the
    /// server-held serial that was on the cursor before the failed pickup.
    /// </param>
    /// <returns>The oldest move, or null when no moves are pending.</returns>
    public PendingItemMove? TakeOldest(bool pickupRejected = true)
    {
        PruneExpired();

        if (_moves.Count == 0)
            return null;

        PendingItemMove move = _moves[0];
        _moves.RemoveAt(0);

        if (move.Stage == PendingMoveStage.Pickup || pickupRejected)
            _lastHeldSerial = move.PreviousHeldSerial;

        return move;
    }

    /// <summary>Confirm an item placement observed through an inventory or world update.</summary>
    /// <param name="serial">Serial of the item that reached its observed location.</param>
    /// <returns>The stage of the pending move that was confirmed, or null if none matched.</returns>
    public PendingMoveStage? ConfirmPlacement(uint serial)
    {
        if (!SerialHelper.IsValid(serial))
            return null;

        int index = FindPlacementIndex(serial);

        if (index < 0)
        {
            if (_lastHeldSerial == serial)
                _lastHeldSerial = 0;

            return null;
        }

        PendingItemMove confirmed = _moves[index];
        _moves.RemoveAt(index);

        if (confirmed.Stage == PendingMoveStage.Drop)
            RememberConfirmedDrop(confirmed);

        if (_lastHeldSerial == serial)
            _lastHeldSerial = 0;

        return confirmed.Stage;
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

        for (int i = 0; i < _moves.Count; i++)
        {
            if (_moves[i].Serial != serial || _moves[i].Stage != stage)
                continue;

            PendingItemMove move = _moves[i];
            _moves.RemoveAt(i);

            if (stage == PendingMoveStage.Drop)
                RememberConfirmedDrop(move);

            if (_lastHeldSerial == serial)
                _lastHeldSerial = 0;

            return true;
        }

        return false;
    }

    /// <summary>Confirm every pending move for <paramref name="serial"/>.</summary>
    /// <param name="serial">Serial of the item that was resolved.</param>
    public void Confirm(uint serial)
    {
        if (!SerialHelper.IsValid(serial))
            return;

        for (int i = _moves.Count - 1; i >= 0; i--)
        {
            if (_moves[i].Serial != serial)
                continue;

            PendingItemMove move = _moves[i];
            _moves.RemoveAt(i);

            if (move.Stage == PendingMoveStage.Drop)
                RememberConfirmedDrop(move);
        }

        if (_lastHeldSerial == serial)
            _lastHeldSerial = 0;
    }

    /// <summary>Consume the response to a serial-less drop acknowledgement (packet 0x29).</summary>
    /// <returns>Serial of the acknowledged drop, or zero when no drop was pending.</returns>
    public uint ConfirmOldestDrop()
    {
        int pendingIndex = -1;

        for (int i = 0; i < _moves.Count; i++)
        {
            if (_moves[i].Stage != PendingMoveStage.Drop)
                continue;

            pendingIndex = i;
            break;
        }

        if (
            _confirmedDrops.Count > 0
            && (
                pendingIndex < 0
                || _confirmedDrops[0].Sequence < _moves[pendingIndex].Sequence
            )
        )
        {
            uint placedSerial = _confirmedDrops[0].Serial;
            _confirmedDrops.RemoveAt(0);

            if (_lastHeldSerial == placedSerial)
                _lastHeldSerial = 0;

            return placedSerial;
        }

        if (pendingIndex >= 0)
        {
            uint serial = _moves[pendingIndex].Serial;
            _moves.RemoveAt(pendingIndex);

            if (_lastHeldSerial == serial)
                _lastHeldSerial = 0;

            return serial;
        }

        return 0;
    }

    /// <summary>Resolve the cursor hold state for a received drop acknowledgement.</summary>
    public void HandleDropAccepted()
    {
        uint confirmedSerial = ConfirmOldestDrop();

        if (confirmedSerial != 0)
        {
            if (IsHoldDropped && Hold.Serial == confirmedSerial)
                CompleteHoldDrop();
        }
        else if (IsHoldDropped)
        {
            CompleteHoldDrop();
        }
    }

    /// <summary>Confirm the server ended a drag and clear the matching hold state.</summary>
    /// <param name="serial">Serial named by the end-drag packet.</param>
    public void HandleEndDrag(uint serial)
    {
        Confirm(serial);

        if (Hold.Serial == serial && (Hold.Enabled || IsHoldDropped))
            CompleteHoldDrop();
    }

    /// <summary>Confirm an equip response and clear the matching dropped hold state.</summary>
    /// <param name="serial">Serial named by the equip reply.</param>
    public void HandleEquipConfirmed(uint serial)
    {
        ConfirmStage(serial, PendingMoveStage.Equip);

        if (Hold.Serial == serial && IsHoldDropped)
            CompleteHoldDrop();
    }

    /// <summary>Clear the cursor hold when the server deletes the held item.</summary>
    /// <param name="serial">Serial of the deleted item.</param>
    public void HandleHeldItemDeleted(uint serial)
    {
        if (Hold.Serial != serial)
            return;

        ClearHold();
        Confirm(serial);
    }

    /// <summary>Reconcile the cursor hold and ledger when an item is placed into a container.</summary>
    /// <param name="serial">Serial of the placed item.</param>
    /// <param name="updatedAmount">
    /// Amount carried by the server update, or zero when the insertion came from local rejection recovery.
    /// </param>
    /// <param name="containerSerial">Container named by the server update.</param>
    /// <param name="graphic">Graphic named by the server update.</param>
    public void HandleItemAddedToContainer(
        uint serial,
        ushort updatedAmount = 0,
        uint containerSerial = 0,
        ushort graphic = 0
    )
    {
        if (Hold.Serial == serial && IsHoldDropped)
            ClearHold();

        if (!IsHolding(serial))
            ConfirmPlacement(serial);

        if (!ConfirmMergeTarget(serial, updatedAmount))
            ConfirmContainerMerge(serial, updatedAmount, containerSerial, graphic);
    }

    /// <summary>Confirm a drop that the server auto-stacked into an existing stack in the destination container.</summary>
    /// <param name="targetSerial">Serial of the updated item in the container.</param>
    /// <param name="updatedAmount">New amount of the target stack.</param>
    /// <param name="containerSerial">Container serial named by the update.</param>
    /// <param name="graphic">Graphic of the updated item.</param>
    /// <remarks>
    /// Servers may merge a dropped stack into any matching stack in the container instead of placing the
    /// source item. The source item is then deleted, so without this confirmation its drop stays pending
    /// and a later rejection can restore it as a ghost. Known stacks require amount growth; an unknown
    /// target requires the same graphic and an amount larger than the moved stack.
    /// </remarks>
    public void ConfirmContainerMerge(
        uint targetSerial,
        ushort updatedAmount,
        uint containerSerial,
        ushort graphic
    )
    {
        if (
            !SerialHelper.IsValid(targetSerial)
            || updatedAmount == 0
            || !SerialHelper.IsValid(containerSerial)
            || targetSerial == containerSerial
            || graphic == 0
        )
            return;

        for (int i = 0; i < _moves.Count; i++)
        {
            PendingItemMove move = _moves[i];

            if (
                move.Stage != PendingMoveStage.Drop
                || move.Destination != 0
                || move.DestinationContainer != containerSerial
                || move.SourceGraphic != graphic
            )
                continue;

            bool confirmed = false;
            bool candidateKnown = false;

            if (move.MergeCandidates != null)
            {
                for (int c = 0; c < move.MergeCandidates.Length; c++)
                {
                    PendingMergeCandidate candidate = move.MergeCandidates[c];

                    if (candidate.Serial != targetSerial)
                        continue;

                    candidateKnown = true;
                    confirmed = updatedAmount > candidate.Amount;

                    break;
                }
            }

            if (!candidateKnown)
            {
                if (
                    move.MergeCandidatesTruncated
                    || targetSerial == move.Serial
                    || move.MovedAmount == 0
                    || updatedAmount <= move.MovedAmount
                )
                    continue;

                confirmed = true;
            }

            if (!confirmed)
                continue;

            ResolvePendingMove(i, move);
            return;
        }
    }

    /// <summary>Confirm the oldest drop that merged into <paramref name="targetSerial"/>.</summary>
    /// <param name="targetSerial">Serial of the item updated by the merge.</param>
    /// <param name="updatedAmount">New amount of the target stack.</param>
    /// <remarks>
    /// Only a server update that grows the stack beyond its pre-drop amount proves the merge. Container
    /// refreshes and local rejection restoration pass no increase and must leave the drop pending.
    /// </remarks>
    /// <returns>True when the update resolved a direct-target drop.</returns>
    public bool ConfirmMergeTarget(uint targetSerial, ushort updatedAmount)
    {
        if (!SerialHelper.IsValid(targetSerial) || updatedAmount == 0)
            return false;

        for (int i = 0; i < _moves.Count; i++)
        {
            PendingItemMove move = _moves[i];

            if (
                move.Stage != PendingMoveStage.Drop
                || move.Destination != targetSerial
                || move.DestinationAmount == 0
                || updatedAmount <= move.DestinationAmount
            )
                continue;

            ResolvePendingMove(i, move);
            return true;
        }

        return false;
    }

    /// <summary>Record that an item update arrived for the item on the cursor.</summary>
    public void MarkHoldUpdatedInWorld() => HoldUpdatedInWorld = true;

    /// <summary>Clear the dropped state once the item update resolves it.</summary>
    /// <param name="serial">Serial of the updated item.</param>
    public void CompleteDroppedHold(uint serial)
    {
        if (IsHoldDropped && Hold.Serial == serial)
            CompleteHoldDrop();
    }

    private void MarkHoldDropped(uint serial)
    {
        if (!IsHolding(serial))
            return;

        Hold.Enabled = false;
        IsHoldDropped = true;
    }

    private void CompleteHoldDrop() => ClearHold();

    private void ResolvePendingMove(int index, PendingItemMove move)
    {
        _moves.RemoveAt(index);

        if (move.Stage == PendingMoveStage.Drop)
            RememberConfirmedDrop(move);

        if (Hold.Serial == move.Serial && IsHoldDropped)
            CompleteHoldDrop();

        if (_lastHeldSerial == move.Serial)
            _lastHeldSerial = 0;
    }

    private static PendingMergeCandidate[]? CaptureMergeCandidates(
        Item container,
        ushort graphic,
        uint movedSerial,
        out bool truncated
    )
    {
        truncated = false;

        if (graphic == 0 || container.IsEmpty)
            return null;

        List<PendingMergeCandidate>? candidates = null;

        for (LinkedObject link = container.Items; link != null; link = link.Next)
        {
            if (link is not Item item || item.Serial == movedSerial || item.Graphic != graphic || !item.ItemData.IsStackable)
                continue;

            if (candidates != null && candidates.Count >= MAX_MERGE_CANDIDATES)
            {
                truncated = true;
                break;
            }

            candidates ??= new List<PendingMergeCandidate>(4);
            candidates.Add(new PendingMergeCandidate(item.Serial, item.Amount));
        }

        return candidates?.ToArray();
    }

    private ushort FindPickupAmount(uint serial)
    {
        for (int i = _moves.Count - 1; i >= 0; i--)
        {
            PendingItemMove move = _moves[i];

            if (move.Serial == serial && move.Stage == PendingMoveStage.Pickup && move.MovedAmount != 0)
                return move.MovedAmount;
        }

        return 0;
    }

    private void PruneExpired()
    {
        long now = Environment.TickCount64;

        for (int i = _moves.Count - 1; i >= 0; i--)
        {
            PendingItemMove move = _moves[i];

            if (now - move.CreatedAt < MAX_PENDING_MOVE_AGE_MS)
                continue;

            _moves.RemoveAt(i);

            if (Hold.Serial == move.Serial && IsHoldDropped)
                CompleteHoldDrop();

            if (_lastHeldSerial == move.Serial)
                _lastHeldSerial = 0;
        }

        for (int i = _confirmedDrops.Count - 1; i >= 0; i--)
        {
            if (now - _confirmedDrops[i].CreatedAt >= MAX_PENDING_MOVE_AGE_MS)
                _confirmedDrops.RemoveAt(i);
        }
    }

    private int FindLastIndex(uint serial)
    {
        for (int i = _moves.Count - 1; i >= 0; i--)
            if (_moves[i].Serial == serial)
                return i;

        return -1;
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

    private void RememberConfirmedDrop(PendingItemMove move)
    {
        if (_confirmedDrops.Count >= MAX_CONFIRMED_DROPS)
            _confirmedDrops.RemoveAt(0);

        var confirmed = new ConfirmedDrop(move.Serial, move.Sequence, Environment.TickCount64);
        int index = 0;

        while (index < _confirmedDrops.Count && _confirmedDrops[index].Sequence < confirmed.Sequence)
            index++;

        _confirmedDrops.Insert(index, confirmed);
    }

    private readonly struct ConfirmedDrop
    {
        public ConfirmedDrop(uint serial, long sequence, long createdAt)
        {
            Serial = serial;
            Sequence = sequence;
            CreatedAt = createdAt;
        }

        public uint Serial { get; }
        public long Sequence { get; }
        public long CreatedAt { get; }
    }
}
