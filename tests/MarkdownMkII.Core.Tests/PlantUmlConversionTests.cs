using Markdig.Syntax;
using MarkdownMkII.Core.Preview;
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
    [InlineData("dotpuml")]
    [InlineData("neato")]
    [InlineData("circo")]
    [InlineData("fdp")]
    [InlineData("twopi")]
    [InlineData("osage")]
    [InlineData("sfdp")]
    [InlineData("patchwork")]
    public void Graphviz_Engine_Templates_Insert_A_Dot_Graph(string kind)
    {
        var inserted = MarkdownEditing.InsertMermaid(string.Empty, 0, 0, kind).Text;
        var fence = Assert.Single(Markdig.Markdown.Parse(inserted).Descendants<FencedCodeBlock>());
        var edge = Assert.Single(Parse(fence.Lines.ToString()).Edges);
        Assert.Equal(("App", "Core"), (edge.From, edge.To));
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

    private static string Edges(GraphDiagram diagram) => string.Join(" ", diagram.Edges.Select(edge => edge.From + ">" + edge.To));

    [Theory]
    [InlineData("actor User\nUser -> System: login\nSystem --> User")]
    [InlineData("Client -> Server: enqueue job\nServer --> Client")]
    [InlineData("A -> B: create subclass instance\nB --> A")]
    [InlineData("Alice -> Bob: get [items]\nBob --> Alice")]
    [InlineData("Planner -> Clock: set timeframe now\nClock --> Planner")]
    [InlineData("App -> UI: render UserInterface now\nUI --> App")]
    [InlineData("participant A\nA -> B: storage full\nB --> A: object stored")]
    public void Sequence_Diagrams_With_Keyword_Lookalikes_Stay_Sequences(string body)
    {
        var diagram = Parse("@startuml\n" + body + "\n@enduml");
        Assert.Equal(GraphKind.Sequence, diagram.Kind);
        Assert.Equal(body.Split('\n').Count(line => line.Contains("->", StringComparison.Ordinal)), diagram.Messages!.Count);
    }

    [Fact]
    public void Sequence_Statements_Beyond_Messages_Are_Accepted()
    {
        var diagram = Parse("""
            @startuml
            title Login
            skinparam monochrome true
            autonumber
            participant "Web Server" as W #lightblue
            actor User as U
            database DB order 30
            U -> W ++ : GET
            activate W
            note right of W : checks the session
            alt cached
              W --> U : page
            else
              W -[#red]> DB : query
              ...
              == Later ==
              DB -->> W
            end
            note over U, W
              a multi-line note
            end note
            deactivate W
            @enduml
            """);
        Assert.Equal(GraphKind.Sequence, diagram.Kind);
        Assert.Equal(["Web Server", "User", "DB"], diagram.Nodes.Select(node => node.Label));
        Assert.Equal(["GET", "page", "query", ""], diagram.Messages!.Select(message => message.Text));
    }

    [Fact]
    public void Participant_Aliases_Name_One_Lifeline()
    {
        var diagram = Parse("@startuml\nparticipant \"Web Server\" as W\nactor User as U\nparticipant A as \"Alpha\"\nU -> W: GET\nW -> A\n@enduml");
        Assert.Equal(["W", "U", "A"], diagram.Nodes.Select(node => node.Id));
        Assert.Equal(["Web Server", "User", "Alpha"], diagram.Nodes.Select(node => node.Label));
        var text = DiagramAssert.Renders(diagram.ToMermaid(), DiagramKind.Sequence);
        Assert.Contains("Web Server", text);
        Assert.DoesNotContain(text, t => t.Contains(" as ", StringComparison.Ordinal));
    }

    [Fact]
    public void Class_Relations_Keep_Labels_Multiplicities_And_Kinds()
    {
        var diagram = Parse("""
            @startuml
            abstract class Vehicle
            interface Drivable <<contract>>
            enum Fuel {
              PETROL
              DIESEL
            }
            class "Electric car" as Car extends Vehicle {
              +charge()
            }
            class Wheel<T>
            Car "1" *-- "4" Wheel : has
            Car ..|> Drivable
            Car -up-> Fuel : uses >
            Wheel -[hidden]- Fuel
            Car : +int doors
            @enduml
            """);
        Assert.Equal(GraphKind.Class, diagram.Kind);
        Assert.Equal(["Vehicle", "Drivable", "Fuel", "Electric car", "Wheel"], diagram.Nodes.Select(node => node.Label));
        Assert.Equal("Car>Vehicle Car>Wheel Car>Drivable Car>Fuel", Edges(diagram));
        Assert.Equal([null, "1 has 4", null, "uses >"], diagram.Edges.Select(edge => edge.Label));
        Assert.Equal([EdgeStyle.Arrow, EdgeStyle.Line, EdgeStyle.DottedArrow, EdgeStyle.Arrow], diagram.Edges.Select(edge => edge.Style));
        DiagramAssert.Renders(diagram.ToMermaid(), DiagramKind.Flowchart);
    }

    [Fact]
    public void Component_Labels_Are_Not_Collapsed_Into_One_Id()
    {
        Assert.Equal("C#>C++", Edges(Parse("@startuml\n[C#] --> [C++]\n@enduml")));
        Assert.Equal("Web-API>Web API", Edges(Parse("@startuml\n[Web-API] --> [Web API]\n@enduml")));
        var emoji = Parse("@startuml\n[\U0001F680] --> [\U0001F525]\n@enduml");
        Assert.Equal(2, emoji.Nodes.Count);
        Assert.Equal("\U0001F680>\U0001F525", Edges(emoji));
    }

    [Fact]
    public void Description_Diagrams_Read_Aliases_Containers_And_Labels()
    {
        var diagram = Parse("""
            @startuml
            left to right direction
            actor "Web User" as WU
            rectangle Shop {
              usecase (Check out) as UC1
              (Browse)
            }
            node Server {
              [Web App] as WA
            }
            WU --> UC1 : buys
            WU -- (Browse)
            UC1 ..> WA
            @enduml
            """);
        Assert.Equal(GraphKind.Flow, diagram.Kind);
        Assert.Equal(["Web User", "Shop", "Check out", "Browse", "Server", "Web App"], diagram.Nodes.Select(node => node.Label));
        Assert.Equal("WU>UC1 WU>Browse UC1>WA", Edges(diagram));
        Assert.Equal(["buys", null, null], diagram.Edges.Select(edge => edge.Label));
    }

    [Fact]
    public void Activity_Never_Leaves_A_Stop_And_Reads_Multi_Line_Steps()
    {
        var diagram = Parse("@startuml\nstart\n:A;\nstop\n:B\nstill B;\n-> done;\nend\n@enduml");
        Assert.Equal(["start", "A", "stop", "B still B", "end"], diagram.Nodes.Select(node => node.Label.Replace("\n", " ", StringComparison.Ordinal)));
        var stop = diagram.Nodes[2].Id;
        Assert.DoesNotContain(diagram.Edges, edge => edge.From == stop);
        Assert.Equal(3, diagram.Edges.Count);
        Assert.Equal("done", diagram.Edges[^1].Label);
    }

    [Fact]
    public void Activity_Steps_May_Be_Colored()
    {
        Assert.Equal(["start", "Paint", "stop"], Parse("@startuml\nstart\n#HotPink:Paint;\nstop\n@enduml").Nodes.Select(node => node.Label));
    }

    [Theory]
    [InlineData("start\nif (ok?) then (yes)\n  :A;\n  stop\nelse (no)\n  :B;\nendif\n:C;\nstop")]
    [InlineData("start\nwhile (more?)\n  :Read;\nendwhile\nstop")]
    [InlineData("start\nfork\n  :A;\nfork again\n  :B;\nend fork\nstop")]
    [InlineData("|Lane|\nstart\n:A;\nstop")]
    public void Activity_Control_Flow_Stays_Code(string body)
    {
        Assert.False(PlantUmlParser.TryParse("@startuml\n" + body + "\n@enduml", out _));
    }

    [Fact]
    public void State_Pseudo_States_Do_Not_Merge_With_User_States()
    {
        var diagram = Parse("@startuml\n[*] --> start\nstart --> Running\nRunning -down-> end\nRunning -[#red]-> Failed : crash\nend --> [*]\n@enduml");
        Assert.Equal(6, diagram.Nodes.Count);
        Assert.DoesNotContain(diagram.Edges, edge => edge.From == edge.To);
        Assert.Contains(diagram.Edges, edge => edge.From == "Running" && edge.To == "Failed" && edge.Label == "crash");
    }

    [Fact]
    public void Nested_Pseudo_States_Belong_To_Their_Composite_State()
    {
        var diagram = Parse("""
            @startuml
            [*] --> Active
            state "Active state" as Active {
              [*] --> Idle
              Idle --> Busy
              Busy --> [*]
            }
            Active --> [*]
            @enduml
            """);
        Assert.Contains(diagram.Nodes, node => node.Id == "Active" && node.Label == "Active state");
        Assert.Equal(4, diagram.Nodes.Count(node => node.Label is "start" or "end"));
        Assert.Equal(5, diagram.Edges.Count);
    }

    [Theory]
    [InlineData("nothing here")]
    [InlineData("@startuml\nclass A\nA -> B : x\nparticipant C\n@enduml")]
    [InlineData("@startuml\nclass Foo\nFoo::bar --> Baz\n@enduml")]
    [InlineData("@startuml\n[*] --> A\n[H] --> B\n@enduml")]
    public void Unrecognized_Statements_Leave_The_Fence_As_Code(string source)
    {
        Assert.False(PlantUmlParser.TryParse(source, out _));
    }

    [Theory]
    [InlineData("component A")]
    [InlineData("artifact A")]
    [InlineData("actor A")]
    [InlineData("class A")]
    [InlineData("state A")]
    [InlineData("participant A")]
    public void Long_Space_Runs_Do_Not_Backtrack_Quadratically(string declaration)
    {
        var source = "@startuml\n" + declaration + new string(' ', 40_000) + "!\nA --> B\n@enduml";
        var watch = System.Diagnostics.Stopwatch.StartNew();
        PlantUmlParser.TryParse(source, out _);
        Assert.True(watch.ElapsedMilliseconds < 1_000, $"{watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void Json_With_Invalid_Utf16_Stays_Code_Without_Throwing()
    {
        Assert.False(PlantUmlParser.TryParse("@startjson\n{\"a\": \"\uD800\"}\n@endjson", out _));
    }

    [Theory]
    [InlineData("[1, true, \"a\", {\"b\": 1}]", "1|true|a|[3]|b: 1", "[3]>b: 1")]
    [InlineData("[{\"a\": 1}, {\"b\": 2}]", "[0]|a: 1|[1]|b: 2", "[0]>a: 1 [1]>b: 2")]
    [InlineData("<style>\njsonDiagram { node { BackGroundColor Khaki } }\n</style>\n#highlight \"a\"\n{\"a\": {\"b\": 1}}", "a|b: 1", "a>b: 1")]
    public void Json_Roots_Are_Read_Whole(string body, string labels, string edges)
    {
        var diagram = Parse("@startjson\n" + body + "\n@endjson");
        Assert.Equal(labels, string.Join("|", diagram.Nodes.Select(node => node.Label)));
        var label = diagram.Nodes.ToDictionary(node => node.Id, node => node.Label);
        Assert.Equal(edges, string.Join(" ", diagram.Edges.Select(edge => label[edge.From] + ">" + label[edge.To])));
    }

    [Fact]
    public void Json_Top_Level_Values_Are_Shown()
    {
        var diagram = Parse("@startjson\n{\"name\": \"App\", \"version\": \"1.0\", \"deps\": {\"core\": \"2\"}}\n@endjson");
        Assert.Equal(["name: App", "version: 1.0", "deps", "core: 2"], diagram.Nodes.Select(node => node.Label));
    }

    [Theory]
    [InlineData("[Design] lasts 3 days\n[Code] lasts 5 days\n[Code] starts at [Design]'s end", "Design|Code", "Design>Code")]
    [InlineData("Project starts 2026-01-05\n[Design] lasts 3 days\n[Code] lasts 5 days", "Design|Code", "")]
    [InlineData("[Prototype design] as [P] lasts 5 days\n[Test] lasts 2 days\n[Test] starts at [P]'s end\n[Test] -> [Ship]", "Prototype design|Test|Ship", "Prototype design>Test Test>Ship")]
    [InlineData("[Broken lasts 2 days\n[Code] lasts 5 days\n[Release] happens at [Code]'s end", "Code|Release", "Code>Release")]
    public void Gantt_Tasks_Appear_Once_And_Link_Only_Through_Constraints(string body, string labels, string edges)
    {
        var diagram = Parse("@startgantt\n" + body + "\n@endgantt");
        Assert.Equal(labels, string.Join("|", diagram.Nodes.Select(node => node.Label)));
        var label = diagram.Nodes.ToDictionary(node => node.Id, node => node.Label);
        Assert.Equal(edges, string.Join(" ", diagram.Edges.Select(edge => label[edge.From] + ">" + label[edge.To])));
    }

    [Fact]
    public void Nwdiag_Hosts_Shared_By_Networks_Link_Them()
    {
        var diagram = Parse("""
            @startuml
            nwdiag {
              inet [shape = cloud];
              inet -- router;
              network dmz {
                address = "210.x.x.x/24"
                router;
                web01 [address = "210.x.x.1"];
              }
              network internal {
                web01 [address = "172.x.x.1"];
              }
              group web {
                color = "#FFAAAA";
                web01;
              }
            }
            @enduml
            """);
        Assert.Equal(["inet", "router", "dmz", "web01", "internal"], diagram.Nodes.Select(node => node.Label));
        var label = diagram.Nodes.ToDictionary(node => node.Id, node => node.Label);
        Assert.Equal("inet>router dmz>router dmz>web01 internal>web01", string.Join(" ", diagram.Edges.Select(edge => label[edge.From] + ">" + label[edge.To])));
        Assert.All(diagram.Edges, edge => Assert.Equal(EdgeStyle.Line, edge.Style));
    }

    [Fact]
    public void Timing_State_Changes_Are_Drawn_On_Their_Lifelines()
    {
        var diagram = Parse("@startuml\nrobust \"Web\" as WB\nconcise \"User\" as WU\n@0\nWU is Idle\nWB is \"Long idle\"\n@100\nWU is Waiting\n@enduml");
        Assert.Equal(GraphKind.Sequence, diagram.Kind);
        Assert.Empty(diagram.Edges);
        Assert.Equal(["Web", "User"], diagram.Nodes.Select(node => node.Label));
        Assert.Equal(["WU WU @0 Idle", "WB WB @0 Long idle", "WU WU @100 Waiting"], diagram.Messages!.Select(message => message.From + " " + message.To + " " + message.Text));
        var text = DiagramAssert.Renders(diagram.ToMermaid(), DiagramKind.Sequence);
        Assert.Contains("@100 Waiting", text);
    }

    [Theory]
    [InlineData("note right\n  Robust retry with backoff\nend note")]
    [InlineData("note right\n  Concise version\nend note")]
    [InlineData("legend\n  Concise version\nendlegend")]
    [InlineData("/'\nrobust handling of errors\n'/")]
    [InlineData("note left\n  archimate layer mapping\nend note")]
    [InlineData("/'\nnwdiag {\n'/")]
    public void Notes_Legends_And_Comments_Do_Not_Pick_Another_Diagram_Type(string block)
    {
        var diagram = Parse("@startuml\nClient -> Server : request\n" + block + "\nServer --> Client : response\n@enduml");
        Assert.Equal(GraphKind.Sequence, diagram.Kind);
        Assert.Equal(["Client", "Server"], diagram.Nodes.Select(node => node.Label));
        Assert.Equal(["request", "response"], diagram.Messages!.Select(message => message.Text));
    }

    [Fact]
    public void Timing_Notes_Add_No_Lifelines_Or_States()
    {
        var diagram = Parse("@startuml\nrobust \"Web\" as WB\nconcise \"User\" as WU\n@0\nWU is Idle\nnote top of WU\n  Concise version\n  This is a note\nend note\n@100\nWB is Busy\n@enduml");
        Assert.Equal(["Web", "User"], diagram.Nodes.Select(node => node.Label));
        Assert.Equal(["WU @0 Idle", "WB @100 Busy"], diagram.Messages!.Select(message => message.From + " " + message.Text));
    }

    [Fact]
    public void Diagrams_Too_Large_For_MkMermaid_Stay_Code()
    {
        var json = "@startjson\n[" + string.Join(",", Enumerable.Range(0, 3_000)) + "]\n@endjson";
        Assert.False(PlantUmlParser.TryParse(json, out _));
        var escaped = "@startuml\n" + string.Concat(Enumerable.Repeat("A -> B : " + new string('#', 60) + "\n", 600)) + "@enduml";
        Assert.True(escaped.Length < MermaidEngine.MaxSourceLength);
        Assert.False(PlantUmlParser.TryParse(escaped, out _));
        Assert.False(PlantUmlParser.TryParse("@startuml\nA -> B : x\n" + new string('\'', MermaidEngine.MaxSourceLength) + "\n@enduml", out _));
        var parsed = DocumentParser.Parse("```plantuml\n" + escaped + "\n```\n");
        Assert.Empty(parsed.Preview.Blocks.OfType<DiagramBlockIr>());
        Assert.Single(parsed.Preview.Blocks.OfType<CodeBlockIr>());
    }

    [Theory]
    [InlineData("@startsalt\n{\n")]
    [InlineData("@startgantt\n")]
    public void Unclosed_Brackets_Are_Scanned_In_Linear_Time(string start)
    {
        var source = start + new string('[', 40_000) + "\n[Done]\n@end";
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.True(PlantUmlParser.TryParse(source, out var diagram));
        Assert.True(watch.ElapsedMilliseconds < 1_000, $"{watch.ElapsedMilliseconds} ms");
        Assert.Equal(["Done"], diagram.Nodes.Select(node => node.Label));
    }
}
