using MarkdownMkII.Services;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class SuggestedFileNameTests
{
    [Theory]
    [InlineData("Q&A: next steps?.html", "Q&A- next steps-.html")]
    [InlineData("A/B testing\\draft.html", "A-B testing-draft.html")]
    [InlineData("<Plan> \"v2\" | *final*.html", "-Plan- -v2- - -final-.html")]
    [InlineData("tab\there.html", "tab-here.html")]
    [InlineData("Notes. .html", "Notes.html")]
    [InlineData("Ends with dots...", "Ends with dots")]
    [InlineData("CON.html", "CON_.html")]
    [InlineData("lpt1.backup.html", "lpt1_.backup.html")]
    [InlineData("Meeting notes.html", "Meeting notes.html")]
    public void ReplacesWhatWindowsRejects(string name, string expected)
        => Assert.Equal(expected, ExportPaths.SafeFileName(name, "Untitled.html"));

    [Theory]
    [InlineData("")]
    [InlineData(".html")]
    [InlineData("  .html")]
    [InlineData("...")]
    [InlineData(null)]
    public void EmptyNamesUseTheFallback(string? name)
        => Assert.Equal("Untitled.html", ExportPaths.SafeFileName(name, "Untitled.html"));

    [Fact]
    public void LongNamesKeepTheirExtension()
    {
        var name = ExportPaths.SafeFileName(new string('a', 300) + ".html", "Untitled.html");
        Assert.Equal(new string('a', 120) + ".html", name);
    }

    [Fact]
    public void TruncationDoesNotSplitASurrogatePair()
    {
        var name = ExportPaths.SafeFileName(new string('a', 119) + "😀😀.html", "Untitled.html");
        Assert.Equal(new string('a', 119) + ".html", name);
    }
}
