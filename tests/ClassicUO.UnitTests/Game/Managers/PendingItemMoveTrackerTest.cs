#nullable enable

using ClassicUO.Game;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.Game.Managers.Structs;
using ClassicUO.UnitTests.Fixtures;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Game.Managers;

[Collection(WorldStateCollection.Name)]
public class PendingItemMoveTrackerTest
{
    private const uint FirstItem = 0x40000001;
    private const uint SecondItem = 0x40000002;

    public PendingItemMoveTrackerTest()
    {
        Client.UnitTestingActive = true;
    }

    [Fact]
    public void OldestMoveIsReturnedFirst_SoNewerPickupIsNotMistakenForOldDrop()
    {
        PendingItemMoveTracker tracker = PendingItemMoveTracker.Instance;
        tracker.Clear();

        try
        {
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            tracker.RecordPickup(first.Serial, Source(first));
            tracker.RecordStage(first.Serial, null, PendingMoveStage.Drop);
            tracker.RecordPickup(second.Serial, Source(second));

            ItemPendingMove? oldest = tracker.TakeOldest();
            oldest.Should().NotBeNull();
            oldest!.Item.Should().BeSameAs(first);
            oldest.Serial.Should().Be(FirstItem);
            oldest.Stage.Should().Be(PendingMoveStage.Drop);
            oldest.Source!.Value.Container.Should().Be(0x40000010);
            first.HasPendingMove.Should().BeFalse();
            second.HasPendingMove.Should().BeTrue();

            ItemPendingMove? next = tracker.TakeOldest();
            next.Should().NotBeNull();
            next!.Item.Should().BeSameAs(second);
            next.Serial.Should().Be(SecondItem);
            next.Stage.Should().Be(PendingMoveStage.Pickup);
            second.HasPendingMove.Should().BeFalse();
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
            Item item = CreateItem(FirstItem);

            tracker.RecordPickup(item.Serial, Source(item));
            tracker.RecordStage(item.Serial, null, PendingMoveStage.Drop);
            tracker.RecordStage(item.Serial, Source(item), PendingMoveStage.Equip);

            tracker.HasPending.Should().BeTrue();
            item.PendingMoves.Should().HaveCount(2);

            ItemPendingMove? first = tracker.TakeOldest();
            first!.Serial.Should().Be(FirstItem);
            first.Stage.Should().Be(PendingMoveStage.Drop);

            ItemPendingMove? second = tracker.TakeOldest();
            second!.Serial.Should().Be(FirstItem);
            second.Stage.Should().Be(PendingMoveStage.Equip);

            tracker.HasPending.Should().BeFalse();
            item.HasPendingMove.Should().BeFalse();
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
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            tracker.RecordPickup(first.Serial, Source(first));
            tracker.RecordStage(first.Serial, null, PendingMoveStage.Drop);
            tracker.RecordPickup(second.Serial, Source(second));

            tracker.ConfirmOldestDrop().Should().Be(FirstItem);
            first.HasPendingMove.Should().BeFalse();

            ItemPendingMove? remaining = tracker.TakeOldest();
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
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            tracker.RecordPickup(first.Serial, Source(first));
            tracker.RecordStage(first.Serial, null, PendingMoveStage.Drop);
            tracker.RecordPickup(second.Serial, Source(second));

            tracker.TakeOldest()!.Serial.Should().Be(FirstItem);

            ItemPendingMove? rejected = tracker.TakeOldest();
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
            Item item = CreateItem(FirstItem);

            tracker.RecordPickup(item.Serial, Source(item));
            tracker.RecordStage(item.Serial, null, PendingMoveStage.Drop);
            tracker.RecordStage(item.Serial, Source(item), PendingMoveStage.Equip);

            tracker.ConfirmPlacement(FirstItem).Should().Be(PendingMoveStage.Drop);
            item.PendingMoves.Should().ContainSingle();

            ItemPendingMove? remaining = tracker.TakeOldest();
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
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            tracker.RecordPickup(first.Serial, Source(first));
            tracker.RecordStage(first.Serial, null, PendingMoveStage.Drop);
            tracker.RecordPickup(second.Serial, Source(second));
            tracker.RecordStage(second.Serial, null, PendingMoveStage.Drop);

            tracker.ConfirmPlacement(FirstItem).Should().Be(PendingMoveStage.Drop);
            tracker.ConfirmOldestDrop().Should().Be(FirstItem);

            ItemPendingMove? remaining = tracker.TakeOldest();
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
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);
            tracker.RecordRecoveryDrop(first);
            tracker.RecordPickup(second.Serial, Source(second));

            ItemPendingMove? oldest = tracker.TakeOldest();
            oldest.Should().NotBeNull();
            oldest!.Serial.Should().Be(FirstItem);
            oldest.Stage.Should().Be(PendingMoveStage.Drop);
            oldest.Source.Should().BeNull();
            first.HasPendingMove.Should().BeFalse();

            ItemPendingMove? remaining = tracker.TakeOldest();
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
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            tracker.RecordPickup(first.Serial, Source(first));
            tracker.RecordPickup(second.Serial, Source(second));

            tracker.Confirm(SecondItem);

            tracker.LastHeldSerial.Should().Be(0);
            tracker.HasPending.Should().BeTrue();
            second.HasPendingMove.Should().BeFalse();
            first.HasPendingMove.Should().BeTrue();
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

        try
        {
            Item item = CreateItem(FirstItem);
            tracker.RecordPickup(item.Serial, Source(item));
            item.HasPendingMove.Should().BeTrue();

            tracker.Clear();

            item.HasPendingMove.Should().BeFalse();
            tracker.HasPending.Should().BeFalse();
            tracker.LastHeldSerial.Should().Be(0);
            tracker.TakeOldest().Should().BeNull();
        }
        finally
        {
            tracker.Clear();
        }
    }

    [Fact]
    public void ItemHoldClear_ResetsPickupSent()
    {
        ItemHold hold = new();
        hold.PickupSent = true;

        hold.Clear();

        hold.PickupSent.Should().BeFalse();
    }

    private static Item CreateItem(uint serial, uint container = 0x40000010) =>
        new(null!)
        {
            Serial = serial,
            Container = container,
            Graphic = 0x0E21,
            Amount = 1,
            X = 10,
            Y = 20,
            Z = 0
        };

    private static ItemMoveSource Source(Item item) => ItemMoveSource.Capture(item);
}
