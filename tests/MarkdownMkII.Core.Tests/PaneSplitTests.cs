using MarkdownMkII.Core.Editor;
using MarkdownMkII.Core.Models;

namespace MarkdownMkII.Core.Tests;

public class PaneSplitTests
{
    [Theory]
    [InlineData(EditorViewMode.Editor)]
    [InlineData(EditorViewMode.Preview)]
    [InlineData(EditorViewMode.Split)]
    public void The_Outline_Splitter_Stores_Only_The_Outline_Width(EditorViewMode mode)
    {
        // In Editor view the preview column is 0 wide: its ratio must not be rebuilt from that.
        var layout = PaneSplit.End(Splitter.Outline, mode, outlineShown: true, editorSize: 900, previewSize: 0, outlineWidth: 260);
        Assert.Equal(new SplitLayout(null, null, 260), layout);
    }

    [Theory]
    [InlineData(EditorViewMode.Split)]
    [InlineData(EditorViewMode.SplitVertical)]
    public void The_Editor_Splitter_Stores_Only_The_Pane_Ratio(EditorViewMode mode)
    {
        // A hidden outline is 0 wide: storing it would open a 140 px blank column.
        var layout = PaneSplit.End(Splitter.EditorPreview, mode, outlineShown: false, editorSize: 600, previewSize: 200, outlineWidth: 0);
        Assert.Equal(new SplitLayout(1.5, 0.5, null), layout);
    }

    [Fact]
    public void A_Drag_That_Cannot_Apply_Stores_Nothing()
    {
        Assert.Equal(default, PaneSplit.End(Splitter.Outline, EditorViewMode.Split, outlineShown: false, 600, 200, 0));
        Assert.Equal(default, PaneSplit.End(Splitter.EditorPreview, EditorViewMode.Editor, outlineShown: true, 900, 0, 220));
    }

    [Fact]
    public void Ratios_And_Widths_Stay_In_Range()
    {
        Assert.Equal(new SplitLayout(1.6, 0.4, null), PaneSplit.End(Splitter.EditorPreview, EditorViewMode.Split, false, 800, 200, 0));
        Assert.Equal(0.2, PaneSplit.End(Splitter.EditorPreview, EditorViewMode.Split, false, 2000, 0, 0).PreviewStar);
        Assert.Equal(PaneSplit.MinOutlineWidth, PaneSplit.End(Splitter.Outline, EditorViewMode.Editor, true, 0, 0, 20).OutlineWidth);
        Assert.Equal(PaneSplit.MaxOutlineWidth, PaneSplit.End(Splitter.Outline, EditorViewMode.Editor, true, 0, 0, 900).OutlineWidth);
    }

    [Theory]
    [InlineData(220, -30, 250)]
    [InlineData(220, 30, 190)]
    [InlineData(220, 200, 140)]
    [InlineData(220, -400, 480)]
    public void Dragging_The_Outline_Splitter_Resizes_Only_The_Outline(double start, double delta, double expected)
        => Assert.Equal(expected, PaneSplit.DragOutline(start, delta));
}
