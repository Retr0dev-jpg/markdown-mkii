using MarkdownMkII.Core.Text;
using MarkdownMkII.Storage;
using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class TitleStemTests
{
    private static string? ExpandFileName(NoteEditorViewModel tab)
        => MarkdownSnippets.TryExpand(":filename", 9, fileName: tab.SnippetFileName)?.Text;

    [Fact]
    public void FileNameSnippetKeepsDotsInNoteTitles()
    {
        var tab = new NoteEditorViewModel();
        var summary = new NoteSummary("id", "Release 1.2", "", DateTimeOffset.UtcNow, false, NoteColor.None, null, null, [], false, false);
        tab.LoadArchiveNote(new(summary, "", 1, DateTimeOffset.UtcNow));

        Assert.Equal("Release 1.2", ExpandFileName(tab));
    }

    [Fact]
    public void FileNameSnippetStripsOnlyTheExtensionOfALocalFile()
    {
        var tab = new NoteEditorViewModel();
        tab.LoadLocalFile(new() { Path = Path.Combine(Path.GetTempPath(), "notes.v2.md"), Text = "" });

        Assert.Equal("notes.v2", ExpandFileName(tab));
    }
}
