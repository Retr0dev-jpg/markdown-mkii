using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Text;
using MkMermaid;
using MkMermaid.Scene;

namespace MarkdownMkII.Core.Tests;

[Collection(RenderCacheCollection.Name)]
public class DiagramTests
{
    private static DiagramBlockIr Single(string markdown) =>
        Assert.Single(DocumentParser.Parse(markdown).Preview.Blocks.OfType<DiagramBlockIr>());

    private static string SceneText(DiagramBlockIr block) =>
        string.Join("\n", MermaidEngine.Layout(block.Diagram).Items.OfType<TextItem>().Select(t => t.Text));

    [Theory]
    [InlineData("flowchart", DiagramKind.Flowchart)]
    [InlineData("sequence", DiagramKind.Sequence)]
    [InlineData("pie", DiagramKind.Pie)]
    [InlineData("state", DiagramKind.State)]
    [InlineData("class", DiagramKind.Class)]
    [InlineData("gantt", DiagramKind.Gantt)]
    [InlineData("er", DiagramKind.EntityRelationship)]
    [InlineData("mindmap", DiagramKind.Mindmap)]
    [InlineData("gitgraph", DiagramKind.GitGraph)]
    [InlineData("timeline", DiagramKind.Timeline)]
    [InlineData("journey", DiagramKind.Journey)]
    [InlineData("quadrant", DiagramKind.Quadrant)]
    [InlineData("sankey", DiagramKind.Sankey)]
    [InlineData("xychart", DiagramKind.XyChart)]
    [InlineData("block", DiagramKind.Block)]
    [InlineData("requirement", DiagramKind.Requirement)]
    [InlineData("c4", DiagramKind.C4)]
    [InlineData("architecture", DiagramKind.Architecture)]
    [InlineData("packet", DiagramKind.Packet)]
    [InlineData("kanban", DiagramKind.Kanban)]
    [InlineData("radar", DiagramKind.Radar)]
    [InlineData("treemap", DiagramKind.Treemap)]
    [InlineData("zenuml", DiagramKind.ZenUml)]
    public void Every_Inserted_Mermaid_Template_Renders(string template, DiagramKind kind)
    {
        var block = Single(MarkdownEditing.InsertMermaid("", 0, 0, template).Text);
        Assert.Equal("mermaid", block.Language);
        Assert.Equal(kind, block.Kind);
        Assert.Null(block.Diagram.Error);
        var scene = MermaidEngine.Layout(block.Diagram);
        Assert.Null(scene.Error);
        Assert.True(scene.Width > 0 && scene.Height > 0);
        Assert.NotEmpty(scene.Items);
    }

    [Theory]
    [InlineData("xychart-beta\n    title Sales\n    x-axis [jan, feb, mar]\n    bar [10, 20, 30]\n", DiagramKind.XyChart, "jan")]
    [InlineData("block-beta\ncolumns 3\nA B C\n", DiagramKind.Block, "A")]
    [InlineData("requirementDiagram\n    requirement Auth {\n    id: 1\n    text: login\n    }\n    element App {\n    type: simulation\n    }\n    App - satisfies -> Auth\n", DiagramKind.Requirement, "Auth", "App")]
    [InlineData("C4Context\n    title Context\n    Person(user, \"User\", \"A user\")\n    System(app, \"App\", \"The app\")\n    Rel(user, app, \"Uses\")\n", DiagramKind.C4, "User", "App", "Uses")]
    [InlineData("architecture-beta\n    group api(cloud)[API]\n    service web(server)[Web]\n    service db(database)[Database]\n    web:R --> L:db\n", DiagramKind.Architecture, "API", "Web", "Database")]
    [InlineData("packet-beta\ntitle DHCP\n0-15: \"Source Port\"\n16-31: \"Destination Port\"\n", DiagramKind.Packet, "Source Port", "Destination Port")]
    [InlineData("kanban\n  Todo\n    task1[Write docs]\n  Done\n    task2[Setup]\n", DiagramKind.Kanban, "Todo", "Write docs", "Setup")]
    [InlineData("radar-beta\n  title Skills\n  axis Communication, Leadership, Tech\n  curve team{0.8, 0.6, 0.9}\n", DiagramKind.Radar, "Communication", "Tech", "Leadership", "Skills")]
    [InlineData("treemap-beta\n    title Files\n    \"Docs\"\n        \"README\": 40\n        \"Guide\": 20\n", DiagramKind.Treemap, "Docs", "README", "Guide")]
    public void Mermaid_Diagrams_Draw_Their_Labels(string source, DiagramKind kind, params string[] labels)
    {
        var text = DiagramAssert.Renders(source, kind);
        Assert.All(labels, label => Assert.Contains(label, text));
    }

    [Fact]
    public void Invalid_Mermaid_Stays_A_Diagram_With_Its_Error()
    {
        var block = Single("```mermaid\nflowchart TD\n  A --> \n```\n");
        Assert.NotNull(block.Diagram.Error);
        Assert.True(block.Diagram.Error!.Line > 0);
        Assert.Empty(DocumentParser.Parse("```mermaid\nnotADiagram\n```\n").Preview.Blocks.OfType<CodeBlockIr>());
    }

    [Fact]
    public void PlantUml_Sequence_Keeps_Participants_And_Messages()
    {
        var block = Single("```plantuml\n@startuml\nAlice -> Bob: hello; \"quoted\" #1 <b>\nBob --> Alice: hi\n@enduml\n```\n");
        Assert.Equal("plantuml", block.Language);
        Assert.Equal(DiagramKind.Sequence, block.Kind);
        Assert.Null(block.Diagram.Error);
        var text = SceneText(block);
        Assert.Contains("Alice", text, StringComparison.Ordinal);
        Assert.Contains("hello; \"quoted\" #1 <b>", text, StringComparison.Ordinal);
        Assert.Contains("hi", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Startuml_Without_Language_Is_A_Diagram()
    {
        var block = Single("```\n@startuml\nA -> B: go\n@enduml\n```\n");
        Assert.Equal(DiagramKind.Sequence, block.Kind);
    }

    [Fact]
    public void Dot_Becomes_A_Left_To_Right_Flowchart()
    {
        var block = Single("```dot\ndigraph G {\nA -> B [label=\"go\"]\nB -> C\n}\n```\n");
        Assert.Equal(DiagramKind.Flowchart, block.Kind);
        Assert.StartsWith("flowchart LR", block.Source, StringComparison.Ordinal);
        var text = SceneText(block);
        Assert.Contains("go", text, StringComparison.Ordinal);
        Assert.Contains("C", text, StringComparison.Ordinal);
    }

    [Fact]
    public void PlantUml_Class_Arrows_Are_Drawn_Not_Printed()
    {
        Assert.True(PlantUmlParser.TryParse("@startuml\nclass Animal\nclass Duck\nAnimal <|-- Duck\n@enduml", out var uml));
        Assert.Equal(GraphKind.Class, uml.Kind);
        var source = uml.ToMermaid();
        Assert.DoesNotContain("|#", source, StringComparison.Ordinal);
        var scene = MermaidEngine.Render(source);
        Assert.Null(scene.Error);
        Assert.DoesNotContain(scene.Items.OfType<TextItem>(), t => t.Text.Contains("<|--", StringComparison.Ordinal));
    }

    [Fact]
    public void Unparsable_PlantUml_Stays_Code()
    {
        var parsed = DocumentParser.Parse("```plantuml\nnothing here\n```\n");
        Assert.Empty(parsed.Preview.Blocks.OfType<DiagramBlockIr>());
        Assert.Single(parsed.Preview.Blocks.OfType<CodeBlockIr>());
    }

    [Fact]
    public void Graph_Labels_Cannot_Inject_Mermaid_Syntax()
    {
        var graph = new GraphDiagram(false, [new GraphNode("a", "x\"] --> evil[\"y"), new GraphNode("b", "B")], [new GraphEdge("a", "b", "|x|")]);
        var scene = MermaidEngine.Render(graph.ToMermaid());
        Assert.Null(scene.Error);
        var text = scene.Items.OfType<TextItem>().Select(t => t.Text).ToList();
        Assert.Contains("x\"] --> evil[\"y", text);
        Assert.Contains("|x|", text);
        Assert.DoesNotContain("evil", text);
    }

    [Fact]
    public void Parsed_Diagrams_Are_Cached_Until_Cleared()
    {
        const string markdown = "```mermaid\npie\n\"A\": 1\n```\n";
        var first = Single(markdown).Diagram;
        Assert.Same(first, Single(markdown).Diagram);
        RenderCache.Clear();
        Assert.NotSame(first, Single(markdown).Diagram);
    }

    [Fact]
    public void PlantUml_And_Dot_Conversions_Are_Reused_Until_Cleared()
    {
        const string markdown = "```plantuml\n@startuml\nAlice -> Bob: hi\n@enduml\n```\n\n```dot\ndigraph G { A -> B }\n```\n";
        List<string> Sources() => [.. DocumentParser.Parse(markdown).Preview.Blocks.OfType<DiagramBlockIr>().Select(block => block.Source)];
        var first = Sources();
        Assert.Equal(2, first.Count);
        Assert.All(first.Zip(Sources()), pair => Assert.Same(pair.First, pair.Second));
        RenderCache.Clear();
        Assert.All(first.Zip(Sources()), pair => Assert.NotSame(pair.First, pair.Second));

        // The export converts without the cache: it can still be running after a lock has cleared it.
        const string code = "@startuml\nAlice -> Bob: hi\n@enduml";
        Assert.NotSame(DiagramSource.FromFence("plantuml", code), DiagramSource.FromFence("plantuml", code));
    }

    [Fact]
    public void Lru_Evicts_The_Least_Recently_Used_Entry()
    {
        var cache = new Lru<int, string>(2);
        cache.GetOrAdd(1, _ => "one");
        cache.GetOrAdd(2, _ => "two");
        cache.GetOrAdd(1, _ => "again");
        cache.GetOrAdd(3, _ => "three");
        Assert.Equal(2, cache.Count);
        Assert.Equal("one", cache.GetOrAdd(1, _ => "new"));
        Assert.Equal("new", cache.GetOrAdd(2, _ => "new"));
    }
}
