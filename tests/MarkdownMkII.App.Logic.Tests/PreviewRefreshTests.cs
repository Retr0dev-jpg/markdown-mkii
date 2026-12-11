using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Storage;
using MarkdownMkII.ViewModels;
using MarkdownMkII.Views;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class PreviewRefreshTests : IDisposable
{
    private const string Id = "note-id";
    private readonly string folder = Directory.CreateTempSubdirectory("mkii-refresh-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private NoteEditorViewModel LocalFile(string text)
    {
        var tab = new NoteEditorViewModel();
        tab.LoadLocalFile(new() { Path = Path.Combine(folder, "a.md"), Text = text });
        return tab;
    }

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

    private static string EmbedText(NoteEditorViewModel tab)
    {
        var embed = tab.Preview!.Blocks.OfType<ParagraphBlockIr>().SelectMany(p => p.Inlines).OfType<WikiEmbedInline>().Single();
        return string.Concat(embed.Children.OfType<ParagraphBlockIr>().SelectMany(p => p.Inlines).OfType<TextInline>().Select(t => t.Text));
    }

    // The page's refresh with the text unchanged, as Refresh preview (F5) or a view switch runs it.
    private static void Refresh(NoteEditorViewModel tab, NotePreviewContext? previous)
    {
        if (EditorPageRules.NeedsReparse(tab, previous)) tab.Reparse();
    }

    [Fact]
    public void RefreshingALocalFileShowsAnEmbeddedFileChangedOnDisk()
    {
        var embedded = Path.Combine(folder, "b.md");
        File.WriteAllText(embedded, "old");
        var tab = LocalFile("![[b.md]]\n");
        Assert.Equal("old", EmbedText(tab));

        File.WriteAllText(embedded, "new");
        Refresh(tab, tab.NoteResources);

        Assert.Equal("new", EmbedText(tab));
    }

    [Fact]
    public void RefreshingALocalFileRightAfterAnEditReusesTheEditParse()
    {
        var tab = LocalFile("# A\n");
        tab.ApplyEdit(new EditResult("# B\n", 4, 0));
        var parsed = tab.Parsed;

        Refresh(tab, tab.NoteResources);

        Assert.Same(parsed, tab.Parsed);
    }

    [Fact]
    public void AnArchiveNoteKeepsItsParseWhileTheTextAndEmbeddedNotesAreUnchanged()
    {
        var tab = Note("# A\n\n![[Other]]\n");
        var other = new EmbeddedNote("other-id", "Other", "body");
        tab.NoteResources = Context(tab, other);
        tab.Reparse();
        var parsed = tab.Parsed;

        Assert.False(EditorPageRules.NeedsReparse(tab, Context(tab, other)));
        Assert.True(EditorPageRules.NeedsReparse(tab, Context(tab)));
        Refresh(tab, Context(tab, other));
        Assert.Same(parsed, tab.Parsed);
    }
}
