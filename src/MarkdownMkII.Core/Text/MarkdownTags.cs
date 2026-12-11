using System.Text.RegularExpressions;
using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;

namespace MarkdownMkII.Core.Text;

public static partial class MarkdownTags
{
    // A tag starts a word of prose; code, links, headings and an escaped '#' are not prose.
    [GeneratedRegex(@"(?<!\S)#([A-Za-z][\w\-]{0,40})")]
    private static partial Regex Pattern();

    public static IReadOnlyList<string> Extract(
        string markdown,
        IReadOnlyDictionary<string, string>? frontMatter = null)
        => Extract(Markdig.Markdown.Parse(markdown ?? string.Empty, PipelineFactory.Preview), frontMatter);

    public static IReadOnlyList<string> Extract(
        MarkdownDocument document,
        IReadOnlyDictionary<string, string>? frontMatter = null)
    {
        var tags = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, text) in MarkdownProse.Blocks(document, headings: false))
        {
            foreach (Match match in Pattern().Matches(text))
            {
                tags.Add(match.Groups[1].Value);
            }
        }

        if (frontMatter is not null)
        {
            foreach (var key in new[] { "tags", "tag" })
            {
                if (!frontMatter.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                foreach (var piece in raw.Split([',', ' ', '[', ']', '|'], StringSplitOptions.RemoveEmptyEntries))
                {
                    var tag = piece.Trim().Trim('#');
                    if (tag.Length > 0)
                    {
                        tags.Add(tag);
                    }
                }
            }
        }

        return tags.ToList();
    }
}
