using MarkdownMkII.Core.Preview;
using MarkdownMkII.Preview;
using MarkdownMkII.Storage;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class EmbedContextTests
{
    [Fact]
    public async Task EmbedsWithAnExtensionOrEscapesAreFound()
    {
        var archive = new FakeArchive();
        archive.Add("m1", "Meeting notes", "# Decisions\n\nShip it.");
        archive.Add("ab", "A B", "Body of A B.");
        const string markdown = "![[Meeting notes.md]]\n\n![[A%20B]]\n\n![[Meeting notes.md#Decisions]]";

        var context = await archive.Builder().BuildAsync("root", markdown);

        Assert.Equal("m1", context.Resolve("Meeting notes")?.Id);
        Assert.Equal("ab", context.Resolve("A%20B")?.Id);
        var embeds = PreviewBuilder.Build(markdown, notes: context).Blocks
            .OfType<ParagraphBlockIr>().SelectMany(p => p.Inlines).OfType<WikiEmbedInline>().ToList();
        Assert.Equal(3, embeds.Count);
        Assert.All(embeds, embed => Assert.False(embed.Missing));
    }

    [Fact]
    public async Task DirectEmbedsStopAtTheNoteLimit()
    {
        var archive = new FakeArchive();
        for (var i = 0; i < 40; i++) archive.Add("n" + i, "Note " + i, "Body " + i);
        var markdown = string.Join("\n\n", Enumerable.Range(0, 40).Select(i => "![[Note " + i + "]]"));

        var context = await archive.Builder().BuildAsync("root", markdown);

        Assert.Equal(EmbedContextBuilder.MaxNotes, archive.Loaded.Count);
        Assert.Equal(EmbedContextBuilder.MaxNotes, context.Embedded.Values.Select(n => n.Id).Distinct().Count(id => id != "root"));
    }

    [Fact]
    public async Task NestedEmbedsCountNotesNotAliases()
    {
        // A hub embeds five notes, each embedding five more: 30 distinct notes, under the limit.
        var archive = new FakeArchive();
        for (var i = 0; i < 5; i++)
        {
            archive.Add("c" + i, "Child " + i, string.Join("\n\n", Enumerable.Range(0, 5).Select(j => "![[Leaf " + i + "-" + j + "]]")));
            for (var j = 0; j < 5; j++) archive.Add("l" + i + j, "Leaf " + i + "-" + j, "Leaf body");
        }

        await archive.Builder().BuildAsync("root", string.Join("\n\n", Enumerable.Range(0, 5).Select(i => "![[Child " + i + "]]")));

        Assert.Equal(30, archive.Loaded.Count);
    }

    [Fact]
    public async Task EmbedsStopAtTheDepthLimit()
    {
        var archive = new FakeArchive();
        for (var i = 1; i <= 6; i++) archive.Add("d" + i, "Level " + i, i < 6 ? "![[Level " + (i + 1) + "]]" : "Bottom");

        await archive.Builder().BuildAsync("root", "![[Level 1]]");

        Assert.Equal(["d1", "d2", "d3", "d4"], archive.Loaded);
    }

    [Fact]
    public async Task LockedNotesAreNotLoadedAndOversizedOnesNotEmbedded()
    {
        var archive = new FakeArchive();
        archive.Add("p", "Private", "secret", locked: true);
        archive.Add("big", "Big", new string('x', EmbedContextBuilder.MaxNoteLength + 1));

        var context = await archive.Builder().BuildAsync("root", "![[Private]]\n\n![[Big]]");

        Assert.Equal("locked", context.Resolve("Private")?.Markdown);
        Assert.Null(context.Resolve("Big"));
        Assert.Equal(["big"], archive.Loaded);
    }

    [Fact]
    public async Task OversizedNotesCountTowardTheNoteLimit()
    {
        var archive = new FakeArchive();
        for (var i = 0; i < 40; i++) archive.Add("n" + i, "Log " + i, new string('x', EmbedContextBuilder.MaxNoteLength + 1));

        await archive.Builder().BuildAsync("root", string.Join("\n\n", Enumerable.Range(0, 40).Select(i => "![[Log " + i + "]]")));

        Assert.Equal(EmbedContextBuilder.MaxNotes, archive.Loaded.Count);
    }

    [Fact]
    public async Task ARepeatedOversizedNoteIsReadAndCountedOnce()
    {
        var archive = new FakeArchive();
        archive.Add("big", "Big", new string('x', EmbedContextBuilder.MaxNoteLength + 1));
        archive.Add("small", "Small", "Small body");
        var markdown = string.Join("\n\n", Enumerable.Repeat("![[Big]]\n\n![[Big.md]]", 20)) + "\n\n![[Small]]";

        var context = await archive.Builder().BuildAsync("root", markdown);

        Assert.Equal(["big", "small"], archive.Loaded);
        Assert.Equal("Small body", context.Resolve("Small")?.Markdown);
    }

    [Fact]
    public async Task CacheReusesTheContextWhileEmbedsAreUnchanged()
    {
        var archive = new FakeArchive();
        archive.Add("b", "B", "B body");
        var cache = new EmbedContextCache();
        var version = cache.Version;
        cache.Set(version, "root", 7, "![[B]] first", await archive.Builder().BuildAsync("root", "![[B]] first"));

        var reused = cache.Get("root", 7, "![[B]] edited");

        Assert.NotNull(reused);
        Assert.Equal("B body", reused.Resolve("B")?.Markdown);
        // Self-embeds read the open note: the cached context carries its current text.
        Assert.Equal("![[B]] edited", reused.Resolve("root")?.Markdown);
        Assert.Null(cache.Get("root", 7, "![[B]] ![[C]]"));
        Assert.Null(cache.Get("root", 8, "![[B]] edited"));
        Assert.Null(cache.Get("other", 7, "![[B]] edited"));
    }

    [Fact]
    public void CacheKeepsTheContextOnlyWhenTheOpenNoteIsSaved()
    {
        var cache = new EmbedContextCache();
        // B embeds the open note back under its title, "Home".
        var context = new NotePreviewContext("root", new Dictionary<string, EmbeddedNote>(StringComparer.OrdinalIgnoreCase)
        {
            ["root"] = new("root", "", "old"),
            ["b"] = new("b", "B", "![[Home]]"),
            ["B"] = new("b", "B", "![[Home]]"),
            ["Home"] = new("root", "", "old")
        });
        cache.Set(cache.Version, "root", 1, "![[B]]", context);

        cache.OnArchiveChanged(content: true, ["root"]);
        Assert.Equal("new ![[B]]", cache.Get("root", 1, "new ![[B]]")?.Resolve("Home")?.Markdown);

        cache.OnArchiveChanged(content: true, ["b"]);
        Assert.Null(cache.Get("root", 1, "![[B]]"));

        cache.Set(cache.Version, "root", 1, "![[B]]", context);
        cache.OnArchiveChanged(content: false, ["root"]);
        Assert.Null(cache.Get("root", 1, "![[B]]"));
    }

    [Fact]
    public void CacheIgnoresAContextBuiltBeforeAnInvalidation()
    {
        var cache = new EmbedContextCache();
        var version = cache.Version;
        cache.Clear();

        cache.Set(version, "root", 1, "![[B]]", new NotePreviewContext("root", new Dictionary<string, EmbeddedNote>()));

        Assert.Null(cache.Get("root", 1, "![[B]]"));
    }

    internal sealed class FakeArchive
    {
        private readonly List<(NoteSummary Summary, string Markdown)> notes = [];

        public List<string> Loaded { get; } = [];

        public void Add(string id, string title, string markdown, bool locked = false) =>
            notes.Add((new NoteSummary(id, title, "", DateTimeOffset.UnixEpoch, false, default, null, null, [], false, false, locked, locked), markdown));

        public EmbedContextBuilder Builder() => new(
            target =>
            {
                // NoteDatabase.ResolveAsync normalizes the same way.
                var title = Uri.UnescapeDataString(target);
                if (title.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) title = title[..^3];
                IReadOnlyList<NoteSummary> found = notes.Where(n => n.Summary.Id == title || string.Equals(n.Summary.Title, title, StringComparison.OrdinalIgnoreCase))
                    .Select(n => n.Summary).ToList();
                return Task.FromResult(found);
            },
            id =>
            {
                Loaded.Add(id);
                return Task.FromResult<string?>(notes.Single(n => n.Summary.Id == id).Markdown);
            },
            summary => new EmbeddedNote(summary.Id, summary.Title, "locked"),
            () => { });
    }
}
