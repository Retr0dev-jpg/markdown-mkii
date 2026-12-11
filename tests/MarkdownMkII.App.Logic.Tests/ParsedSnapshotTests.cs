using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Storage;
using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class ParsedSnapshotTests
{
    private const string Id = "note-id";

    private static NoteEditorViewModel Note(string markdown)
    {
        var tab = new NoteEditorViewModel();
        var summary = new NoteSummary(Id, "Note", "", DateTimeOffset.UtcNow, false, NoteColor.None, null, null, [], false, false);
        tab.LoadArchiveNote(new(summary, markdown, 1, DateTimeOffset.UtcNow));
        return tab;
    }

    // What ArchiveAssets.PreviewContextAsync builds before every preview refresh.
    private static NotePreviewContext Context(NoteEditorViewModel tab, params EmbeddedNote[] others)
    {
        var embedded = new Dictionary<string, EmbeddedNote>(StringComparer.OrdinalIgnoreCase) { [Id] = new(Id, "", tab.Text) };
        foreach (var other in others) embedded[other.Id] = other;
        return new(Id, embedded);
    }

    [Fact]
    public void PreviewRefreshRightAfterAnEditReusesTheEditParse()
    {
        var tab = Note("# A\n");
        tab.NoteResources = Context(tab);
        tab.Reparse();

        tab.ApplyEdit(new EditResult("# B\n", 4, 0));
        var parsed = tab.Parsed;
        tab.NoteResources = Context(tab);
        tab.Reparse();

        Assert.Same(parsed, tab.Parsed);
        Assert.Equal("B", Assert.Single(tab.Outline).Title);
    }

    [Fact]
    public void LocalFileRefreshAfterAnEditReusesTheEditParse()
    {
        var tab = new NoteEditorViewModel();
        tab.LoadLocalFile(new() { Path = Path.Combine(Path.GetTempPath(), "reuse.md"), Text = "# A\n" });

        tab.ApplyEdit(new EditResult("# B\n", 4, 0));
        var parsed = tab.Parsed;
        tab.Reparse();

        Assert.Same(parsed, tab.Parsed);
    }

    [Fact]
    public void LaterRefreshesParseAgain()
    {
        var tab = Note("# A\n");
        tab.ApplyEdit(new EditResult("# B\n", 4, 0));
        tab.Reparse();
        var reused = tab.Parsed;

        // Refresh preview must still pick up files or embeds that changed meanwhile.
        tab.Reparse();

        Assert.NotSame(reused, tab.Parsed);
    }

    [Fact]
    public void ChangedEmbedsParseAgain()
    {
        var tab = Note("# A\n\n![[Other]]\n");
        tab.NoteResources = Context(tab);
        tab.Reparse();
        tab.ApplyEdit(new EditResult("# B\n\n![[Other]]\n", 4, 0));
        var parsed = tab.Parsed;

        tab.NoteResources = Context(tab, new EmbeddedNote("other-id", "Other", "Embedded body"));
        tab.Reparse();

        Assert.NotSame(parsed, tab.Parsed);
    }

    [Fact]
    public void EmbeddingASectionOfTheSameNoteShowsTheEditedText()
    {
        var tab = Note("# A\nold\n\n# B\n![[#A]]\n");
        tab.NoteResources = Context(tab);
        tab.Reparse();

        tab.ApplyEdit(new EditResult("# A\nnew\n\n# B\n![[#A]]\n", 0, 0));

        var embed = tab.Preview!.Blocks.OfType<ParagraphBlockIr>().SelectMany(p => p.Inlines).OfType<WikiEmbedInline>().Single();
        var text = string.Concat(embed.Children.OfType<ParagraphBlockIr>().SelectMany(p => p.Inlines).OfType<TextInline>().Select(t => t.Text));
        Assert.Equal("new", text);
    }

    [Fact]
    public void ClearingTheContextOnLockPreventsReuse()
    {
        var tab = Note("# A\n");
        tab.NoteResources = Context(tab, new EmbeddedNote("secret-id", "Secret", "secret text"));
        tab.Reparse();
        tab.ApplyEdit(new EditResult("# B\n", 4, 0));
        var parsed = tab.Parsed;

        tab.NoteResources = null;
        tab.Reparse();

        Assert.NotSame(parsed, tab.Parsed);
    }
}
