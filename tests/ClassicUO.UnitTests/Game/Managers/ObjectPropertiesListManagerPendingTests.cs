#nullable enable

using System.Globalization;
using ClassicUO;
using ClassicUO.Game;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Game.Managers;

public class ObjectPropertiesListManagerPendingTests
{
    private const uint SERIAL = 0x40000001;

    private readonly ObjectPropertiesListManager _opl = new World().OPL;

    [Fact]
    public void TryCompleteUpdate_SucceedsOnce()
    {
        int id = _opl.BeginUpdate(SERIAL, 1);

        _opl.TryCompleteUpdate(SERIAL, id).Should().BeTrue();
        _opl.TryCompleteUpdate(SERIAL, id).Should().BeFalse();
    }

    [Fact]
    public void TryCompleteUpdate_OnlyNewestSucceeds()
    {
        int older = _opl.BeginUpdate(SERIAL, 1);
        int newer = _opl.BeginUpdate(SERIAL, 2);

        _opl.TryCompleteUpdate(SERIAL, older).Should().BeFalse();
        _opl.TryCompleteUpdate(SERIAL, newer).Should().BeTrue();
    }

    [Fact]
    public void TryCompleteUpdate_FailsAfterRemove()
    {
        int id = _opl.BeginUpdate(SERIAL, 1);
        _opl.Remove(SERIAL);

        _opl.TryCompleteUpdate(SERIAL, id).Should().BeFalse();
    }

    [Fact]
    public void TryCompleteUpdate_FailsAfterClear()
    {
        int id = _opl.BeginUpdate(SERIAL, 1);
        _opl.Clear();
        _opl.BeginUpdate(SERIAL, 1);

        _opl.TryCompleteUpdate(SERIAL, id).Should().BeFalse();
    }

    [Fact]
    public void IsRevisionEquals_ComparesPendingRevision()
    {
        _opl.Add(SERIAL, 1, "Sword", string.Empty, 0);
        _opl.BeginUpdate(SERIAL, 2);

        _opl.IsRevisionEquals(SERIAL, 2).Should().BeTrue();
        _opl.IsRevisionEquals(SERIAL, 1).Should().BeFalse();
    }

    [Fact]
    public void GetProperty_ReturnsStoredWeight()
    {
        _opl.Add(SERIAL, 1, "Sword", string.Empty, 0, weight: 7.5);

        _opl.GetProperty(SERIAL).Weight.Should().Be(7.5);
        _opl.GetProperty(SERIAL + 1).Should().BeNull();
    }

    [Fact]
    public void DetachProperty_KeepsOriginalSerialLookup()
    {
        Client.UnitTestingActive = true;
        var world = new World();
        world.DurabilityManager.Dispose();

        var item = new Item(world) { Serial = SERIAL };
        world.Items.Add(item);

        world.OPL.Add(SERIAL, 1, "Sword", "Some property", 0, weight: 7.5);
        world.OPL.DetachProperty(item, SERIAL);

        item.OPL.Should().BeNull();
        world.OPL.GetProperty(SERIAL).Name.Should().Be("Sword");
        world.OPL.GetProperty(SERIAL).Weight.Should().Be(7.5);
    }

    [Fact]
    public void AttachDetachedProperty_MovesCachedListToEntity()
    {
        Client.UnitTestingActive = true;
        var world = new World();
        world.DurabilityManager.Dispose();

        world.OPL.Add(SERIAL, 1, "Sword", "Some property", 0, weight: 7.5);
        var item = new Item(world) { Serial = SERIAL };

        world.OPL.AttachDetachedProperty(item);

        item.OPL.Name.Should().Be("Sword");
        item.OPL.Weight.Should().Be(7.5);
    }

    [Fact]
    public void Add_CachesWeightOnItem()
    {
        Client.UnitTestingActive = true;
        var world = new World();

        // It listens to the static OPL event and touches the UI for known items, which asserts off the main thread
        world.DurabilityManager.Dispose();

        var item = new Item(world) { Serial = SERIAL };
        world.Items.Add(item);

        world.OPL.Add(SERIAL, 1, "Sword", string.Empty, 0, weight: 7.5);
        item.OPL.Weight.Should().Be(7.5);

        world.OPL.Add(SERIAL, 2, "Sword", string.Empty, 0);
        item.OPL.Weight.Should().BeNull();
    }

    [Fact]
    public void Add_CachesParsedPropertiesOnItem()
    {
        Client.UnitTestingActive = true;
        var world = new World();
        world.DurabilityManager.Dispose();

        var item = new Item(world) { Serial = SERIAL };
        world.Items.Add(item);

        world.OPL.Add(SERIAL, 1, "Sword", "Damage Increase 10%\nWeight: 7.5 stones", 0);

        item.Properties.Should().NotBeNull();
        item.Properties.item.Should().BeSameAs(item);
        item.Properties.Name.Should().Be("Sword");
        item.Properties.singlePropertyData.Should().HaveCount(2);
    }

    [Fact]
    public void Add_WithPreparsedProperties_ReusesThem()
    {
        Client.UnitTestingActive = true;
        var world = new World();
        world.DurabilityManager.Dispose();

        var item = new Item(world) { Serial = SERIAL };
        world.Items.Add(item);
        var parsed = new ItemPropertiesData("Sword", "Blessed");

        world.OPL.Add(SERIAL, 1, "Sword", "Blessed", 0, properties: parsed);

        item.Properties.Should().BeSameAs(parsed);
        parsed.item.Should().BeSameAs(item);
    }

    [Fact]
    public void ParsesDecimalPropertiesWithInvariantCulture()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            var properties = new ItemPropertiesData("Sword", "Hit Lightning 1.5%\nDamage Increase 2.5%");

            properties.singlePropertyData[0].FirstValue.Should().Be(1.5);
            properties.singlePropertyData[1].FirstValue.Should().Be(2.5);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
