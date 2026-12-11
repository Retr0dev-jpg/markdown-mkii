using MarkdownMkII.Storage;
using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class NoteLineEndingTests
{
    private static NoteDocument Note(string markdown) => new(
        new NoteSummary("id", "Title", "", DateTimeOffset.UtcNow, false, NoteColor.None, null, null, [], false, false),
        markdown, 1, DateTimeOffset.UtcNow);

    [Fact]
    public void NoteStoredWithCrlfLoadsWithLfAndUnmodified()
    {
        // Windows builds once stored templated notes with CRLF; the editor model works with LF only.
        var tab = new NoteEditorViewModel();

        tab.LoadArchiveNote(Note("a\r\nb"));

        Assert.Equal("a\nb", tab.Text);
        Assert.False(tab.IsDirty);
        Assert.False(tab.CanUndo);
    }

    [Fact]
    public void LoneCarriageReturnsBecomeLineFeedsLikeOtherInputs()
    {
        var tab = new NoteEditorViewModel();

        tab.LoadArchiveNote(Note("a\rb\r\n\u2028c\n"));

        Assert.Equal("a\nb\n\u2028c\n", tab.Text);
        Assert.False(tab.IsDirty);
    }
}
