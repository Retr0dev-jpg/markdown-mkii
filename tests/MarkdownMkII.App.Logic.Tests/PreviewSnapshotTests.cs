using MarkdownMkII.Core.Services;
using MarkdownMkII.Preview;
using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class PreviewSnapshotTests
{
    private const string Rendered = "- [ ] one\n- [ ] two\n";

    private static NoteEditorViewModel Note()
    {
        var tab = new NoteEditorViewModel();
        tab.LoadLocalFile(new DocumentSnapshot { Path = Path.Combine(Path.GetTempPath(), "tasks.md"), Text = Rendered });
        return tab;
    }

    [Fact]
    public void AClickOnAPreviewOfTheLastParseFollowsItsLine()
    {
        var tab = Note();
        var rendered = tab.Parsed!.Text;

        tab.SetTextFromEditor("new\n" + Rendered, 4, 0);

        Assert.True(PreviewSnapshot.MatchesParse(rendered, tab.Parsed!.Text));
        Assert.Equal(2, tab.CurrentLine(1));
    }

    [Fact]
    public void AClickOnAPreviewOlderThanTheLastParseIsRefused()
    {
        var tab = Note();
        var rendered = tab.Parsed!.Text;
        tab.SetTextFromEditor("new\n" + Rendered, 4, 0);

        // A command parses again before the preview is redrawn, then typing removes the new line: line 1 still reads
        // "two" as in the preview, but the view model would map it from the newer parse, where line 1 is "one".
        tab.EnsureParsed();
        tab.SetTextFromEditor(Rendered, 0, 0);

        Assert.Equal(0, tab.CurrentLine(1));
        Assert.False(PreviewSnapshot.MatchesParse(rendered, tab.Parsed!.Text));
    }

    [Fact]
    public void APreviewWithoutTextNeverMatches()
    {
        Assert.False(PreviewSnapshot.MatchesParse(null, Rendered));
        Assert.False(PreviewSnapshot.MatchesParse(Rendered, null));
        Assert.False(PreviewSnapshot.MatchesParse(null, null));
    }
}
