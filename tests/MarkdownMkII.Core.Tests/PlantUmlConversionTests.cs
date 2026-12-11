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

    [Theory]
    [InlineData("@startchen\nentity User {}\nentity Product {}\nentity Invoice {}\n@endchen", "User", "Product", "Invoice")]
    [InlineData("@startie\nentity User {\n  id\n}\nentity Order {\n  id\n}\n@endie", "User", "Order")]
    [InlineData("@startregex\nalpha|beta\n@endregex", "alpha", "beta")]
    [InlineData("@startebnf\nrule\nother\n@endebnf", "rule", "other")]
    [InlineData("@startditaa\n+-----+\n| App |\n+-----+\n| DB |\n+-----+\n@endditaa", "App", "DB")]
    [InlineData("@startuml\narchimate #Technology \"App\"\narchimate #Application \"DB\"\n@enduml", "App", "DB")]
    [InlineData("@startmath\nalpha\nbeta\n@endmath", "alpha", "beta")]
    [InlineData("@startlatex\nE = mc^2\nF = ma\n@endlatex", "E = mc^2", "F = ma")]
    [InlineData("@startchronology\n2021 : End\n2020 : Start\n@endchronology", "2021 : End", "2020 : Start")]
    [InlineData("@startsdl\n:Ready;\n:Working;\n@endsdl", ":Ready;", ":Working;")]
    [InlineData("@startbpmn\nstart\n:Task;\n@endbpmn", "start", ":Task;")]
    [InlineData("@startboard\n* Backlog\n** Task\n@endboard", "Backlog", "Task")]
    [InlineData("@startgit\n*:Initial\n* Commit\n@endgit", "Initial", "Commit")]
    [InlineData("@startfiles\nfile App\nfile Core\n@endfiles", "App", "Core")]
    [InlineData("@startjcckit\nChart\nPlot\n@endjcckit", "Chart", "Plot")]
    [InlineData("@startwireviz\nPower\nGround\n@endwireviz", "Power", "Ground")]
    [InlineData("@startproject\nDesign\nCode\n@endproject", "Design", "Code")]
    [InlineData("@startsalt\n{\n  [Username]\n  [OK]\n}\n@endsalt", "Username", "OK")]
    [InlineData("@startdot\nApp\nCore\n@enddot", "App", "Core")]
    [InlineData("@startcute\nApp\nCore\n@endcute", "App", "Core")]
    public void Line_List_Dialects_Draw_No_Invented_Arrows(string source, params string[] labels)
    {
        var diagram = Parse(source);
        Assert.Equal(labels, diagram.Nodes.Select(node => node.Label));
        Assert.Empty(diagram.Edges);
        Assert.True(diagram.Horizontal);
    }

    [Theory]
    [InlineData("@startfiles\nfile titles.md\nfile app.md\n@endfiles", "titles.md", "app.md")]
    [InlineData("@startchronology\nTitled release : 2021\n@endchronology", "Titled release : 2021")]
    [InlineData("@startregex\ntitle Flow\nTitleCase\n@endregex", "TitleCase")]
    [InlineData("@startcute\ntitle\nApp\n@endcute", "App")]
    public void Only_Title_Lines_Are_Skipped(string source, params string[] labels)
    {
        Assert.Equal(labels, Parse(source).Nodes.Select(node => node.Label));
    }
}
