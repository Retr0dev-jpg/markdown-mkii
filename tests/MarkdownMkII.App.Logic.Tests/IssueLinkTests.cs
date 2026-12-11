using MarkdownMkII.Services;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class IssueLinkTests
{
    private static string Body(Uri issue) => Uri.UnescapeDataString(issue.Query["?body=".Length..]);

    [Fact]
    public void LongReportsAreCutAtALineSoTheEscapedUrlStaysShort()
    {
        const string line = "| Archive | schema 3 · SQLite 3.46 · wal · 12 MB + WAL 0 B |";
        var issue = AppLinks.NewIssue(string.Join("\n", Enumerable.Repeat(line, 400)));

        Assert.True(issue.Query.Length <= 6006, issue.Query.Length.ToString());
        var body = Body(issue);
        Assert.EndsWith("\n…", body);
        Assert.All(body[..^2].Split('\n'), kept => Assert.Equal(line, kept));
    }

    [Fact]
    public void ALineLongerThanTheLimitIsCutWithinIt()
    {
        var issue = AppLinks.NewIssue(new string('é', 10_000));
        Assert.True(issue.Query.Length <= 6006, issue.Query.Length.ToString());
        Assert.StartsWith("ééé", Body(issue));
    }

    [Fact]
    public void ShortReportsAreKeptWhole()
        => Assert.Equal("Version 1.0 · crash\nline 2", Body(AppLinks.NewIssue("Version 1.0 · crash\nline 2")));
}
