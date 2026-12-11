using MarkdownMkII.Preview;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class SceneColorTests
{
    [Theory]
    [InlineData("#fff", 255, 255, 255, 255)]
    [InlineData("#F0A", 255, 255, 0, 170)]
    [InlineData("#336699", 255, 0x33, 0x66, 0x99)]
    [InlineData("#33669980", 0x80, 0x33, 0x66, 0x99)]
    public void SceneColorsAreParsed(string text, byte a, byte r, byte g, byte b)
    {
        Assert.True(SceneColor.TryParse(text, out var color));
        Assert.Equal((a, r, g, b), color);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#")]
    [InlineData("#12")]
    [InlineData("#1234")]
    [InlineData("#ggg")]
    [InlineData("#fffff ")]
    [InlineData(" #ffffff")]
    [InlineData("red")]
    public void MalformedColorsAreRejected(string? text)
        => Assert.False(SceneColor.TryParse(text, out _));
}
