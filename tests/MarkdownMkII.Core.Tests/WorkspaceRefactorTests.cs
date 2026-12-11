using System.Collections.Specialized;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Models;
using MarkdownMkII.Core.Services;

namespace MarkdownMkII.Core.Tests;

public sealed class WorkspaceRefactorTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "markdown-mkii-refactor-" + Guid.NewGuid().ToString("N"));

    public WorkspaceRefactorTests() => Directory.CreateDirectory(root);

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void Enumeration_HonorsAlreadyCancelledToken()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => WorkspaceScanner.EnumerateMarkdownFiles(root, cancellationToken: cancellation.Token));
    }

    [Fact]
    public void UniqueMarkdownPath_AlsoAvoidsDirectoryCollisions()
    {
        Directory.CreateDirectory(Path.Combine(root, "note.md"));
        Assert.Equal(Path.Combine(root, "note 2.md"), DocumentStore.UniqueMarkdownPath(root, "note"));
    }

    [Fact]
    public void MarkdownHrefRewrite_DoesNotDoubleEncodeHtmlEntities()
    {
        Assert.Equal("href=\"A&amp;B.html#one&amp;two\"",
            ExportHtmlService.RewriteMarkdownHrefs("href=\"A&amp;B.md#one&amp;two\""));
    }
}

public sealed class WikiCompletionRefactorTests
{
    [Fact]
    public void HeadingLookup_UsesMarkdownOutlineIncludingSetextAndExcludingCode()
    {
        const string markdown = "```md\n# Example\n```\n\nReal title\n==========\n\n## Child **heading**\ntext\n\n# Next\nend";
        Assert.Equal("Real title", WikiIndex.NoteTitle("note.md", markdown));
        Assert.False(WikiIndex.ContainsHeading(markdown, "Example"));
        Assert.True(WikiIndex.ContainsHeading(markdown, "child-heading"));
        var section = WikiIndex.ExtractHeadingSection(markdown, "real-title");
        Assert.StartsWith("Real title\n", section);
        Assert.Contains("## Child **heading**", section);
        Assert.DoesNotContain("# Next", section);
    }

    [Fact]
    public void PartialTarget_IsSafeAtEveryCaretPosition()
    {
        const string text = "[[note#Heading|Alias]] tail";
        for (var caret = 0; caret <= text.Length; caret++)
        {
            var result = WikiSuggest.PartialTarget(text, caret);
            if (caret < 2 || caret > text.IndexOf("]]", StringComparison.Ordinal)) Assert.Null(result);
        }
        Assert.Null(WikiSuggest.PartialTarget(string.Empty, 0));
    }

    [Fact]
    public void Completion_PreservesBothHeadingAndAlias()
    {
        const string text = "[[old#Heading|Alias]]";
        Assert.Equal("old", WikiSuggest.PartialTarget(text, text.IndexOf("]]", StringComparison.Ordinal)));
        Assert.Equal("[[new#Heading|Alias]]", WikiSuggest.Complete(text, 5, "new").Text);
    }

    [Fact]
    public void Completion_AfterClosedLinkDoesNotRewriteEarlierContent()
    {
        const string text = "[[first]] tail";
        Assert.StartsWith(text, WikiSuggest.Complete(text, text.Length, "second").Text);
    }

    [Fact]
    public void Completion_DoesNotConsumeAFollowingLine()
    {
        const string text = "[[first\nother text]]";
        Assert.Equal("[[second]]\nother text]]", WikiSuggest.Complete(text, 7, "second").Text);
        Assert.Null(WikiSuggest.PartialTarget("[[first\rnext", 12));
    }

    [Fact]
    public void HeadingOnlyLinks_ConvertToLocalAnchors()
        => Assert.Equal("[Heading](#Heading)", WikiLinks.ToMarkdownLinks("[[#Heading]]"));

    [Fact]
    public void LinkConversion_PreservesRelativeDirectories()
        => Assert.Equal("[[notes/Target|Label]]", WikiLinks.ToWikilinks("[Label](notes/Target.md)"));

    [Fact]
    public void WikiLinkScanning_RejectsMultilineLinks()
        => Assert.Empty(WikiLinks.Find("[[First\nSecond]] [[First#Part\rOther]] [[First|One\nTwo]]"));

    [Fact]
    public void BulkReplace_SnapshotsLazySelfEnumerationAndSendsOneReset()
    {
        var collection = new BulkObservableCollection<int> { 1, 2, 3 };
        var notifications = new List<NotifyCollectionChangedAction>();
        collection.CollectionChanged += (_, args) => notifications.Add(args.Action);
        collection.ReplaceAll(collection.Where(value => value > 1));
        Assert.Equal([2, 3], collection);
        Assert.Equal([NotifyCollectionChangedAction.Reset], notifications);
    }

    [Fact]
    public void BulkReplace_FailedEnumerationLeavesOriginalCollectionIntact()
    {
        var collection = new BulkObservableCollection<int> { 1, 2 };
        Assert.Throws<InvalidOperationException>(() => collection.ReplaceAll(FailingSequence()));
        Assert.Equal([1, 2], collection);

        static IEnumerable<int> FailingSequence()
        {
            yield return 3;
            throw new InvalidOperationException("enumeration failed");
        }
    }
}
