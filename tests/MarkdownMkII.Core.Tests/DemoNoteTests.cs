using MarkdownMkII.Core.Preview;
using MkMermaid;

namespace MarkdownMkII.Core.Tests;

/// <summary>The runtime check and the Store screenshots use this note; it must stay free of errors.</summary>
public class DemoNoteTests
{
    [Fact]
    public void Demo_Note_Draws_Every_Formula_And_Diagram()
    {
        var path = Path.Combine(FindRepoRoot(), "tests", "MarkdownMkII.App.RuntimeChecks", "Samples", "Formulas and diagrams.md");
        var document = PreviewBuilder.Build(File.ReadAllText(path));

        var formulas = document.Blocks.OfType<MathBlockIr>().ToList();
        var inline = document.Blocks.OfType<ParagraphBlockIr>().SelectMany(p => p.Inlines).OfType<MathInline>().ToList();
        var diagrams = document.Blocks.OfType<DiagramBlockIr>().ToList();

        Assert.Equal(5, formulas.Count);
        Assert.Equal(3, inline.Count);
        Assert.All(formulas, f => Assert.Null(f.Layout.Error));
        Assert.All(inline, f => Assert.Null(f.Layout.Error));
        Assert.Equal(25, diagrams.Count);
        Assert.All(diagrams, d =>
        {
            Assert.Null(d.Diagram.Error);
            Assert.Null(MermaidEngine.Layout(d.Diagram).Error);
        });
        Assert.Equal(23, diagrams.Where(d => d.Language == "mermaid").Select(d => d.Kind).Distinct().Count());
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MarkdownMkII.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("MarkdownMkII.slnx");
    }
}
