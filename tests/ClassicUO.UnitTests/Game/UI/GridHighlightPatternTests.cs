using ClassicUO.Game.UI.Gumps.GridHighLight;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Game.UI;

public class GridHighlightPatternTests
{
    [Theory]
    [InlineData("$Some name", true)]
    [InlineData("$", true)]
    [InlineData("Some name", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsRegex_DetectsDollarPrefix(string raw, bool expected) =>
        GridHighlightPattern.IsRegex(raw).Should().Be(expected);

    [Fact]
    public void Literal_MatchesExactIgnoringCase()
    {
        GridHighlightPattern pattern = GridHighlightPattern.Parse("Quiver of Blight");

        pattern.IsRegexRule.Should().BeFalse();
        pattern.IsMatch("quiver of blight").Should().BeTrue();
        pattern.IsMatch("exquisite quiver of blight").Should().BeFalse();
    }

    [Fact]
    public void Literal_IsTrimmed()
    {
        GridHighlightPattern pattern = GridHighlightPattern.Parse("  shovel  ");

        pattern.IsMatch("shovel").Should().BeTrue();
    }

    [Fact]
    public void Regex_MatchesUnanchoredAndIgnoringCase()
    {
        GridHighlightPattern pattern = GridHighlightPattern.Parse("$Some name");

        pattern.IsRegexRule.Should().BeTrue();
        pattern.IsMatch("some name").Should().BeTrue();
        pattern.IsMatch("a Some Name indeed").Should().BeTrue();
        pattern.IsMatch("some other").Should().BeFalse();
    }

    [Fact]
    public void Regex_SupportsAnchorsAndAlternation()
    {
        GridHighlightPattern anchored = GridHighlightPattern.Parse("$^a chest$");

        anchored.IsMatch("a chest").Should().BeTrue();
        anchored.IsMatch("a chest of drawers").Should().BeFalse();

        GridHighlightPattern alternation = GridHighlightPattern.Parse("$(ring|bracelet) of");

        alternation.IsMatch("ring of the mage").Should().BeTrue();
        alternation.IsMatch("bracelet of the mage").Should().BeTrue();
        alternation.IsMatch("necklace of the mage").Should().BeFalse();
    }

    [Fact]
    public void Regex_KeepsEscapesIntact()
    {
        // Lowercasing the body would corrupt \D into \d and invert the match.
        GridHighlightPattern pattern = GridHighlightPattern.Parse(@"$\D+");

        pattern.IsMatch("abc").Should().BeTrue();
        pattern.IsMatch("123").Should().BeFalse();
    }

    [Fact]
    public void SubstringMatch_ChecksBothInputs()
    {
        GridHighlightPattern pattern = GridHighlightPattern.Parse("hit lightning");

        pattern.MatchesEither("hit lightning", "").Should().BeTrue();
        pattern.MatchesEither("", "hit lightning 50%").Should().BeTrue();
        pattern.MatchesEither("hit fireball", "hit fireball 40%").Should().BeFalse();
    }

    [Fact]
    public void InvalidRegex_NeverMatchesInsteadOfThrowing()
    {
        GridHighlightPattern pattern = GridHighlightPattern.Parse("$[unclosed");

        pattern.IsMatch("anything").Should().BeFalse();
        pattern.MatchesEither("anything", "anything else").Should().BeFalse();
    }
}
