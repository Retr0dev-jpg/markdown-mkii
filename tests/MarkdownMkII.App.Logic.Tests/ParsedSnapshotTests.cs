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

    [Fact]
    public void EditorModeParseKeepsOutlineAndWarningsWithoutBuildingThePreview()
    {
        var tab = Note("# A\n\ntext \n");

        tab.Reparse(includePreview: false);

        Assert.False(tab.HasPreview);
        Assert.Empty(tab.Preview!.Blocks);
        Assert.Equal("A", Assert.Single(tab.Outline).Title);
        Assert.NotEmpty(tab.Parsed!.Diagnostics);
        tab.Reparse();
        Assert.True(tab.HasPreview);
        Assert.NotEmpty(tab.Preview!.Blocks);
    }

    [Fact]
    public void EditorModeRefreshReusesTheParseOfTheEditBeforeIt()
    {
        var tab = Note("# A\n");
        tab.ApplyEdit(new EditResult("# B\n", 4, 0));
        var parsed = tab.Parsed;

        tab.Reparse(includePreview: false);

        Assert.Same(parsed, tab.Parsed);
        Assert.True(tab.HasPreview);
    }

    [Fact]
    public void EnsurePreviewParsesAgainAfterAnEditorModeParse()
    {
        var tab = Note("# A\n\ntext\n");
        tab.Reparse(includePreview: false);

        tab.EnsurePreview();

        Assert.True(tab.HasPreview);
        Assert.NotEmpty(tab.Preview!.Blocks);
    }

    [Fact]
    public void EnsureParsedRefreshesTheOutlineAfterTyping()
    {
        var tab = Note("# A\n");
        tab.SetTextFromEditor("# A\n# B\n", 8, 0);
        Assert.Single(tab.Outline);

        tab.EnsureParsed();

        Assert.Equal(["A", "B"], tab.Outline.Select(node => node.Title));
    }

    [Fact]
    public void PreviewLinesAreMappedToTheCurrentText()
    {
        var tab = Note("- [ ] one\n- [ ] two\n");
        // Typing does not parse: the preview still shows the tasks on lines 0 and 1.
        tab.SetTextFromEditor("x\ny\n- [ ] one\n- [ ] two\n", 4, 0);

        Assert.Equal(3, tab.CurrentLine(1));
        Assert.Equal(2, tab.CurrentLine(0));
    }

    [Theory]
    [InlineData("a\nb\nc\n", "a\nb\nc\n", 1, 1)]
    [InlineData("- [ ] a\n- [ ] a\n", "new\n- [ ] a\n- [ ] a\n", 1, 2)]
    [InlineData("- [ ] a\n- [ ] b\n", "- [ ] b\n", 1, 0)]
    [InlineData("- [ ] a\n- [ ] b\n", "- [ ] a\n- [ ] changed\n", 1, null)]
    [InlineData("a\n", "a\nb\n", 5, null)]
    public void RelocatedLineIsTheSameOccurrenceOfTheSameContent(string snapshot, string current, int line, int? expected)
        => Assert.Equal(expected, EditorRules.RelocateLine(snapshot, current, line));
}
