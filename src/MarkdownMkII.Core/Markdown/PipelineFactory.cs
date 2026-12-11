using Markdig;
using Markdig.Extensions.AutoIdentifiers;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace MarkdownMkII.Core.Markdown;

/// <summary>
/// The app's Markdig pipelines. Extensions are listed one by one
/// (no <c>UseAdvancedExtensions</c>) so the behavior stays deterministic.
/// </summary>
public static class PipelineFactory
{
    public static MarkdownPipeline Preview { get; } = Create(disableHtml: true);

    public static MarkdownPipeline Export { get; } = Create(disableHtml: false);

    public static MarkdownPipeline Create(bool disableHtml)
    {
        var builder = new MarkdownPipelineBuilder()
            .UsePreciseSourceLocation()
            .UsePipeTables()
            .UseGridTables()
            .UseTaskLists()
            .UseAutoLinks()
            .UseFootnotes()
            .UseDefinitionLists()
            .UseListExtras()
            .UseEmphasisExtras(EmphasisExtraOptions.Default)
            .UseGenericAttributes()
            .UseAutoIdentifiers(AutoIdentifierOptions.GitHub)
            .UseYamlFrontMatter()
            .UseMediaLinks()
            .UseFigures()
            .UseCitations()
            .UseCustomContainers()
            .UseMathematics()
            .UseEmojiAndSmiley()
            .Use<WikiLinkExtension>();

        if (disableHtml)
        {
            builder.DisableHtml();
        }
        else
        {
            builder.DocumentProcessed += PrepareForHtml;
        }

        return builder.Build();
    }

    /// <summary>
    /// Exported HTML is opened in a browser, so script URLs and event attributes from an imported note are dropped.
    /// Raw HTML is kept as written (docs/limits.md).
    /// </summary>
    private static void PrepareForHtml(MarkdownDocument document)
    {
        foreach (var node in document.Descendants())
        {
            switch (node)
            {
                case WikiLinkInline wiki when wiki.IsImage && !WikiIndex.IsImageTarget(wiki.Target):
                    // An embedded PDF or audio file has no transclusion in HTML: it stays a link, not a broken <img>.
                    wiki.IsImage = false;
                    break;
                case AutolinkInline autolink when IsScriptUrl(autolink.Url, image: false):
                    autolink.Url = "#";
                    break;
            }

            if (node is LinkInline link && IsScriptUrl(link.Url, link.IsImage))
            {
                link.Url = "#";
            }

            node.TryGetAttributes()?.Properties?.RemoveAll(property =>
                property.Key.StartsWith("on", StringComparison.OrdinalIgnoreCase) || IsScriptUrl(property.Value, image: false));
        }
    }

    private static bool IsScriptUrl(string? url, bool image)
    {
        if (string.IsNullOrEmpty(url))
        {
            return false;
        }

        // Browsers ignore whitespace and control characters inside the scheme ("java\tscript:").
        var scheme = new string(url.Where(ch => !char.IsWhiteSpace(ch) && !char.IsControl(ch)).Take(16).ToArray());
        return scheme.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
               scheme.StartsWith("vbscript:", StringComparison.OrdinalIgnoreCase) ||
               scheme.StartsWith("data:", StringComparison.OrdinalIgnoreCase) &&
               !(image && scheme.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase));
    }
}
