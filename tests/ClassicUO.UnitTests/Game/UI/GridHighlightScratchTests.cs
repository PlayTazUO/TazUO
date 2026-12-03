using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps.GridHighLight;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Game.UI;

public class GridHighlightScratchTests
{
    private static GridHighlightData BuildRule(params string[] optionalProperties)
    {
        var entry = new GridHighlightSetupEntry
        {
            AcceptExtraProperties = false,
            MinimumMatchingProperty = 1,
            MaximumMatchingProperty = 3
        };

        foreach (string name in optionalProperties)
            entry.Properties.Add(new GridHighlightProperty { Name = name, IsOptional = true });

        return new GridHighlightData(entry);
    }

    [Fact]
    public void ExtraSkillProperty_ShouldNotMatch_WhenExtraPropertiesRejected()
    {
        GridHighlightData rule = BuildRule("Hit Lightning", "Damage Increase", "Lower Reagent Cost");

        var item = new ItemPropertiesData(
            "a magic item\nHit Lightning 50%\nDamage Increase 40%\nSwordsmanship +5");

        rule.IsMatch(item).Should().BeFalse();
    }

    [Fact]
    public void ExtraSkillProperty_ShouldMatch_WhenNoExtraProperty()
    {
        GridHighlightData rule = BuildRule("Hit Lightning", "Damage Increase", "Lower Reagent Cost");

        var item = new ItemPropertiesData("a magic item\nHit Lightning 50%\nDamage Increase 40%");

        rule.IsMatch(item).Should().BeTrue();
    }
}
