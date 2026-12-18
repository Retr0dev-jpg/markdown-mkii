using MarkdownMkII.Core;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Text;
using MarkdownMkII.ViewModels;
using MkMermaid;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class DiagramPickerTests
{
    // Every native Mermaid type, plus the PlantUML families that the converter draws as their own kind of diagram
    // and the Graphviz engines, whose DOT graph is drawn as a flowchart.
    private static readonly Dictionary<string, DiagramKind> Offered = new()
    {
        ["flowchart"] = DiagramKind.Flowchart, ["sequence"] = DiagramKind.Sequence, ["class"] = DiagramKind.Class,
        ["state"] = DiagramKind.State, ["er"] = DiagramKind.EntityRelationship, ["gantt"] = DiagramKind.Gantt,
        ["pie"] = DiagramKind.Pie, ["journey"] = DiagramKind.Journey, ["gitgraph"] = DiagramKind.GitGraph,
        ["quadrant"] = DiagramKind.Quadrant, ["requirement"] = DiagramKind.Requirement, ["c4"] = DiagramKind.C4,
        ["mindmap"] = DiagramKind.Mindmap, ["timeline"] = DiagramKind.Timeline, ["sankey"] = DiagramKind.Sankey,
        ["xychart"] = DiagramKind.XyChart, ["block"] = DiagramKind.Block, ["packet"] = DiagramKind.Packet,
        ["kanban"] = DiagramKind.Kanban, ["architecture"] = DiagramKind.Architecture, ["radar"] = DiagramKind.Radar,
        ["treemap"] = DiagramKind.Treemap, ["zenuml"] = DiagramKind.ZenUml,
        ["plantuml"] = DiagramKind.Sequence, ["usecase"] = DiagramKind.Flowchart, ["object"] = DiagramKind.Flowchart,
        ["deployment"] = DiagramKind.Flowchart,
        ["dotpuml"] = DiagramKind.Flowchart, ["neato"] = DiagramKind.Flowchart, ["circo"] = DiagramKind.Flowchart,
        ["fdp"] = DiagramKind.Flowchart, ["twopi"] = DiagramKind.Flowchart, ["osage"] = DiagramKind.Flowchart,
        ["patchwork"] = DiagramKind.Flowchart, ["sfdp"] = DiagramKind.Flowchart,
    };

    [Fact]
    public void PickerOffersOnlyKindsThatDrawAsTheirOwnDiagram()
        => Assert.Equal(Offered.Keys.Order(), EditorRules.DiagramKinds.Order());

    [Fact]
    public void EveryMermaidTypeCanBeInserted()
        => Assert.Equal(Enum.GetValues<DiagramKind>().Where(k => k != DiagramKind.Unknown).Order(), Offered.Values.Distinct().Order());

    [Fact]
    public void EveryOfferedKindInsertsItsOwnSampleAndRenders()
    {
        var fallback = MarkdownEditing.InsertMermaid("", 0, 0, "no such kind").Text;
        foreach (var kind in EditorRules.DiagramKinds)
        {
            var text = MarkdownEditing.InsertMermaid("", 0, 0, kind).Text;
            Assert.True(kind == "flowchart" || text != fallback, kind + " falls back to the default sample");
            var block = Assert.Single(DocumentParser.Parse(text).Preview.Blocks.OfType<DiagramBlockIr>());
            Assert.Null(block.Diagram.Error);
            Assert.Equal(Offered.GetValueOrDefault(kind), block.Kind);
            Assert.Null(MermaidEngine.Layout(block.Diagram).Error);
        }
    }
}
