using MarkdownMkII.Preview;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class PreviewSnapshotTests
{
    private const string Rendered = "# Tasks\n\n- [ ] Pay rent\n- [ ] Call bank\n";

    [Fact]
    public void AToggleFromAStalePreviewIsRefusedWhenItsLineMoved()
        => Assert.False(PreviewSnapshot.SameLine(Rendered, "New line\n" + Rendered, 2));

    [Fact]
    public void EditsElsewhereKeepTheLineValid()
    {
        Assert.True(PreviewSnapshot.SameLine(Rendered, Rendered, 2));
        Assert.True(PreviewSnapshot.SameLine(Rendered, Rendered + "- [ ] More\n", 3));
        Assert.True(PreviewSnapshot.SameLine(Rendered, Rendered.Replace("# Tasks", "# To do"), 2));
    }

    [Fact]
    public void MissingTextsAndLinesAreRefused()
    {
        Assert.False(PreviewSnapshot.SameLine(null, Rendered, 2));
        Assert.False(PreviewSnapshot.SameLine(Rendered, null, 2));
        Assert.False(PreviewSnapshot.SameLine(Rendered, "# Tasks", 2));
        Assert.False(PreviewSnapshot.SameLine(Rendered, Rendered + "x", -1));
    }
}
