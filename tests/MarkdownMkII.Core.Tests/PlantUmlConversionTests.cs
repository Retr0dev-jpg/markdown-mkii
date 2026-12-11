using MarkdownMkII.Core.Text;
using MkMermaid;

namespace MarkdownMkII.Core.Tests;

public class PlantUmlConversionTests
{
    private static GraphDiagram Parse(string source)
    {
        Assert.True(PlantUmlParser.TryParse(source, out var diagram));
        return diagram;
    }

    [Fact]
    public void Participants_That_Differ_Only_In_Case_Stay_Distinct()
    {
        var diagram = Parse("@startuml\nalice -> Alice: hi\n@enduml");
        Assert.Equal(["alice", "Alice"], diagram.Nodes.Select(node => node.Label));
        var text = DiagramAssert.Renders(diagram.ToMermaid(), DiagramKind.Sequence);
        Assert.Contains("alice", text);
        Assert.Contains("Alice", text);
    }
}
