using Xunit;

namespace ClassicUO.UnitTests.Fixtures;

/// <summary>
/// Serializes tests that construct or clear <see cref="ClassicUO.Game.World" />, which mutates the
/// process-wide <see cref="ClassicUO.Game.World.Instance" /> and resets static move tracking state.
/// No fixture: the collection exists only for the ordering.
/// </summary>
[CollectionDefinition(Name)]
public class WorldStateCollection
{
    public const string Name = "World state collection";
}
