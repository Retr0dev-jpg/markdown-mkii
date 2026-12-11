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

    private static GraphDiagram Parse(string source)
    {
        Assert.True(DotParser.TryParse(source, out var graph));
        return graph;
    }

    private static string Edges(GraphDiagram graph) => string.Join(" ", graph.Edges.Select(edge => edge.From + ">" + edge.To));

    [Fact]
    public void Default_Attribute_Statements_Are_Not_Nodes()
    {
        var graph = Parse("digraph G {\n  graph [rankdir=LR];\n  node [shape=box];\n  edge [color=red];\n  rankdir = LR;\n  A -> B;\n}");
        Assert.Equal(["A", "B"], graph.Nodes.Select(node => node.Label));
        Assert.Equal("A>B", Edges(graph));
    }

    [Theory]
    [InlineData("A -> B [label=go, color=red]", "go")]
    [InlineData("A -> B [headlabel=\"1\", label=\"owns\"]", "owns")]
    [InlineData("A -> B [xlabel=x; label=\"a \\\"q\\\" b\"]", "a \"q\" b")]
    [InlineData("A -> B [label=\"x]y\"]", "x]y")]
    [InlineData("A -> B [label=\"one\\ntwo\"]", "one\ntwo")]
    public void Edge_Labels_Come_From_The_Label_Attribute(string statement, string label)
    {
        var graph = Parse("digraph {\n  " + statement + "\n}");
        Assert.Equal("A>B", Edges(graph));
        Assert.Equal(label, Assert.Single(graph.Edges).Label);
    }

    [Fact]
    public void Node_Labels_Come_From_The_Label_Attribute()
    {
        var graph = Parse("digraph {\n  A [shape=box, label=\"Start\"]\n  A -> B\n}");
        Assert.Equal(["Start", "B"], graph.Nodes.Select(node => node.Label));
    }

    [Fact]
    public void Chains_Separators_Quoted_And_Numeric_Ids_Ports_And_Subgraphs_Are_Read()
    {
        var graph = Parse("""
            /* header comment */
            strict digraph "G" {
              # preprocessor line
              A -> B -> C;  B -> D // trailing comment
              "Web Server" -> DB
              1 -> 2.5
              E:port:n -> F
              G -> { H I }
              subgraph cluster_x { J -> K }
              L;
            }
            """);
        Assert.Equal("A>B B>C B>D Web Server>DB 1>2.5 E>F G>H G>I J>K", Edges(graph));
        Assert.Contains(graph.Nodes, node => node.Label == "L");
        Assert.DoesNotContain(graph.Nodes, node => node.Label is "port" or "n" or "cluster_x");
    }

    [Fact]
    public void Undirected_Edges_Have_No_Arrow_Head()
    {
        var graph = Parse("graph {\n  A -- B\n}");
        Assert.Equal(EdgeStyle.Line, Assert.Single(graph.Edges).Style);
        Assert.Contains("n0 --- n1", graph.ToMermaid(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("digraph {\n  A -> B [label=<b>bold</b>]\n}")]
    [InlineData("digraph {\n  A -> \n}")]
    [InlineData("digraph {\n  A -> B\n")]
    [InlineData("digraph {\n  A -> B [label=\"open]\n}")]
    [InlineData("digraph {\n  \"a\" + \"b\" -> C\n}")]
    [InlineData("flowchart TD\n  A --> B")]
    [InlineData("digraph {\n}")]
    public void Unsupported_Or_Malformed_Dot_Stays_Code(string source)
    {
        Assert.False(DotParser.TryParse(source, out _));
    }

    private static string Nested(int depth) => "digraph {" + new string('{', depth) + " A -> B " + new string('}', depth) + "}";

    [Fact]
    public void Subgraphs_Nest_Up_To_32_Levels()
    {
        Assert.Equal("A>B", Edges(Parse(Nested(32))));
        Assert.False(DotParser.TryParse(Nested(33), out _));
    }

    [Fact]
    public void Deep_Subgraph_Nesting_Stays_Code_Without_Exhausting_The_Stack()
    {
        var source = Nested(20_000);
        Assert.True(source.Length < MermaidEngine.MaxSourceLength);
        Assert.False(DotParser.TryParse(source, out _));
        Assert.False(PlantUmlParser.TryParse("@startdot\n" + source + "\n@enddot", out _));
    }

    [Fact]
    public void Graphs_Too_Large_For_MkMermaid_Stay_Code()
    {
        var chain = "digraph {\n" + string.Concat(Enumerable.Range(0, 2_100).Select(i => $"n{i} -> n{i + 1}\n")) + "}";
        Assert.True(chain.Length < MermaidEngine.MaxSourceLength);
        Assert.False(DotParser.TryParse(chain, out _));
        Assert.False(DotParser.TryParse("digraph {\n  A -> B\n" + new string(' ', MermaidEngine.MaxSourceLength) + "}", out _));
    }
}
