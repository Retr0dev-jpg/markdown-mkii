using System.Text.RegularExpressions;
using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;

namespace MarkdownMkII.Core.Text;

public static partial class MarkdownTags
{
    private const int MaxLength = 64;

    // A tag starts a word of prose; code, links, headings and an escaped '#' are not prose.
    [GeneratedRegex(@"(?<!\S)#(\p{L}[\p{L}\p{M}\p{Nd}_\-/]*)")]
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
                var tag = match.Groups[1].Value.TrimEnd('/');
                if (tag.Length <= MaxLength)
                {
                    tags.Add(tag);
                }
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

                // A list splits on its items, a plain value on commas and spaces, as the import does.
                var items = raw.TrimStart().StartsWith('[')
                    ? FrontMatter.List(frontMatter, key)
                    : raw.Split([',', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
                foreach (var item in items)
                {
                    var tag = item.Trim().TrimStart('#');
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
