#nullable enable

using ClassicUO.Game;
using ClassicUO.UnitTests.Fixtures;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Managers.Structs;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Game.Managers;

[Collection(WorldStateCollection.Name)]
public class PendingItemMoveTrackerTest
{
    private const uint FirstItem = 0x40000001;
    private const uint SecondItem = 0x40000002;

    [Fact]
    public void OldestMoveIsReturnedFirst_SoNewerPickupIsNotMistakenForOldDrop()
    {
        PendingItemMoveTracker tracker = PendingItemMoveTracker.Instance;
        tracker.Clear();

        try
        {
            tracker.RecordPickup(FirstItem, Source(FirstItem, 0x40000010));
            tracker.RecordStage(FirstItem, null, PendingMoveStage.Drop);
            tracker.RecordPickup(SecondItem, Source(SecondItem, 0x40000020));

            PendingItemMove? oldest = tracker.TakeOldest();
            oldest.Should().NotBeNull();
            oldest!.Serial.Should().Be(FirstItem);
            oldest.Stage.Should().Be(PendingMoveStage.Drop);
            oldest.Source!.Value.Container.Should().Be(0x40000010);

            PendingItemMove? next = tracker.TakeOldest();
            next.Should().NotBeNull();
            next!.Serial.Should().Be(SecondItem);
            next.Stage.Should().Be(PendingMoveStage.Pickup);
        }
        finally
        {
            tracker.Clear();
        }
    }

    [Fact]
    public void RecordStage_AfterDropAddsNewEntryForFollowUpEquip()
    {
        PendingItemMoveTracker tracker = PendingItemMoveTracker.Instance;
        tracker.Clear();

        try
        {
            tracker.RecordPickup(FirstItem, Source(FirstItem, 0x40000010));
            tracker.RecordStage(FirstItem, null, PendingMoveStage.Drop);
            tracker.RecordStage(FirstItem, Source(FirstItem, 0x40000010), PendingMoveStage.Equip);

            tracker.HasPending.Should().BeTrue();

            PendingItemMove? first = tracker.TakeOldest();
            first!.Serial.Should().Be(FirstItem);
            first.Stage.Should().Be(PendingMoveStage.Drop);

            PendingItemMove? second = tracker.TakeOldest();
            second!.Serial.Should().Be(FirstItem);
            second.Stage.Should().Be(PendingMoveStage.Equip);

            tracker.HasPending.Should().BeFalse();
        }
        finally
        {
            tracker.Clear();
        }
    }

    [Fact]
    public void ConfirmOldestDrop_SkipsNewerPickup()
    {
        PendingItemMoveTracker tracker = PendingItemMoveTracker.Instance;
        tracker.Clear();

        try
        {
            tracker.RecordPickup(FirstItem, Source(FirstItem, 0x40000010));
            tracker.RecordStage(FirstItem, null, PendingMoveStage.Drop);
            tracker.RecordPickup(SecondItem, Source(SecondItem, 0x40000020));

            tracker.ConfirmOldestDrop().Should().Be(FirstItem);

            PendingItemMove? remaining = tracker.TakeOldest();
            remaining.Should().NotBeNull();
            remaining!.Serial.Should().Be(SecondItem);
            remaining.Stage.Should().Be(PendingMoveStage.Pickup);
        }
        finally
        {
            tracker.Clear();
        }
    }



    [Fact]
    public void TakeOldestPickup_RestoresPreviouslyHeldSerialForRecovery()
    {
        PendingItemMoveTracker tracker = PendingItemMoveTracker.Instance;
        tracker.Clear();

        try
        {
            tracker.RecordPickup(FirstItem, Source(FirstItem, 0x40000010));
            tracker.RecordStage(FirstItem, null, PendingMoveStage.Drop);
            tracker.RecordPickup(SecondItem, Source(SecondItem, 0x40000020));

            tracker.TakeOldest()!.Serial.Should().Be(FirstItem);

            PendingItemMove? rejected = tracker.TakeOldest();
            rejected.Should().NotBeNull();
            rejected!.Stage.Should().Be(PendingMoveStage.Pickup);
            tracker.LastHeldSerial.Should().Be(FirstItem);
        }
        finally
        {
            tracker.Clear();
        }
    }

    [Fact]
    public void ConfirmPlacement_PrefersPlacementEntryOverLaterEquipForSameItem()
    {
        PendingItemMoveTracker tracker = PendingItemMoveTracker.Instance;
        tracker.Clear();

        try
        {
            tracker.RecordPickup(FirstItem, Source(FirstItem, 0x40000010));
            tracker.RecordStage(FirstItem, null, PendingMoveStage.Drop);
            tracker.RecordStage(FirstItem, Source(FirstItem, 0x40000010), PendingMoveStage.Equip);

            tracker.ConfirmPlacement(FirstItem).Should().Be(PendingMoveStage.Drop);

            PendingItemMove? remaining = tracker.TakeOldest();
            remaining.Should().NotBeNull();
            remaining!.Stage.Should().Be(PendingMoveStage.Equip);
        }
        finally
        {
            tracker.Clear();
        }
    }

    [Fact]
    public void ConfirmOldestDrop_ConsumesPlacementTombstoneBeforeLaterDrop()
    {
        PendingItemMoveTracker tracker = PendingItemMoveTracker.Instance;
        tracker.Clear();

        try
        {
            tracker.RecordPickup(FirstItem, Source(FirstItem, 0x40000010));
            tracker.RecordStage(FirstItem, null, PendingMoveStage.Drop);
            tracker.RecordPickup(SecondItem, Source(SecondItem, 0x40000020));
            tracker.RecordStage(SecondItem, null, PendingMoveStage.Drop);

            tracker.ConfirmPlacement(FirstItem).Should().Be(PendingMoveStage.Drop);
            tracker.ConfirmOldestDrop().Should().Be(FirstItem);

            PendingItemMove? remaining = tracker.TakeOldest();
            remaining.Should().NotBeNull();
            remaining!.Serial.Should().Be(SecondItem);
            remaining.Stage.Should().Be(PendingMoveStage.Drop);
        }
        finally
        {
            tracker.Clear();
        }
    }

    [Fact]
    public void RecordRecoveryDrop_ParticipatesInOrderWithoutRestoreSnapshot()
    {
        PendingItemMoveTracker tracker = PendingItemMoveTracker.Instance;
        tracker.Clear();

        try
        {
            tracker.RecordRecoveryDrop(FirstItem);
            tracker.RecordPickup(SecondItem, Source(SecondItem, 0x40000020));

            PendingItemMove? oldest = tracker.TakeOldest();
            oldest.Should().NotBeNull();
            oldest!.Serial.Should().Be(FirstItem);
            oldest.Stage.Should().Be(PendingMoveStage.Drop);
            oldest.Source.Should().BeNull();

            PendingItemMove? remaining = tracker.TakeOldest();
            remaining.Should().NotBeNull();
            remaining!.Serial.Should().Be(SecondItem);
        }
        finally
        {
            tracker.Clear();
        }
    }

    [Fact]
    public void Confirm_RemovesOnlyMatchingSerialAndClearsLastHeldSerial()
    {
        PendingItemMoveTracker tracker = PendingItemMoveTracker.Instance;
        tracker.Clear();

        try
        {
            tracker.RecordPickup(FirstItem, Source(FirstItem, 0x40000010));
            tracker.RecordPickup(SecondItem, Source(SecondItem, 0x40000020));

            tracker.Confirm(SecondItem);

            tracker.LastHeldSerial.Should().Be(0);
            tracker.HasPending.Should().BeTrue();
            tracker.TakeOldest()!.Serial.Should().Be(FirstItem);
            tracker.HasPending.Should().BeFalse();
        }
        finally
        {
            tracker.Clear();
        }
    }

    [Fact]
    public void Clear_ResetsPendingMovesAndLastHeldSerial()
    {
        PendingItemMoveTracker tracker = PendingItemMoveTracker.Instance;
        tracker.Clear();

        tracker.RecordPickup(FirstItem, Source(FirstItem, 0x40000010));
        tracker.Clear();

        tracker.HasPending.Should().BeFalse();
        tracker.LastHeldSerial.Should().Be(0);
        tracker.TakeOldest().Should().BeNull();
    }

    [Fact]
    public void ItemHoldClear_ResetsPickupSent()
    {
        ItemHold hold = new();
        hold.PickupSent = true;

        hold.Clear();

        hold.PickupSent.Should().BeFalse();
    }

    private static ItemMoveSource Source(uint serial, uint container) =>
        new()
        {
            Serial = serial,
            Container = container,
            Graphic = 0x0E21,
            Amount = 1,
            X = 10,
            Y = 20,
            Z = 0
        };
}
