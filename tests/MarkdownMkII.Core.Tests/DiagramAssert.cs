using MkMermaid;
using MkMermaid.Scene;

namespace MarkdownMkII.Core.Tests;

internal static class DiagramAssert
{
    /// <summary>Renders Mermaid source, asserts it has no error and returns the drawn text lines.</summary>
    public static IReadOnlyList<string> Renders(string source, DiagramKind kind)
    {
        var diagram = MermaidEngine.Parse(source);
        Assert.Null(diagram.Error);
        Assert.Equal(kind, diagram.Kind);
        var scene = MermaidEngine.Layout(diagram);
        Assert.Null(scene.Error);
        return scene.Items.OfType<TextItem>().Select(t => t.Text).ToList();
    }
}
