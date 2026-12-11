using MarkdownMkII.Core.Editor;

namespace MarkdownMkII.Core.Tests;

public class ScrollSyncDroppedFrameTests
{
    [Fact]
    public void A_Pending_Sync_Whose_Frame_Is_Dropped_Blocks_Later_Syncs_Until_Taken()
    {
        var gate = new ScrollSyncGate();
        Assert.True(gate.Changed(ScrollPane.Editor, intermediate: false));
        // The frame never runs (locked or unloaded page): later scrolls queue nothing.
        Assert.False(gate.Changed(ScrollPane.Preview, intermediate: false));
        Assert.False(gate.Changed(ScrollPane.Editor, intermediate: false));
        // EditorPage.QueueFrame therefore takes the pending sync when it drops the frame.
        gate.Take();
        Assert.True(gate.Changed(ScrollPane.Preview, intermediate: false));
        Assert.Equal(ScrollPane.Preview, gate.Take());
    }
}
