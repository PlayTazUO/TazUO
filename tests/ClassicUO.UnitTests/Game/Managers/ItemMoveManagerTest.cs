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
public class ItemMoveManagerTest
{
    private const uint FirstItem = 0x40000001;
    private const uint SecondItem = 0x40000002;

    public ItemMoveManagerTest()
    {
        Client.UnitTestingActive = true;
    }

    [Fact]
    public void OldestMoveIsReturnedFirst_SoNewerPickupIsNotMistakenForOldDrop()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            manager.RecordPickup(first.Serial, Source(first));
            manager.RecordStage(first.Serial, null, PendingMoveStage.Drop);
            manager.RecordPickup(second.Serial, Source(second));

            PendingItemMove? oldest = manager.TakeOldest();
            oldest.Should().NotBeNull();
            oldest!.Serial.Should().Be(FirstItem);
            oldest.Stage.Should().Be(PendingMoveStage.Drop);
            oldest.Source!.Value.Container.Should().Be(0x40000010);
            manager.HasPendingMove(FirstItem).Should().BeFalse();
            manager.HasPendingMove(SecondItem).Should().BeTrue();

            PendingItemMove? next = manager.TakeOldest();
            next.Should().NotBeNull();
            next!.Serial.Should().Be(SecondItem);
            next.Stage.Should().Be(PendingMoveStage.Pickup);
            manager.HasPendingMove(SecondItem).Should().BeFalse();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void RecordStage_AfterDropAddsNewEntryForFollowUpEquip()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item item = CreateItem(FirstItem);

            manager.RecordPickup(item.Serial, Source(item));
            manager.RecordStage(item.Serial, null, PendingMoveStage.Drop);
            manager.RecordStage(item.Serial, Source(item), PendingMoveStage.Equip);

            manager.HasPending.Should().BeTrue();

            PendingItemMove? first = manager.TakeOldest();
            first!.Serial.Should().Be(FirstItem);
            first.Stage.Should().Be(PendingMoveStage.Drop);

            PendingItemMove? second = manager.TakeOldest();
            second!.Serial.Should().Be(FirstItem);
            second.Stage.Should().Be(PendingMoveStage.Equip);

            manager.HasPending.Should().BeFalse();
            manager.HasPendingMove(FirstItem).Should().BeFalse();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void RecordStage_AddsNewEntryWhenLatestEntryIsDifferentStage()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item item = CreateItem(FirstItem);

            manager.RecordStage(item.Serial, null, PendingMoveStage.Drop);
            manager.RecordStage(item.Serial, Source(item), PendingMoveStage.Equip);
            manager.RecordStage(item.Serial, Source(item), PendingMoveStage.Drop);

            manager.TakeOldest()!.Stage.Should().Be(PendingMoveStage.Drop);
            manager.TakeOldest()!.Stage.Should().Be(PendingMoveStage.Equip);
            manager.TakeOldest()!.Stage.Should().Be(PendingMoveStage.Drop);
            manager.HasPending.Should().BeFalse();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void TakeOldestPromotedPickup_RestoresPreviouslyHeldSerial()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            manager.RecordPickup(first.Serial, Source(first));
            manager.RecordStage(first.Serial, null, PendingMoveStage.Drop);
            manager.RecordPickup(second.Serial, Source(second));
            manager.RecordStage(second.Serial, null, PendingMoveStage.Drop);

            manager.ConfirmOldestDrop().Should().Be(FirstItem);

            PendingItemMove? rejected = manager.TakeOldest();
            rejected.Should().NotBeNull();
            rejected!.Serial.Should().Be(SecondItem);
            rejected.Stage.Should().Be(PendingMoveStage.Drop);
            manager.LastHeldSerial.Should().Be(FirstItem);
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void TakeOldestPromotedDropRejection_KeepsAttemptedSerial()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            manager.RecordPickup(first.Serial, Source(first));
            manager.RecordStage(first.Serial, null, PendingMoveStage.Drop);
            manager.RecordPickup(second.Serial, Source(second));
            manager.RecordStage(second.Serial, null, PendingMoveStage.Drop);

            manager.ConfirmOldestDrop().Should().Be(FirstItem);

            PendingItemMove? rejected = manager.TakeOldest(pickupRejected: false);
            rejected.Should().NotBeNull();
            rejected!.Serial.Should().Be(SecondItem);
            manager.LastHeldSerial.Should().Be(SecondItem);
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void RecordStage_KeepsPickupSourceWhenDropSourceIsMissing()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item item = CreateItem(FirstItem);

            manager.RecordPickup(item.Serial, Source(item));
            manager.RecordStage(item.Serial, null, PendingMoveStage.Drop);

            PendingItemMove? move = manager.TakeOldest();
            move.Should().NotBeNull();
            move!.Source.Should().NotBeNull();
            move.Source!.Value.Container.Should().Be(0x40000010);
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmOldestDrop_SkipsNewerPickup()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            manager.RecordPickup(first.Serial, Source(first));
            manager.RecordStage(first.Serial, null, PendingMoveStage.Drop);
            manager.RecordPickup(second.Serial, Source(second));

            manager.ConfirmOldestDrop().Should().Be(FirstItem);
            manager.HasPendingMove(FirstItem).Should().BeFalse();

            PendingItemMove? remaining = manager.TakeOldest();
            remaining.Should().NotBeNull();
            remaining!.Serial.Should().Be(SecondItem);
            remaining.Stage.Should().Be(PendingMoveStage.Pickup);
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void TakeOldestPickup_RestoresPreviouslyHeldSerialForRecovery()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            manager.RecordPickup(first.Serial, Source(first));
            manager.RecordStage(first.Serial, null, PendingMoveStage.Drop);
            manager.RecordPickup(second.Serial, Source(second));

            manager.TakeOldest()!.Serial.Should().Be(FirstItem);

            PendingItemMove? rejected = manager.TakeOldest();
            rejected.Should().NotBeNull();
            rejected!.Stage.Should().Be(PendingMoveStage.Pickup);
            manager.LastHeldSerial.Should().Be(FirstItem);
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmPlacement_PrefersPlacementEntryOverLaterEquipForSameItem()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item item = CreateItem(FirstItem);

            manager.RecordPickup(item.Serial, Source(item));
            manager.RecordStage(item.Serial, null, PendingMoveStage.Drop);
            manager.RecordStage(item.Serial, Source(item), PendingMoveStage.Equip);

            manager.ConfirmPlacement(FirstItem).Should().Be(PendingMoveStage.Drop);
            manager.HasPendingMove(FirstItem).Should().BeTrue();

            PendingItemMove? remaining = manager.TakeOldest();
            remaining.Should().NotBeNull();
            remaining!.Stage.Should().Be(PendingMoveStage.Equip);
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmOldestDrop_ConsumesPlacementTombstoneBeforeLaterDrop()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            manager.RecordPickup(first.Serial, Source(first));
            manager.RecordStage(first.Serial, null, PendingMoveStage.Drop);
            manager.RecordPickup(second.Serial, Source(second));
            manager.RecordStage(second.Serial, null, PendingMoveStage.Drop);

            manager.ConfirmPlacement(FirstItem).Should().Be(PendingMoveStage.Drop);
            manager.ConfirmOldestDrop().Should().Be(FirstItem);

            PendingItemMove? remaining = manager.TakeOldest();
            remaining.Should().NotBeNull();
            remaining!.Serial.Should().Be(SecondItem);
            remaining.Stage.Should().Be(PendingMoveStage.Drop);
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmOldestDrop_UsesSendOrderWhenLaterPlacementResolvesFirst()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            manager.RecordPickup(first.Serial, Source(first));
            manager.RecordStage(first.Serial, null, PendingMoveStage.Drop);
            manager.RecordPickup(second.Serial, Source(second));
            manager.RecordStage(second.Serial, null, PendingMoveStage.Drop);

            manager.ConfirmPlacement(SecondItem).Should().Be(PendingMoveStage.Drop);

            manager.ConfirmOldestDrop().Should().Be(FirstItem);
            manager.ConfirmOldestDrop().Should().Be(SecondItem);
            manager.HasPending.Should().BeFalse();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void RecordStageWithoutSource_ParticipatesInOrder()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);
            manager.RecordStage(first.Serial, null, PendingMoveStage.Drop);
            manager.RecordPickup(second.Serial, Source(second));

            PendingItemMove? oldest = manager.TakeOldest();
            oldest.Should().NotBeNull();
            oldest!.Serial.Should().Be(FirstItem);
            oldest.Stage.Should().Be(PendingMoveStage.Drop);
            oldest.Source.Should().BeNull();
            manager.HasPendingMove(FirstItem).Should().BeFalse();

            PendingItemMove? remaining = manager.TakeOldest();
            remaining.Should().NotBeNull();
            remaining!.Serial.Should().Be(SecondItem);
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void Confirm_RemovesOnlyMatchingSerialAndClearsLastHeldSerial()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item first = CreateItem(FirstItem);
            Item second = CreateItem(SecondItem);

            manager.RecordPickup(first.Serial, Source(first));
            manager.RecordPickup(second.Serial, Source(second));

            manager.Confirm(SecondItem);

            manager.LastHeldSerial.Should().Be(0);
            manager.HasPending.Should().BeTrue();
            manager.HasPendingMove(SecondItem).Should().BeFalse();
            manager.HasPendingMove(FirstItem).Should().BeTrue();
            manager.TakeOldest()!.Serial.Should().Be(FirstItem);
            manager.HasPending.Should().BeFalse();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void Reset_ClearsPendingMovesAndLastHeldSerial()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item item = CreateItem(FirstItem);
            manager.RecordPickup(item.Serial, Source(item));
            manager.HasPendingMove(FirstItem).Should().BeTrue();

            manager.Reset();

            manager.HasPendingMove(FirstItem).Should().BeFalse();
            manager.HasPending.Should().BeFalse();
            manager.LastHeldSerial.Should().Be(0);
            manager.TakeOldest().Should().BeNull();
            manager.Hold.Enabled.Should().BeFalse();
            manager.IsHoldPickupSent.Should().BeFalse();
            manager.IsHoldDropped.Should().BeFalse();
            manager.HoldUpdatedInWorld.Should().BeFalse();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmMergeTarget_ResolvesDropIntoStackAndLeavesTombstone()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item item = CreateItem(FirstItem);

            manager.RecordPickup(item.Serial, Source(item));
            manager.RecordStage(item.Serial, null, PendingMoveStage.Drop, SecondItem, destinationAmount: 10);

            manager.HandleItemAddedToContainer(SecondItem, 12);

            manager.HasPendingMove(FirstItem).Should().BeFalse();
            manager.ConfirmOldestDrop().Should().Be(FirstItem);
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmMergeTarget_RequiresTargetStackToGrow()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item item = CreateItem(FirstItem);

            manager.RecordPickup(item.Serial, Source(item));
            manager.RecordStage(item.Serial, null, PendingMoveStage.Drop, SecondItem, destinationAmount: 10);

            manager.HandleItemAddedToContainer(SecondItem, 10);
            manager.HandleItemAddedToContainer(SecondItem, 9);
            manager.HandleItemAddedToContainer(SecondItem);

            manager.HasPendingMove(FirstItem).Should().BeTrue();

            manager.HandleItemAddedToContainer(SecondItem, 15);

            manager.HasPendingMove(FirstItem).Should().BeFalse();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void RecordStage_LaterDropReplacesMergeTarget()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item item = CreateItem(FirstItem);

            manager.RecordPickup(item.Serial, Source(item));
            manager.RecordStage(item.Serial, null, PendingMoveStage.Drop, SecondItem, destinationAmount: 10);
            manager.RecordStage(item.Serial, null, PendingMoveStage.Drop);

            manager.HandleItemAddedToContainer(SecondItem, 20);

            manager.HasPendingMove(FirstItem).Should().BeTrue();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmContainerMerge_ResolvesAutoStackedDropFromKnownCandidate()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item item = CreateItem(FirstItem);
            const uint container = 0x40000010;
            const ushort graphic = 0x0E21;

            manager.RecordPickup(item.Serial, Source(item));
            manager.RecordStage(
                item.Serial,
                Source(item),
                PendingMoveStage.Drop,
                destinationContainer: container,
                sourceGraphic: graphic,
                movedAmount: 5,
                mergeCandidates: new[] { new PendingMergeCandidate(SecondItem, 10) }
            );

            manager.HandleItemAddedToContainer(SecondItem, 15, container, graphic);

            manager.HasPendingMove(FirstItem).Should().BeFalse();
            manager.ConfirmOldestDrop().Should().Be(FirstItem);
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmContainerMerge_RequiresKnownCandidateToGrow()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item item = CreateItem(FirstItem);
            const uint container = 0x40000010;
            const ushort graphic = 0x0E21;

            manager.RecordPickup(item.Serial, Source(item));
            manager.RecordStage(
                item.Serial,
                Source(item),
                PendingMoveStage.Drop,
                destinationContainer: container,
                sourceGraphic: graphic,
                movedAmount: 5,
                mergeCandidates: new[] { new PendingMergeCandidate(SecondItem, 10) }
            );

            manager.HandleItemAddedToContainer(SecondItem, 10, container, graphic);
            manager.HandleItemAddedToContainer(SecondItem, 9, container, graphic);

            manager.HasPendingMove(FirstItem).Should().BeTrue();

            manager.HandleItemAddedToContainer(SecondItem, 15, container, graphic);

            manager.HasPendingMove(FirstItem).Should().BeFalse();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmContainerMerge_IgnoresOtherContainerOrGraphic()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item item = CreateItem(FirstItem);
            const uint container = 0x40000010;
            const ushort graphic = 0x0E21;

            manager.RecordPickup(item.Serial, Source(item));
            manager.RecordStage(
                item.Serial,
                Source(item),
                PendingMoveStage.Drop,
                destinationContainer: container,
                sourceGraphic: graphic,
                movedAmount: 5,
                mergeCandidates: new[] { new PendingMergeCandidate(SecondItem, 10) }
            );

            manager.HandleItemAddedToContainer(SecondItem, 15, 0x40000011, graphic);
            manager.HandleItemAddedToContainer(SecondItem, 15, container, 0x0E22);

            manager.HasPendingMove(FirstItem).Should().BeTrue();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmContainerMerge_ResolvesUnknownTargetStack()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item item = CreateItem(FirstItem);
            const uint container = 0x40000010;
            const ushort graphic = 0x0E21;

            manager.RecordPickup(item.Serial, Source(item));
            manager.RecordStage(
                item.Serial,
                Source(item),
                PendingMoveStage.Drop,
                destinationContainer: container,
                sourceGraphic: graphic,
                movedAmount: 5
            );

            manager.HandleItemAddedToContainer(SecondItem, 5, container, graphic);
            manager.HasPendingMove(FirstItem).Should().BeTrue();

            manager.HandleItemAddedToContainer(SecondItem, 12, container, graphic);

            manager.HasPendingMove(FirstItem).Should().BeFalse();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmItemAddedToContainer_ResolvesOnlyOneDropFromOneStackIncrease()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            const uint thirdSerial = 0x40000003;
            const uint container = 0x40000010;
            const ushort graphic = 0x0E21;
            Item first = CreateItem(FirstItem);
            Item third = CreateItem(thirdSerial);

            manager.RecordPickup(first.Serial, Source(first));
            manager.RecordStage(
                first.Serial,
                Source(first),
                PendingMoveStage.Drop,
                destination: SecondItem,
                destinationAmount: 10
            );
            manager.RecordPickup(third.Serial, Source(third));
            manager.RecordStage(
                third.Serial,
                Source(third),
                PendingMoveStage.Drop,
                destinationContainer: container,
                sourceGraphic: graphic,
                movedAmount: 5,
                mergeCandidates: new[] { new PendingMergeCandidate(SecondItem, 10) }
            );

            manager.HandleItemAddedToContainer(SecondItem, 15, container, graphic);

            manager.HasPendingMove(FirstItem).Should().BeFalse();
            manager.HasPendingMove(thirdSerial).Should().BeTrue();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmContainerMerge_DoesNotUseUnknownFallbackWhenCandidatesTruncated()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            const uint thirdSerial = 0x40000003;
            const uint container = 0x40000010;
            const ushort graphic = 0x0E21;
            Item item = CreateItem(FirstItem);

            manager.RecordPickup(item.Serial, Source(item));
            manager.RecordStage(
                item.Serial,
                Source(item),
                PendingMoveStage.Drop,
                destinationContainer: container,
                sourceGraphic: graphic,
                movedAmount: 5,
                mergeCandidates: new[] { new PendingMergeCandidate(SecondItem, 10) },
                mergeCandidatesTruncated: true
            );

            manager.HandleItemAddedToContainer(thirdSerial, 12, container, graphic);

            manager.HasPendingMove(FirstItem).Should().BeTrue();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void ConfirmContainerMerge_UsesRequestedPickupAmountForPartialMove()
    {
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            const uint container = 0x40000010;
            const ushort graphic = 0x0E21;
            Item item = CreateItem(FirstItem);

            manager.RecordPickup(item.Serial, Source(item), amount: 5);
            manager.RecordStage(
                item.Serial,
                Source(item),
                PendingMoveStage.Drop,
                destinationContainer: container,
                sourceGraphic: graphic
            );

            manager.HandleItemAddedToContainer(SecondItem, 12, container, graphic);

            manager.HasPendingMove(FirstItem).Should().BeFalse();
        }
        finally
        {
            manager.Reset();
        }
    }

    [Fact]
    public void Restore_DoesNotMoveItemThatAlreadyReachedAnotherContainer()
    {
        World world = new World();
        ItemMoveManager manager = ItemMoveManager.Instance;
        manager.Reset();

        try
        {
            Item sourceContainer = CreateItem(0x40000010);
            Item destinationContainer = CreateItem(0x40000011);
            world.Items[sourceContainer.Serial] = sourceContainer;
            world.Items[destinationContainer.Serial] = destinationContainer;

            Item item = CreateItem(FirstItem, sourceContainer.Serial);
            world.Items[item.Serial] = item;
            sourceContainer.PushToBack(item);

            ItemMoveSource snapshot = Source(item);

            world.RemoveItemFromContainer(item);
            item.Container = destinationContainer.Serial;
            item.X = 30;
            item.Y = 40;
            destinationContainer.PushToBack(item);

            snapshot.Restore(world);

            item.Container.Should().Be(destinationContainer.Serial);
            destinationContainer.Items.Should().BeSameAs(item);
            sourceContainer.IsEmpty.Should().BeTrue();
        }
        finally
        {
            manager.Reset();
            world.DurabilityManager.Dispose();
        }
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
