using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps.GridHighLight;
using FluentAssertions;
using System;
using Xunit;

namespace ClassicUO.UnitTests.Game.UI;

public class GridHighlightMatchTests : IDisposable
{
    private static readonly string[] TestSkills = { "Swordsmanship", "Magery" };

    public GridHighlightMatchTests() => GridHighlightRules.SkillNameLookup = () => TestSkills;

    public void Dispose() => GridHighlightRules.SkillNameLookup = null;

    private static GridHighlightData BuildRule(bool acceptExtraProperties, params string[] optionalProperties)
    {
        var entry = new GridHighlightSetupEntry
        {
            AcceptExtraProperties = acceptExtraProperties,
            MinimumMatchingProperty = 1,
            MaximumMatchingProperty = 3
        };

        foreach (string name in optionalProperties)
            entry.Properties.Add(new GridHighlightProperty { Name = name, IsOptional = true });

        return new GridHighlightData(entry);
    }

    [Fact]
    public void UnlistedSkillProperty_RejectsMatch_WhenExtraPropertiesAreRejected()
    {
        GridHighlightData rule = BuildRule(false, "Hit Lightning", "Damage Increase", "Lower Reagent Cost");
        var item = new ItemPropertiesData("a magic item\nHit Lightning 50%\nDamage Increase 40%\nSwordsmanship +5");

        rule.IsMatch(item).Should().BeFalse();
    }

    [Fact]
    public void UnlistedSkillProperty_StillMatches_WhenExtraPropertiesAreAllowed()
    {
        GridHighlightData rule = BuildRule(true, "Hit Lightning", "Damage Increase", "Lower Reagent Cost");
        var item = new ItemPropertiesData("a magic item\nHit Lightning 50%\nDamage Increase 40%\nSwordsmanship +5");

        rule.IsMatch(item).Should().BeTrue();
    }

    [Fact]
    public void UnlistedKnownProperty_RejectsMatch_WhenExtraPropertiesAreRejected()
    {
        GridHighlightData rule = BuildRule(false, "Hit Lightning");
        var item = new ItemPropertiesData("a magic item\nHit Lightning 50%\nDamage Increase 40%");

        rule.IsMatch(item).Should().BeFalse();
    }

    [Fact]
    public void NoExtraProperties_Matches_WhenExtraPropertiesAreRejected()
    {
        GridHighlightData rule = BuildRule(false, "Hit Lightning", "Damage Increase", "Lower Reagent Cost");
        var item = new ItemPropertiesData("a magic item\nHit Lightning 50%\nDamage Increase 40%");

        rule.IsMatch(item).Should().BeTrue();
    }

    [Fact]
    public void ConfiguredSkillProperty_Matches()
    {
        GridHighlightData rule = BuildRule(false, "Swordsmanship");
        var item = new ItemPropertiesData("a magic item\nSwordsmanship +5");

        rule.IsMatch(item).Should().BeTrue();
    }

    [Fact]
    public void ConfiguredPropertyOutsideKnownLists_IsRecognized()
    {
        // Custom shard properties are not in any configured list, but a rule that names one still matches it.
        GridHighlightData rule = BuildRule(false, "Bleed");
        var item = new ItemPropertiesData("a magic item\nBleed 10");

        rule.IsMatch(item).Should().BeTrue();
    }

    [Fact]
    public void SkillProperties_CountTowardPropertyCount()
    {
        GridHighlightData withinMax = BuildRuleWithCounts("Hit Lightning", 2);
        GridHighlightData aboveMax = BuildRuleWithCounts("Hit Lightning", 1);
        var item = new ItemPropertiesData("a magic item\nHit Lightning 50%\nSwordsmanship +5");

        withinMax.IsMatch(item).Should().BeTrue();
        aboveMax.IsMatch(item).Should().BeFalse();
    }

    [Fact]
    public void PropertyBelowMinimumValue_RejectsMatch_WhenExtraPropertiesAreRejected()
    {
        GridHighlightData rule = BuildRuleWithMinimums(("Hit Lightning", 20), ("Damage Increase", 40));
        var item = new ItemPropertiesData("a magic item\nHit Lightning 10%\nDamage Increase 50%");

        rule.IsMatch(item).Should().BeFalse();
    }

    [Fact]
    public void PropertyAtMinimumValue_Matches_WhenExtraPropertiesAreRejected()
    {
        GridHighlightData rule = BuildRuleWithMinimums(("Hit Lightning", 20), ("Damage Increase", 40));
        var item = new ItemPropertiesData("a magic item\nHit Lightning 20%\nDamage Increase 50%");

        rule.IsMatch(item).Should().BeTrue();
    }

    [Fact]
    public void RegexPropertyBelowMinimumValue_RejectsMatch_WhenExtraPropertiesAreRejected()
    {
        GridHighlightData rule = BuildRuleWithMinimums(("$Hit .*", 20), ("Damage Increase", 40));
        var item = new ItemPropertiesData("a magic item\nHit Lightning 10%\nDamage Increase 50%");

        rule.IsMatch(item).Should().BeFalse();
    }

    private static GridHighlightData BuildRuleWithMinimums(params (string Name, int MinValue)[] properties)
    {
        var entry = new GridHighlightSetupEntry
        {
            AcceptExtraProperties = false,
            MinimumMatchingProperty = 1
        };

        foreach ((string name, int minValue) in properties)
            entry.Properties.Add(new GridHighlightProperty { Name = name, MinValue = minValue, IsOptional = true });

        return new GridHighlightData(entry);
    }

    private static GridHighlightData BuildRuleWithCounts(string propertyName, int maximumProperty)
    {
        var entry = new GridHighlightSetupEntry
        {
            AcceptExtraProperties = true,
            MinimumMatchingProperty = 1,
            MaximumProperty = maximumProperty
        };

        entry.Properties.Add(new GridHighlightProperty { Name = propertyName, IsOptional = true });

        return new GridHighlightData(entry);
    }
}
