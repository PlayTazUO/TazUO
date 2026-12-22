#nullable enable

using ClassicUO.Game;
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
    public void GetWeight_ReturnsStoredWeight()
    {
        _opl.Add(SERIAL, 1, "Sword", string.Empty, 0, weight: 7.5);

        _opl.GetWeight(SERIAL).Should().Be(7.5);
        _opl.GetWeight(SERIAL + 1).Should().BeNull();
    }
}
