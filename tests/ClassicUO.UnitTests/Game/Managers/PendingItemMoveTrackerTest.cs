#nullable enable

using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Managers.Structs;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Game.Managers;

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
            oldest.Source.Container.Should().Be(0x40000010);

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

            tracker.ConfirmOldest(PendingMoveStage.Drop).Should().Be(FirstItem);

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
