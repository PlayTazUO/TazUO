using ClassicUO.Game.Data;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Game.Data;

public class ItemWeightParserTests
{
    [Theory]
    [InlineData(1072225, "12", 12.0)]
    [InlineData(1072788, "1", 1.0)]
    [InlineData(1072789, "0.5", 0.5)]
    public void ParseArgument_ReadsWeightClilocs(int cliloc, string argument, double expected) =>
        ItemWeightParser.ParseArgument(cliloc, argument).Should().Be(expected);

    [Theory]
    [InlineData(1061170, "40")]
    [InlineData(1072789, "")]
    [InlineData(1072789, "#1072788")]
    public void ParseArgument_WithoutUsableWeight_ReturnsNull(int cliloc, string argument) =>
        ItemWeightParser.ParseArgument(cliloc, argument).Should().BeNull();

    [Theory]
    [InlineData("Weight: 1 Stone", 1.0)]
    [InlineData("Blessed\nWeight: 15 Stones", 15.0)]
    [InlineData("<basefont color=#FFCC33>Weight: 0.5 stones</basefont>", 0.5)]
    [InlineData("Contents: 5/125 items, weight 9/550 stones\nWeight: 12 stones", 12.0)]
    public void ParseText_ReadsWeightLine(string properties, double expected) =>
        ItemWeightParser.ParseText(properties).Should().Be(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Blessed")]
    public void ParseText_WithoutWeightLine_ReturnsNull(string properties) =>
        ItemWeightParser.ParseText(properties).Should().BeNull();
}
