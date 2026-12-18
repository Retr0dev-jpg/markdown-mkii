using MarkdownMkII.Storage;
using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class CopySourceTests
{
    private static NoteEditorViewModel Open(bool isProtected)
    {
        var tab = new NoteEditorViewModel();
        var summary = new NoteSummary("id", "Note", "", DateTimeOffset.UtcNow, false, NoteColor.None, null, null, [], false, false, isProtected);
        tab.LoadArchiveNote(new(summary, "secret text", 1, DateTimeOffset.UtcNow));
        return tab;
    }

    [Fact]
    public void ALockThatClosesTheNoteDuringTheConfirmationKeepsItsTextOffTheClipboard()
    {
        var tab = Open(isProtected: true);
        var source = CopySource.Of(tab);

        // What a finished lock does to the open tab while the confirmation is still on screen.
        tab.ClearSensitiveState();

        Assert.True(source.IsProtected);
        Assert.False(source.CanCopy(current: null, locked: false));
    }

    [Fact]
    public void AProtectedNoteIsCopiedOnlyWhileItIsOpenAndUnlocked()
    {
        var tab = Open(isProtected: true);
        var source = CopySource.Of(tab);

        Assert.True(source.CanCopy(tab, locked: false));
        Assert.False(source.CanCopy(tab, locked: true));
        Assert.False(source.CanCopy(Open(isProtected: true), locked: false));
    }

    [Fact]
    public void AnOrdinaryNoteIsCopiedAsItWas()
    {
        var tab = Open(isProtected: false);
        var source = CopySource.Of(tab);

        Assert.False(source.IsProtected);
        Assert.True(source.CanCopy(null, locked: true));
    }
}
