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
