using MarkdownMkII.Core.Text;
using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class SaveFailureTests
{
    [Fact]
    public void SavingACopyMovesTheTabToTheCopy()
    {
        var tab = new NoteEditorViewModel();
        tab.LoadLocalFile(new() { Path = Path.Combine(Path.GetTempPath(), "readonly.md"), Text = "Saved" });
        tab.SetTextFromEditor("Saved and edited", 16, 0);
        var copy = Path.Combine(Path.GetTempPath(), "copy.v2.md");
        var written = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

        tab.MoveLocalFile(copy, written, tab.CaptureSaveSnapshot());

        Assert.Equal(copy, tab.FilePath);
        Assert.Equal("copy.v2", tab.Title);
        Assert.Equal(written, tab.FileWriteTimeUtc);
        Assert.False(tab.IsDirty);
        Assert.Equal("Saved and edited", tab.Text);
    }

    [Fact]
    public void SavedTextIsWhatDiscardingReturnsTo()
    {
        var tab = new NoteEditorViewModel();
        tab.LoadLocalFile(new() { Path = Path.Combine(Path.GetTempPath(), "a.md"), Text = "On disk" });
        tab.SetTextFromEditor("Unsaved", 7, 0);

        Assert.Equal("On disk", tab.SavedText);
        tab.ApplyEdit(new EditResult(tab.SavedText!, 0, 0));
        Assert.False(tab.IsDirty);
        Assert.True(tab.CanUndo);
    }
}
