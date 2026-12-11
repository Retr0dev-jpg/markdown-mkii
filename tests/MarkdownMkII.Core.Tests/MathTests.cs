using System.Text.RegularExpressions;
using MarkdownMkII.Core.Models;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Services;
using MkTeX;

namespace MarkdownMkII.Core.Tests;

/// <summary>Tests that compare instances from the static <see cref="RenderCache"/>: they must not run while another test clears it.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class RenderCacheCollection
{
    public const string Name = "RenderCache";
}

[Collection(RenderCacheCollection.Name)]
public class MathTests
{
    [Fact]
    public void Block_Formula_Carries_A_Display_Layout()
    {
        var block = Assert.Single(DocumentParser.Parse("$$\n\\sum_{i=1}^n i = \\frac{n(n+1)}{2}\n$$\n").Preview.Blocks.OfType<MathBlockIr>());
        Assert.Null(block.Layout.Error);
        Assert.Equal(RenderCache.MathFontSize, block.Layout.FontSize);
        Assert.Contains(block.Layout.Items, item => item is GlyphItem);
        Assert.True(block.Layout.Depth > 0);
    }

    [Fact]
    public void Inline_Formula_Uses_Text_Style_And_Double_Dollars_Use_Display()
    {
        var paragraph = Assert.Single(DocumentParser.Parse("Sum $\\sum_i x_i$ and $$\\sum_i x_i$$.\n").Preview.Blocks.OfType<ParagraphBlockIr>());
        var formulas = paragraph.Inlines.OfType<MathInline>().ToList();
        Assert.Equal(2, formulas.Count);
        Assert.All(formulas, f => Assert.Null(f.Layout.Error));
        Assert.True(formulas[1].Layout.TotalHeight > formulas[0].Layout.TotalHeight);
    }

    [Theory]
    [InlineData(@"\alpha + \beta \rightarrow \infty")]
    [InlineData(@"\frac{a}{b}")]
    [InlineData(@"\mathbb{R}")]
    [InlineData(@"\sqrt{x}")]
    [InlineData(@"\wedge \therefore \iota \leftrightarrow \rho \subseteq \degree")]
    public void Common_Commands_Lay_Out(string expression) => Assert.Null(RenderCache.Math(expression, display: false).Error);

    [Fact]
    public void Command_Without_Its_Argument_Is_An_Error() =>
        Assert.Equal(MathErrorCode.MissingArgument, RenderCache.Math(@"\sqrt", display: false).Error?.Code);

    [Fact]
    public void Invalid_Formula_Reports_Code_And_Position()
    {
        var block = Assert.Single(DocumentParser.Parse("$$\n\\frac{a}{b\n$$\n").Preview.Blocks.OfType<MathBlockIr>());
        Assert.NotNull(block.Layout.Error);
        Assert.True(Enum.IsDefined(block.Layout.Error!.Code));
    }

    [Fact]
    public void Layouts_Are_Reused_For_The_Same_Source()
    {
        var first = RenderCache.Math("x^2", display: false);
        Assert.Same(first, RenderCache.Math("x^2", display: false));
        Assert.NotSame(first, RenderCache.Math("x^2", display: true));
    }

    [Fact]
    public void Export_Writes_Formulas_And_Diagrams_As_Svg_With_Unique_Ids()
    {
        const string markdown = "Inline $\\sqrt{x}$ and $\\sqrt{y}$.\n\n$$\n\\int_0^1 x\\,dx \\tag{1}\n$$\n\n```mermaid\nflowchart LR\nA --> B\n```\n\n```mermaid\nsequenceDiagram\nA->>B: hi\n```\n";
        var html = ExportHtmlService.Export(markdown, "t");
        Assert.Equal(6, Regex.Count(html, "<svg"));
        Assert.Contains("class=\"math-tag\"", html, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Count(html, "<figure class=\"diagram\">"));
        Assert.DoesNotContain("language-mermaid", html, StringComparison.Ordinal);
        var ids = Regex.Matches(html, "\\sid=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
        Assert.NotEmpty(ids);
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Export_Keeps_Source_For_Invalid_Formulas_And_Diagrams()
    {
        var html = ExportHtmlService.Export("Bad $\\frac{a$ here.\n\n```mermaid\nflowchart TD\n  A --> \n```\n", "t");
        Assert.DoesNotContain("<svg", html, StringComparison.Ordinal);
        Assert.Contains("\\frac{a", html, StringComparison.Ordinal);
        Assert.Contains("language-mermaid", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_Uses_The_Dark_Diagram_Theme_With_The_Dark_Css()
    {
        const string markdown = "```mermaid\nflowchart LR\nA --> B\n```\n";
        var light = ExportHtmlService.Export(markdown, "t", new ExportSettings { CssTheme = "fluent" });
        var dark = ExportHtmlService.Export(markdown, "t", new ExportSettings { CssTheme = "dark" });
        static string Svg(string html) => html[html.IndexOf("<svg", StringComparison.Ordinal)..html.IndexOf("</svg>", StringComparison.Ordinal)];
        Assert.NotEqual(Svg(light), Svg(dark));
    }
}
