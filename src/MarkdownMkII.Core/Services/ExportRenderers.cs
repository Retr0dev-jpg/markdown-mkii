using System.Globalization;
using System.Text;
using Markdig.Extensions.Mathematics;
using Markdig.Renderers;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using MarkdownMkII.Core.Highlight;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Preview;
using MkMermaid;
using MkTeX;
using DiagramSvgWriter = MkMermaid.Scene.SvgRenderer;
using DiagramSvgOptions = MkMermaid.Scene.SvgOptions;
using MathSvgWriter = MkTeX.Rendering.SvgRenderer;
using MathSvgOptions = MkTeX.Rendering.SvgOptions;
using MdMathInline = Markdig.Extensions.Mathematics.MathInline;

namespace MarkdownMkII.Core.Services;

/// <summary>
/// Export HTML with formulas and diagrams as inline SVG and highlighted code; anything that fails to render keeps
/// Markdig's output.
/// </summary>
internal static class ExportRenderers
{
    public static string ToHtml(MarkdownDocument document, bool dark, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var pipeline = PipelineFactory.Export;
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var renderer = new HtmlRenderer(writer);
        pipeline.Setup(renderer);
        var context = new ExportContext(dark, cancellationToken);
        var renderers = renderer.ObjectRenderers;
        if (renderers.FindExact<HtmlMathBlockRenderer>() is { } mathBlock)
        {
            renderers.Replace<HtmlMathBlockRenderer>(new MathBlockSvg(mathBlock, context));
        }

        if (renderers.FindExact<HtmlMathInlineRenderer>() is { } mathInline)
        {
            renderers.Replace<HtmlMathInlineRenderer>(new MathInlineSvg(mathInline, context));
        }

        if (renderers.FindExact<CodeBlockRenderer>() is not null)
        {
            renderers.Replace<CodeBlockRenderer>(new CodeBlockHtml(context));
        }

        renderer.Render(document);
        writer.Flush();
        return writer.ToString();
    }

    /// <summary>
    /// State of one export. Layouts stay here rather than in <see cref="RenderCache"/>: a lock clears that cache, and
    /// an export still running in the background must not fill it again with the note's sources.
    /// </summary>
    private sealed class ExportContext(bool dark, CancellationToken cancellationToken)
    {
        private readonly Dictionary<(string Source, bool Display), MathLayout> formulas = [];
        private readonly Dictionary<string, MermaidDiagram> diagrams = new(StringComparer.Ordinal);
        private int next;

        public bool Dark { get; } = dark;

        /// <summary>Checked before each formula, diagram and code block, the slow parts: a lock cancels the export between them.</summary>
        public void ThrowIfCancelled() => cancellationToken.ThrowIfCancellationRequested();

        /// <summary>Several SVGs share one page, so each gets its own prefix for the ids in its &lt;defs&gt;.</summary>
        public string NextId(string kind) => kind + (++next).ToString(CultureInfo.InvariantCulture) + "-";

        public MathLayout Math(string expression, bool display)
        {
            if (!formulas.TryGetValue((expression, display), out var layout))
            {
                layout = MathEngine.Layout(expression, new MathOptions { Display = display, FontSize = RenderCache.MathFontSize });
                formulas[(expression, display)] = layout;
            }

            return layout;
        }

        public MermaidDiagram Diagram(string source)
        {
            if (!diagrams.TryGetValue(source, out var diagram))
            {
                diagram = MermaidEngine.Parse(source);
                diagrams[source] = diagram;
            }

            return diagram;
        }
    }

    private sealed class MathBlockSvg(IMarkdownObjectRenderer fallback, ExportContext context) : HtmlObjectRenderer<MathBlock>
    {
        protected override void Write(HtmlRenderer renderer, MathBlock obj)
        {
            context.ThrowIfCancelled();
            var expression = obj.Lines.ToString().Trim();
            var layout = context.Math(expression, display: true);
            if (layout.Error is not null)
            {
                fallback.Write(renderer, obj);
                return;
            }

            renderer.Write("<div class=\"math\">")
                .Write(MathSvgWriter.Render(layout, new MathSvgOptions { IdPrefix = context.NextId("m"), Title = expression, InlineBaseline = false, Standalone = false }));
            if (layout.Tag is { } tag)
            {
                renderer.Write("<span class=\"math-tag\">")
                    .Write(MathSvgWriter.Render(tag, new MathSvgOptions { IdPrefix = context.NextId("m"), Standalone = false }))
                    .Write("</span>");
            }

            renderer.WriteLine("</div>");
        }
    }

    private sealed class MathInlineSvg(IMarkdownObjectRenderer fallback, ExportContext context) : HtmlObjectRenderer<MdMathInline>
    {
        protected override void Write(HtmlRenderer renderer, MdMathInline obj)
        {
            context.ThrowIfCancelled();
            var expression = obj.Content.ToString();
            var layout = context.Math(expression, display: obj.DelimiterCount > 1);
            if (layout.Error is not null)
            {
                fallback.Write(renderer, obj);
                return;
            }

            renderer.Write("<span class=\"math\">")
                .Write(MathSvgWriter.Render(layout, new MathSvgOptions { IdPrefix = context.NextId("m"), Title = expression, Standalone = false }))
                .Write("</span>");
        }
    }

    /// <summary>
    /// Diagrams as SVG and other code blocks highlighted from the parsed block, so raw HTML &lt;pre&gt; blocks in the
    /// note are left alone and the language is read unescaped.
    /// </summary>
    private sealed class CodeBlockHtml(ExportContext context) : HtmlObjectRenderer<CodeBlock>
    {
        protected override void Write(HtmlRenderer renderer, CodeBlock obj)
        {
            context.ThrowIfCancelled();
            var info = (obj as FencedCodeBlock)?.Info;
            var lines = obj.Lines;
            var code = new StringBuilder();
            for (var i = 0; i < lines.Count; i++)
            {
                code.Append(lines.Lines[i].Slice.AsSpan()).Append('\n');
            }

            var text = code.ToString();
            if (DiagramSource.FromFence(info, text.TrimEnd('\r', '\n')) is { } source)
            {
                var diagram = context.Diagram(source);
                var scene = diagram.Error is null ? MermaidEngine.Layout(diagram, new MermaidOptions { Theme = context.Dark ? "dark" : "default" }) : null;
                if (scene is { Error: null })
                {
                    renderer.Write("<figure class=\"diagram\">")
                        .Write(DiagramSvgWriter.Render(scene, new DiagramSvgOptions { IdPrefix = context.NextId("d"), Title = diagram.Title, Standalone = false }))
                        .WriteLine("</figure>");
                    return;
                }
            }

            renderer.EnsureLine();
            renderer.Write("<pre><code").WriteAttributes(obj).Write('>');
            var cursor = 0;
            foreach (var token in CodeTokenizer.Tokenize(text, info))
            {
                if (token.Start > cursor)
                {
                    renderer.WriteEscape(text.AsSpan(cursor, token.Start - cursor));
                }

                if (token.Kind == CodeTokenKind.Plain)
                {
                    renderer.WriteEscape(text.AsSpan(token.Start, token.Length));
                }
                else
                {
                    renderer.Write("<span class=\"tok-").Write(token.Kind.ToString().ToLowerInvariant()).Write("\">");
                    renderer.WriteEscape(text.AsSpan(token.Start, token.Length));
                    renderer.Write("</span>");
                }

                cursor = token.Start + token.Length;
            }

            if (cursor < text.Length)
            {
                renderer.WriteEscape(text.AsSpan(cursor));
            }

            renderer.WriteLine("</code></pre>");
            renderer.EnsureLine();
        }
    }
}
