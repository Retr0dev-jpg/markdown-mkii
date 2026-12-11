using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Markdig.Extensions.Yaml;
using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Models;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Services;

public static partial class ExportHtmlService
{
    // Raw HTML from the note is kept (details, kbd, embeds), but scripts, event handlers and javascript: links
    // must not run when the exported page is opened.
    private const string ContentSecurityPolicy =
        "default-src 'none'; img-src * data: file:; media-src * data: file:; frame-src https:; style-src 'unsafe-inline'; base-uri 'none'; form-action 'none'";

    /// <summary>
    /// The note as a standalone HTML page. <paramref name="culture"/> is the interface language, used for the page
    /// language when the front matter has no <c>lang</c> or <c>language</c> field. <paramref name="cancellationToken"/>
    /// stops the export between formulas, diagrams and code blocks.
    /// </summary>
    public static string Export(string markdown, string? title = null, ExportSettings? settings = null, CultureInfo? culture = null, CancellationToken cancellationToken = default)
    {
        settings ??= new ExportSettings();
        markdown ??= string.Empty;
        // One parse with the export pipeline gives the body, the outline (with the body's heading ids) and the front matter.
        var document = Markdig.Markdown.Parse(markdown, PipelineFactory.Export);
        var frontMatter = ReadFrontMatter(document);
        var outline = TocExtractor.Extract(document);
        if (string.IsNullOrWhiteSpace(title))
        {
            title = frontMatter.GetValueOrDefault("title") is { Length: > 0 } frontTitle
                ? frontTitle
                : outline.FirstOrDefault()?.Title ?? "Markdown";
        }

        var dark = settings.EmbedCss && IsDark(settings.CssTheme);
        var body = RewriteMarkdownHrefs(ExportRenderers.ToHtml(document, dark, cancellationToken));
        var css = settings.EmbedCss ? EmbeddedCss(settings.CssTheme) : string.Empty;
        var front = settings.IncludeFrontMatter && frontMatter.Count > 0
            ? RenderFrontMatter(frontMatter)
            : string.Empty;
        var toc = settings.IncludeToc ? RenderToc(outline) : string.Empty;
        var language = Language(frontMatter, culture);

        return "<!DOCTYPE html>\n<html" + (language is null ? string.Empty : " lang=\"" + LinkResolver.EncodeHtml(language) + "\"") + ">\n<head>\n"
            + "<meta charset=\"utf-8\" />\n"
            + "<meta http-equiv=\"Content-Security-Policy\" content=\"" + ContentSecurityPolicy + "\" />\n"
            + "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />\n"
            + "<title>" + LinkResolver.EncodeHtml(title) + "</title>\n<style>\n"
            + css + "\n</style>\n</head>\n<body>\n<article class=\"markdown-body\">\n"
            + front + "\n" + toc + body + "\n</article>\n</body>\n</html>\n";
    }

    private static IReadOnlyDictionary<string, string> ReadFrontMatter(MarkdownDocument document)
    {
        var block = document.OfType<YamlFrontMatterBlock>().FirstOrDefault();
        FrontMatter.TryParse(block?.Lines.ToString(), out var fields);
        return fields;
    }

    private static string? Language(IReadOnlyDictionary<string, string> frontMatter, CultureInfo? culture)
    {
        foreach (var key in new[] { "lang", "language" })
        {
            if (frontMatter.GetValueOrDefault(key)?.Trim() is { } value && LanguageTagRegex().IsMatch(value))
            {
                return value;
            }
        }

        return string.IsNullOrEmpty(culture?.Name) ? null : culture.Name;
    }

    [GeneratedRegex(@"^[A-Za-z]{2,8}(-[A-Za-z0-9]{1,8})*$")]
    private static partial Regex LanguageTagRegex();

    private static string RenderFrontMatter(IReadOnlyDictionary<string, string> fields)
    {
        var rows = string.Join(
            Environment.NewLine,
            fields.Select(pair => $"<tr><th>{LinkResolver.EncodeHtml(pair.Key)}</th><td>{LinkResolver.EncodeHtml(pair.Value)}</td></tr>"));
        return $"<details class=\"front-matter\"><summary>Front matter</summary><table>{rows}</table></details>";
    }

    private static string RenderToc(IReadOnlyList<OutlineNode> outline)
    {
        if (outline is null || outline.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        builder.Append("<nav class=\"toc\"><ol>");
        foreach (var item in outline)
        {
            builder.Append("<li class=\"toc-").Append(item.Level).Append("\"><a href=\"#")
                .Append(LinkResolver.EncodeHtml(item.Id)).Append("\">")
                .Append(LinkResolver.EncodeHtml(item.Title)).Append("</a></li>");
        }

        builder.Append("</ol></nav>\n");
        return builder.ToString();
    }

    private static bool IsDark(string? theme) => string.Equals(theme, "dark", StringComparison.OrdinalIgnoreCase);

    public static string EmbeddedCss(string? theme)
    {
        var dark = IsDark(theme);
        var bg = dark ? "#1c1c1c" : "#f3f3f3";
        var fg = dark ? "#f3f3f3" : "#1c1c1c";
        var accent = "#0067c0";
        var codeBg = dark ? "#2d2d2d" : "#f6f8fa";
        var quote = dark ? "#3b3b3b" : "#d1d1d1";
        return ":root { color-scheme: " + (dark ? "dark" : "light") + "; }\n"
            + "html, body { margin: 0; padding: 0; background: " + bg + "; color: " + fg + ";\n"
            + "  font-family: \"Segoe UI Variable\", \"Segoe UI\", sans-serif; line-height: 1.55; }\n"
            + ".markdown-body { max-width: 860px; margin: 32px auto; padding: 0 24px 64px; }\n"
            + "h1, h2, h3, h4 { font-weight: 600; line-height: 1.25; }\n"
            + "h1 { font-size: 2rem; } h2 { font-size: 1.5rem; } h3 { font-size: 1.25rem; }\n"
            + "a { color: " + accent + "; }\n"
            + "code, pre { font-family: \"Cascadia Code\", Consolas, monospace; background: " + codeBg + "; }\n"
            + "pre { padding: 12px 16px; overflow: auto; border-radius: 8px; }\n"
            + "code { padding: 0.1em 0.35em; border-radius: 4px; }\n"
            + "pre code { padding: 0; background: transparent; }\n"
            + ".tok-keyword { color: " + (dark ? "#79c0ff" : "#0550ae") + "; }\n"
            + ".tok-string { color: " + (dark ? "#a5d6ff" : "#0a3069") + "; }\n"
            + ".tok-comment { color: " + (dark ? "#8b949e" : "#6e7781") + "; font-style: italic; }\n"
            + ".tok-number { color: " + (dark ? "#79c0ff" : "#0550ae") + "; }\n"
            + ".tok-typename { color: " + (dark ? "#ffa657" : "#953800") + "; }\n"
            + ".tok-punctuation { opacity: 0.85; }\n"
            + "blockquote { margin: 0; padding: 0.2em 1em; border-left: 4px solid " + quote + "; color: inherit; opacity: 0.9; }\n"
            + "table { border-collapse: collapse; width: 100%; }\n"
            + "th, td { border: 1px solid " + quote + "; padding: 6px 10px; }\n"
            + "img { max-width: 100%; }\n"
            + "div.math { display: grid; grid-template-columns: 1fr auto 1fr; align-items: center; margin: 1em 0; overflow-x: auto; }\n"
            + "div.math > svg { grid-column: 2; }\n"
            + ".math-tag { grid-column: 3; justify-self: end; }\n"
            + "figure.diagram { margin: 1em 0; overflow-x: auto; text-align: center; }\n"
            + "figure.diagram svg { max-width: 100%; height: auto; }\n"
            + "hr { border: none; border-top: 1px solid " + quote + "; }\n"
            + ".front-matter { margin-bottom: 1.5rem; }\n"
            + ".toc { margin: 0 0 1.5rem; padding: 0.75rem 1.25rem; border: 1px solid " + quote + "; border-radius: 8px; }\n"
            + ".toc ol { margin: 0; padding-left: 1.25rem; }\n"
            + ".toc a { text-decoration: none; }\n"
            + ".toc-1 { font-weight: 600; }\n"
            + ".toc-2 { margin-left: 0.35rem; }\n"
            + ".toc-3 { margin-left: 0.7rem; }\n";
    }

    public static string RewriteMarkdownHrefs(string html)
    {
        return MarkdownHrefRegex().Replace(html, match =>
        {
            var target = WebUtility.HtmlDecode(match.Groups[1].Value).Replace('\\', '/');
            // Only links relative to the note: a scheme (file:, ftp:, a drive letter), a rooted path or a fragment stays.
            if (SchemeRegex().IsMatch(target) || target.StartsWith('/') || target.StartsWith('#'))
            {
                return match.Value;
            }

            var fragment = WebUtility.HtmlDecode(match.Groups[2].Value);
            return "href=\"" + LinkResolver.EncodeHtml(target + ".html" + fragment) + "\"";
        });
    }

    [GeneratedRegex(@"href=""([^""]+)\.md(#[^""]*)?""", RegexOptions.IgnoreCase)]
    private static partial Regex MarkdownHrefRegex();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.\-]*:")]
    private static partial Regex SchemeRegex();
}
