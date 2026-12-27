#nullable enable

using ClassicUO.Game;
using ClassicUO.UnitTests.Fixtures;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Game;

[Collection(WorldStateCollection.Name)]
public class WorldObjectToRemoveTest
{
    private const uint ItemSerial = 0x40000001;
    private const uint OtherSerial = 0x40000002;

    [Fact]
    public void ClearObjectToRemove_ClearsMatchingSerial()
    {
        World world = new World { ObjectToRemove = ItemSerial };

        world.ClearObjectToRemove(ItemSerial);

        world.ObjectToRemove.Should().Be(0);
    }

    [Fact]
    public void ClearObjectToRemove_LeavesOtherSerialAlone()
    {
        World world = new World { ObjectToRemove = ItemSerial };

        world.ClearObjectToRemove(OtherSerial);

        world.ObjectToRemove.Should().Be(ItemSerial);
    }
}
