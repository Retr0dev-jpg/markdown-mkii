using MarkdownMkII.Core.Text;
using MkMermaid;

namespace MarkdownMkII.Core.Tests;

public class DotParserTests
{
    private static IReadOnlyList<string> Rendered(GraphDiagram graph) => DiagramAssert.Renders(graph.ToMermaid(), DiagramKind.Flowchart);

    [Fact]
    public void Ids_That_Differ_Only_In_Case_Stay_Distinct()
    {
        Assert.True(DotParser.TryParse("digraph {\n  a -> A\n}", out var graph));
        Assert.Equal(["a", "A"], graph.Nodes.Select(node => node.Label));
        var text = Rendered(graph);
        Assert.Contains("a", text);
        Assert.Contains("A", text);
    }
}
