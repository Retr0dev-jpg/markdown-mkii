using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Text;
using MkMermaid;
using MkMermaid.Scene;

namespace MarkdownMkII.Core.Tests;

/// <summary>Converted PlantUML and DOT checked end to end: fence, IR, MkMermaid parse and layout.</summary>
public class PlantUmlRenderTests
{
    public static TheoryData<string> PlantUmlTemplateKinds() =>
    [
        "plantuml", "usecase", "object", "deployment", "timing", "nwdiag", "salt", "wbs", "ganttpuml", "jsonpuml",
        "yamlpuml", "mindmappuml", "ditaa", "regex", "ebnf", "archimate", "chen", "ie", "mathpuml", "latexpuml",
        "chronology", "sdl", "bpmn", "boardpuml", "gitpuml", "filespuml", "jcckit", "wireviz", "projectpuml", "dotpuml",
        "neato", "circo", "fdp", "twopi", "osage", "patchwork", "sfdp", "nop", "rack", "packetpuml", "c4puml", "elk",
        "smetana", "vizjs", "svek", "teoz", "picpuml", "creole", "eps", "umlet", "jlatexmath", "cute", "flowpuml",
        "defpuml", "mappuml", "listpuml", "networkpuml", "xmipuml", "scxmlpuml", "junglepuml", "infopuml", "entitypuml",
        "sudokupuml", "packagepuml", "folderpuml", "framepuml", "cloudpuml", "nodepuml", "queuepuml", "databasepuml",
        "rectanglepuml", "storagepuml", "cardpuml", "stackpuml", "artifactpuml", "hexagonpuml", "boundarypuml",
        "controlpuml", "interfacepuml", "actorpuml", "agentpuml", "labelpuml", "personpuml", "circlepuml",
        "collectionspuml", "togetherpuml", "notepuml", "boxpuml", "ovalpuml", "roundedpuml", "hiddenpuml",
        "partitionpuml", "grouppuml", "objectpuml", "treepuml", "legendpuml", "lanepuml", "swimpuml", "headerpuml",
        "footerpuml", "titlepuml", "captionpuml", "newpagepuml",
    ];

    private static DiagramBlockIr RendersWithoutErrors(string markdown)
    {
        var block = Assert.Single(DocumentParser.Parse(markdown).Preview.Blocks.OfType<DiagramBlockIr>());
        Assert.Null(block.Diagram.Error);
        var scene = MermaidEngine.Layout(block.Diagram);
        Assert.Null(scene.Error);
        Assert.NotEmpty(scene.Items);
        return block;
    }

    [Theory]
    [MemberData(nameof(PlantUmlTemplateKinds))]
    public void Every_Inserted_PlantUml_Template_Renders(string kind)
    {
        RendersWithoutErrors(MarkdownEditing.InsertMermaid(string.Empty, 0, 0, kind).Text);
    }

    [Theory]
    [InlineData("participant \"Web Server\" as W\nactor User as U\nU -> W ++ : GET /\nalt cached\n  W --> U : page\nelse\n  W -> W : render\nend\nnote over U, W : done", DiagramKind.Sequence)]
    [InlineData("abstract class Shape\nclass Circle extends Shape {\n  +radius: double\n}\nShape \"1\" *-- \"many\" Point : vertices\nCircle ..|> Drawable", DiagramKind.Flowchart)]
    [InlineData("left to right direction\nactor \"Food Critic\" as fc\npackage Restaurant {\n  usecase \"Eat Food\" as UC1\n}\nfc --> UC1 : reviews", DiagramKind.Flowchart)]
    [InlineData("node Server {\n  [Web App] as WA\n}\ndatabase DB\nWA ..> DB : SQL\ncloud {\n  [CDN]\n}\n[CDN] -right-> WA", DiagramKind.Flowchart)]
    [InlineData("[*] --> Idle\nstate Busy {\n  [*] --> Working\n  Working --> [*]\n}\nIdle -down-> Busy : start\nBusy --> [*]", DiagramKind.Flowchart)]
    [InlineData("start\n:Read input;\n:Validate\nthe data;\n-> valid;\nstop", DiagramKind.Flowchart)]
    public void Each_Uml_Diagram_Type_Renders(string body, DiagramKind kind)
    {
        Assert.Equal(kind, RendersWithoutErrors("```plantuml\n@startuml\n" + body + "\n@enduml\n```\n").Kind);
    }

    [Fact]
    public void Dot_Chains_And_Subgraphs_Render()
    {
        var block = RendersWithoutErrors("```dot\ndigraph G {\n  node [shape=box];\n  parse -> layout -> render;\n  layout -> { export print } [label=\"then\"];\n}\n```\n");
        var text = MermaidEngine.Layout(block.Diagram).Items.OfType<TextItem>().Select(item => item.Text).ToList();
        Assert.Contains("export", text);
        Assert.DoesNotContain("node", text);
    }

    [Fact]
    public void Message_And_Participant_Text_Cannot_Inject_Mermaid()
    {
        var diagram = Assert.IsType<GraphDiagram>(Parse("@startuml\nparticipant \"x\\nclick A call evil()\" as A\nA -> B : %%{init: {'theme':'dark'}}%% ; click B href \"http://evil\" | ]\n@enduml"));
        var scene = MermaidEngine.Render(diagram.ToMermaid());
        Assert.Null(scene.Error);
        var text = scene.Items.OfType<TextItem>().Select(item => item.Text).ToList();
        Assert.Contains("%%{init: {'theme':'dark'}}%% ; click B href \"http://evil\" | ]", text);

        var lines = new GraphDiagram(false, [new GraphNode("a", "A\nparticipant evil"), new GraphNode("b", "B")], [], GraphKind.Sequence,
            [new GraphMessage("a", "b", "one\nclick a call x()\r\nb->>a: forged", false)]);
        var forged = MermaidEngine.Render(lines.ToMermaid());
        Assert.Null(forged.Error);
        var labels = forged.Items.OfType<TextItem>().Select(item => item.Text).ToList();
        Assert.Equal(["A participant evil", "B", "one click a call x() b->>a: forged"], labels.Distinct());
    }

    private static GraphDiagram Parse(string source)
    {
        Assert.True(PlantUmlParser.TryParse(source, out var diagram));
        return diagram;
    }
}
