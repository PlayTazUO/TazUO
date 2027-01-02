using ClassicUO.Game.UI.Controls;
using Xunit;

namespace ClassicUO.UnitTests.Game.UI;

public class TextBoxHtmlColorTests
{
    [Theory]
    [InlineData("<basefont color=#FF0000>red</basefont>", " /c[#FF0000]red/cd")]
    [InlineData("<basefont color=\"#FF0000\">red</basefont>", " /c[#FF0000]red/cd")]
    [InlineData("< BASEFONT COLOR =#DCD490>text</ BASEFONT>", " /c[#DCD490]text/cd")]
    [InlineData("<color = \"red\">text</color>", " /c[red]text/cd")]
    [InlineData("<bodytextcolor = \"blue\">text</bodytextcolor>", " /c[blue]text/cd")]
    public void ConvertHTMLColorsToFSS_HandlesWhitespaceInTags(string input, string expected)
    {
        Assert.Equal(expected, TextBox.ConvertHTMLColorsToFSS(input));
    }

    [Fact]
    public void ConvertHtmlToFontStashSharpCommand_HandlesSpacedBaseFontTag()
    {
        Assert.Equal(" /c[#DCD490]text/cd", TextBox.ConvertHtmlToFontStashSharpCommand("< BASEFONT COLOR =#DCD490>text</ BASEFONT>"));
    }
}
