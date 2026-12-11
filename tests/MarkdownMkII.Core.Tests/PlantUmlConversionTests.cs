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

    [Fact]
    public void Deployment_Relations_Are_Drawn_In_Their_Direction()
    {
        var diagram = Parse("@startuml\nartifact App\nnode Server\nApp --> Server\nServer <-- DB\n@enduml");
        Assert.Contains(diagram.Edges, edge => edge.From == "App" && edge.To == "Server");
        Assert.Contains(diagram.Edges, edge => edge.From == "DB" && edge.To == "Server");
        Assert.All(diagram.Edges, edge => Assert.Null(edge.Label));
        var text = DiagramAssert.Renders(diagram.ToMermaid(), DiagramKind.Flowchart);
        Assert.DoesNotContain(text, t => t.Contains("--", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("startListening()")]
    [InlineData("startBoarding")]
    [InlineData("startDefault()")]
    [InlineData("startNode()")]
    [InlineData("startMapping")]
    [InlineData("startGitSync")]
    [InlineData("startJson")]
    [InlineData("startInformation")]
    public void Method_Names_Do_Not_Pick_Another_Dialect(string call)
    {
        var diagram = Parse($"@startuml\nServer -> Socket: {call}\nSocket --> Server: ok\n@enduml");
        Assert.Equal(GraphKind.Sequence, diagram.Kind);
        Assert.Equal([call, "ok"], diagram.Messages!.Select(message => message.Text));
    }

    [Theory]
    [InlineData("dot")]
    [InlineData("neato")]
    [InlineData("circo")]
    [InlineData("fdp")]
    [InlineData("twopi")]
    [InlineData("osage")]
    [InlineData("sfdp")]
    [InlineData("patchwork")]
    public void StartDot_Content_Is_Parsed_As_Dot(string engine)
    {
        var diagram = Parse($"@start{engine}\ndigraph G {{\n  A -> B [label=\"x\"]\n}}\n@end{engine}");
        Assert.Equal(["A", "B"], diagram.Nodes.Select(node => node.Label));
        var edge = Assert.Single(diagram.Edges);
        Assert.Equal(("A", "B", "x"), (edge.From, edge.To, edge.Label));
        Assert.False(PlantUmlParser.TryParse($"@start{engine}\ndigraph G {{\n  A -> \n}}\n@end{engine}", out _));
    }
}
