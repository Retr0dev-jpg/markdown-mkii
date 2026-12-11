using MarkdownMkII.Core.Editor;

namespace MarkdownMkII.Core.Tests;

public class ScrollSyncGateTests
{
    [Fact]
    public void User_Scroll_Queues_One_Sync_Until_Taken()
    {
        var gate = new ScrollSyncGate();
        Assert.False(gate.Changed(ScrollPane.Editor, intermediate: true));
        Assert.Null(gate.Pending);
        Assert.True(gate.Changed(ScrollPane.Editor, intermediate: false));
        Assert.False(gate.Changed(ScrollPane.Editor, intermediate: false));
        Assert.Equal(ScrollPane.Editor, gate.Take());
        Assert.Null(gate.Take());
    }

    [Fact]
    public void Driven_Pane_Echoes_Until_Its_Final_Event()
    {
        var gate = new ScrollSyncGate();
        gate.Driving(ScrollPane.Preview);
        Assert.False(gate.Changed(ScrollPane.Preview, intermediate: true));
        Assert.False(gate.Changed(ScrollPane.Preview, intermediate: false));
        Assert.Null(gate.Pending);
        Assert.True(gate.Changed(ScrollPane.Preview, intermediate: false));
        Assert.Equal(ScrollPane.Preview, gate.Pending);
    }

    [Fact]
    public void Echo_Of_One_Pane_Does_Not_Hide_The_Other()
    {
        var gate = new ScrollSyncGate();
        gate.Driving(ScrollPane.Editor);
        Assert.True(gate.Changed(ScrollPane.Preview, intermediate: false));
        Assert.Equal(ScrollPane.Preview, gate.Take());
        Assert.False(gate.Changed(ScrollPane.Editor, intermediate: false));
    }

    [Fact]
    public void Driving_Drops_A_Pending_Sync_From_The_Same_Pane()
    {
        var gate = new ScrollSyncGate();
        Assert.True(gate.Changed(ScrollPane.Editor, intermediate: false));
        gate.Driving(ScrollPane.Editor);
        Assert.Null(gate.Pending);
    }

    [Fact]
    public void Settled_And_User_Input_End_The_Echo()
    {
        var gate = new ScrollSyncGate();
        gate.Driving(ScrollPane.Editor);
        gate.Settled(ScrollPane.Editor);
        Assert.True(gate.Changed(ScrollPane.Editor, intermediate: false));
        gate.Take();

        gate.Driving(ScrollPane.Preview);
        gate.UserInput(ScrollPane.Preview);
        Assert.True(gate.Changed(ScrollPane.Preview, intermediate: false));
    }

    [Fact]
    public void Reset_Clears_Echoes_And_Pending()
    {
        var gate = new ScrollSyncGate();
        gate.Driving(ScrollPane.Editor);
        gate.Changed(ScrollPane.Preview, intermediate: false);
        gate.Reset();
        Assert.Null(gate.Pending);
        Assert.True(gate.Changed(ScrollPane.Editor, intermediate: false));
    }
}

public class GutterLayoutTests
{
    private const double Row = 20;

    /// <summary>Line tops for lines that wrap onto <paramref name="rows"/> rows each.</summary>
    private static Func<int, double> Tops(params int[] rows)
    {
        var tops = new double[rows.Length];
        for (var i = 1; i < rows.Length; i++) tops[i] = tops[i - 1] + rows[i - 1] * Row;
        return line => tops[line];
    }

    private static readonly Func<int, bool> NoneHidden = static _ => false;

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 0)]
    [InlineData(19.9, 0)]
    [InlineData(20, 1)]
    [InlineData(79, 1)]
    [InlineData(80, 2)]
    [InlineData(1000, 4)]
    public void Line_At_Finds_The_Line_Starting_At_Or_Above(double y, int expected)
    {
        var top = Tops(1, 3, 1, 1, 1);
        for (var hint = 0; hint < 5; hint++)
            Assert.Equal(expected, GutterLayout.LineAt(5, top, y, hint));
    }

    [Fact]
    public void Line_At_Reads_Few_Lines_Near_The_Hint()
    {
        var reads = 0;
        double Top(int line) { reads++; return line * Row; }
        Assert.Equal(5000, GutterLayout.LineAt(10_000, Top, 5000 * Row + 1, hint: 4998));
        Assert.True(reads < 12, $"{reads} reads");
        reads = 0;
        Assert.Equal(4990, GutterLayout.LineAt(10_000, Top, 4990 * Row, hint: 4998));
        Assert.True(reads < 12, $"{reads} reads");
    }

    [Fact]
    public void Line_At_Handles_Tiny_Documents_And_A_Hint_Out_Of_Range()
    {
        Assert.Equal(0, GutterLayout.LineAt(0, _ => 0, 100));
        Assert.Equal(0, GutterLayout.LineAt(1, _ => 0, 100));
        Assert.Equal(2, GutterLayout.LineAt(3, line => line * Row, 1000, hint: 99));
        Assert.Equal(0, GutterLayout.LineAt(3, line => line * Row, -5, hint: -4));
    }

    [Fact]
    public void Labels_Skip_Wrapped_Rows_And_Follow_The_Scroll_Offset()
    {
        var labels = GutterLayout.Labels(5, Tops(1, 3, 1, 1, 1), NoneHidden, scrollOffset: 30, viewportHeight: 60, Row);
        // Line 0 is above the viewport; line 1 starts at -10 and is partly visible; line 2 starts at 50.
        Assert.Equal([new GutterLabel(1, -10), new GutterLabel(2, 50)], labels);
    }

    [Fact]
    public void Labels_Cover_The_Start_And_End_Of_The_Document()
    {
        var top = Tops(1, 1, 1);
        Assert.Equal([0, 1, 2], GutterLayout.Labels(3, top, NoneHidden, 0, 500, Row).Select(label => label.Line));
        Assert.Equal([2], GutterLayout.Labels(3, top, NoneHidden, 45, 500, Row).Select(label => label.Line));
        Assert.Empty(GutterLayout.Labels(3, top, NoneHidden, 0, 0, Row));
        Assert.Empty(GutterLayout.Labels(0, top, NoneHidden, 0, 500, Row));
    }

    [Fact]
    public void Labels_Skip_Hidden_Lines_That_Collapse_Onto_The_Next()
    {
        // Lines 1 and 2 are folded: they share the top of line 3.
        var tops = new double[] { 0, 20, 20, 20, 40 };
        var labels = GutterLayout.Labels(5, line => tops[line], line => line is 1 or 2, 0, 500, Row);
        Assert.Equal([new GutterLabel(0, 0), new GutterLabel(3, 20), new GutterLabel(4, 40)], labels);
    }

    [Fact]
    public void Labels_Never_Stack_Two_Numbers_On_One_Row()
    {
        var tops = new double[] { 0, 0.2, 20 };
        var labels = GutterLayout.Labels(3, line => tops[line], NoneHidden, 0, 500, Row);
        Assert.Equal([0, 2], labels.Select(label => label.Line));
    }

    [Fact]
    public void Labels_Stop_At_The_Limit()
    {
        var labels = GutterLayout.Labels(1000, line => line * Row, NoneHidden, 0, 1e6, Row, maxLabels: 50);
        Assert.Equal(50, labels.Count);
    }

    [Fact]
    public void Hidden_Offsets_Merge_Overlapping_Ranges()
    {
        var hidden = GutterLayout.HiddenOffsets([(10, 5), (12, 10), (40, 0), (30, 2)]);
        Assert.False(hidden(9));
        Assert.True(hidden(10));
        Assert.True(hidden(21));
        Assert.False(hidden(22));
        Assert.True(hidden(31));
        Assert.False(hidden(32));
        Assert.False(hidden(40));
        Assert.False(GutterLayout.HiddenOffsets([])(0));
    }
}
