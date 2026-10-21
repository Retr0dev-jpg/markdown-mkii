using System.Globalization;
using Markdig.Extensions.Mathematics;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Preview;
using MkMermaid;
using DiagramSvgWriter = MkMermaid.Scene.SvgRenderer;
using DiagramSvgOptions = MkMermaid.Scene.SvgOptions;
using MathSvgWriter = MkTeX.Rendering.SvgRenderer;
using MathSvgOptions = MkTeX.Rendering.SvgOptions;
using MdMathInline = Markdig.Extensions.Mathematics.MathInline;

namespace MarkdownMkII.Core.Services;

/// <summary>Export HTML with formulas and diagrams as inline SVG; anything that fails to render keeps Markdig's output.</summary>
internal static class ExportRenderers
{
    public static string ToHtml(string markdown, bool dark)
    {
        var pipeline = PipelineFactory.Export;
        var document = Markdig.Markdown.Parse(markdown, pipeline);
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var renderer = new HtmlRenderer(writer);
        pipeline.Setup(renderer);
        var ids = new IdSource();
        var renderers = renderer.ObjectRenderers;
        if (renderers.FindExact<HtmlMathBlockRenderer>() is { } mathBlock)
        {
            renderers.Replace<HtmlMathBlockRenderer>(new MathBlockSvg(mathBlock, ids));
        }

        if (renderers.FindExact<HtmlMathInlineRenderer>() is { } mathInline)
        {
            renderers.Replace<HtmlMathInlineRenderer>(new MathInlineSvg(mathInline, ids));
        }

        if (renderers.FindExact<CodeBlockRenderer>() is { } code)
        {
            renderers.Replace<CodeBlockRenderer>(new DiagramSvg(code, ids, dark));
        }

        renderer.Render(document);
        writer.Flush();
        return writer.ToString();
    }

    /// <summary>Several SVGs share one page, so each gets its own prefix for the ids in its &lt;defs&gt;.</summary>
    private sealed class IdSource
    {
        private int next;

        public string Next(string kind) => kind + (++next).ToString(CultureInfo.InvariantCulture) + "-";
    }

    private sealed class MathBlockSvg(IMarkdownObjectRenderer fallback, IdSource ids) : HtmlObjectRenderer<MathBlock>
    {
        protected override void Write(HtmlRenderer renderer, MathBlock obj)
        {
            var expression = obj.Lines.ToString().Trim();
            var layout = RenderCache.Math(expression, display: true);
            if (layout.Error is not null)
            {
                fallback.Write(renderer, obj);
                return;
            }

            renderer.Write("<div class=\"math\">")
                .Write(MathSvgWriter.Render(layout, new MathSvgOptions { IdPrefix = ids.Next("m"), Title = expression, InlineBaseline = false, Standalone = false }));
            if (layout.Tag is { } tag)
            {
                renderer.Write("<span class=\"math-tag\">")
                    .Write(MathSvgWriter.Render(tag, new MathSvgOptions { IdPrefix = ids.Next("m"), Standalone = false }))
                    .Write("</span>");
            }

            renderer.WriteLine("</div>");
        }
    }

    private sealed class MathInlineSvg(IMarkdownObjectRenderer fallback, IdSource ids) : HtmlObjectRenderer<MdMathInline>
    {
        protected override void Write(HtmlRenderer renderer, MdMathInline obj)
        {
            var expression = obj.Content.ToString();
            var layout = RenderCache.Math(expression, display: obj.DelimiterCount > 1);
            if (layout.Error is not null)
            {
                fallback.Write(renderer, obj);
                return;
            }

            renderer.Write("<span class=\"math\">")
                .Write(MathSvgWriter.Render(layout, new MathSvgOptions { IdPrefix = ids.Next("m"), Title = expression, Standalone = false }))
                .Write("</span>");
        }
    }

    private sealed class DiagramSvg(IMarkdownObjectRenderer fallback, IdSource ids, bool dark) : HtmlObjectRenderer<CodeBlock>
    {
        protected override void Write(HtmlRenderer renderer, CodeBlock obj)
        {
            var language = (obj as FencedCodeBlock)?.Info;
            var code = obj.Lines.ToString().TrimEnd('\r', '\n');
            if (DiagramSource.FromFence(language, code) is { } source)
            {
                var diagram = RenderCache.Diagram(source);
                var scene = diagram.Error is null ? MermaidEngine.Layout(diagram, new MermaidOptions { Theme = dark ? "dark" : "default" }) : null;
                if (scene is { Error: null })
                {
                    renderer.Write("<figure class=\"diagram\">")
                        .Write(DiagramSvgWriter.Render(scene, new DiagramSvgOptions { IdPrefix = ids.Next("d"), Title = diagram.Title, Standalone = false }))
                        .WriteLine("</figure>");
                    return;
                }
            }

            fallback.Write(renderer, obj);
        }
    }
}
