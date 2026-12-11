using MarkdownMkII.Core.Preview;
using MarkdownMkII.Preview;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class CodeRunsTests
{
    [Fact]
    public void SpacesAndRepeatedKindsShareOneRun()
    {
        // "int  count;": keyword, two one-character spaces, identifier, punctuation.
        var runs = CodeRuns.Build("int  count;",
        [
            new(0, 3, CodeTokenKind.Keyword),
            new(3, 1, CodeTokenKind.Plain),
            new(4, 1, CodeTokenKind.Plain),
            new(5, 5, CodeTokenKind.Plain),
            new(10, 1, CodeTokenKind.Punctuation)
        ]);

        Assert.Equal(
        [
            new CodeRun(0, 5, CodeTokenKind.Keyword),
            new CodeRun(5, 5, CodeTokenKind.Plain),
            new CodeRun(10, 1, CodeTokenKind.Punctuation)
        ], runs);
    }

    [Fact]
    public void OverlappingTokensDoNotRepeatText()
    {
        const string code = "abcdefgh";
        var runs = CodeRuns.Build(code, [new(0, 5, CodeTokenKind.Keyword), new(3, 4, CodeTokenKind.String), new(20, 2, CodeTokenKind.Number)]);

        Assert.Equal(code, string.Concat(runs.Select(run => code.Substring(run.Start, run.Length))));
        Assert.Equal([new CodeRun(0, 5, CodeTokenKind.Keyword), new CodeRun(5, 2, CodeTokenKind.String), new CodeRun(7, 1, CodeTokenKind.Plain)], runs);
    }

    [Fact]
    public void LongCodeIsOnePlainRun()
    {
        var code = new string('x', CodeRuns.MaxColoredLength + 1);
        var tokens = Enumerable.Range(0, code.Length).Select(i => new CodeToken(i, 1, i % 2 == 0 ? CodeTokenKind.Keyword : CodeTokenKind.String)).ToList();

        Assert.Equal([new CodeRun(0, code.Length, CodeTokenKind.Plain)], CodeRuns.Build(code, tokens));
    }

    [Fact]
    public void UntokenizedCodeIsOnePlainRun()
    {
        Assert.Equal([new CodeRun(0, 3, CodeTokenKind.Plain)], CodeRuns.Build("abc", []));
        Assert.Empty(CodeRuns.Build(string.Empty, [new(0, 1, CodeTokenKind.Keyword)]));
    }
}
