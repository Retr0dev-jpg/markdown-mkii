using System.Text.RegularExpressions;
using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;

namespace MarkdownMkII.Core.Text;

public static partial class MarkdownCitations
{
    private static readonly char[] TrailingPunctuation = [':', '.', '#', '$', '%', '&', '+', '?', '<', '>', '~', '/', '-'];

    // A bracketed group that cites at least one key: [@a], [@a; @b], [see @a, p. 3], [-@a].
    [GeneratedRegex(@"\[([^\[\]@]*@[^\[\]]*)\]")]
    private static partial Regex Group();

    [GeneratedRegex(@"(?<![\w@.])@([\p{L}\p{N}_][\w:.#$%&+?<>~/\-]*)")]
    private static partial Regex Key();

    // The entry line Upsert writes for each key.
    [GeneratedRegex(@"^- \[@[^\]\s]+\]\s*$")]
    private static partial Regex Entry();

    public static IReadOnlyList<string> Keys(string markdown)
        => Keys(Markdig.Markdown.Parse(markdown ?? string.Empty, PipelineFactory.Preview), skip: null);

    /// <summary>
    /// Lists every cited key in the bibliography section under <paramref name="heading"/>. Only the entries this
    /// method writes are replaced: other lines of the section and its subsections stay as they are.
    /// </summary>
    public static EditResult Upsert(string markdown, string heading = "References")
    {
        markdown ??= string.Empty;
        heading = (heading ?? string.Empty).Trim();
        var document = Markdig.Markdown.Parse(markdown, PipelineFactory.Preview);
        var map = new LineMap(markdown);
        var outline = TocExtractor.Extract(document, map.LineCount, map);
        var section = outline.FirstOrDefault(node =>
            node.Level == 2 && string.Equals(node.Title, heading, StringComparison.OrdinalIgnoreCase));
        if (section is null)
        {
            return MarkdownEditing.UpsertHeadingSection(markdown, heading, EntryLines(Keys(document, skip: null)));
        }

        // The section's own lines stop at its first subheading; the empty line LineMap adds after a final
        // line break is not one of them.
        var first = section.TitleEndLine + 1;
        var last = outline.FirstOrDefault(node => node.SourceLine > section.SourceLine && node.SourceLine <= section.SourceEndLine)
            ?.SourceLine - 1 ?? section.SourceEndLine;
        if (last == map.LineCount - 1 && last >= first && map.OffsetOfLine(last) == markdown.Length)
        {
            last--;
        }

        var keys = Keys(document, line => line >= first && line <= last);
        var lines = Enumerable.Range(first, Math.Max(0, last - first + 1)).Select(map.LineText).ToList();
        var firstEntry = lines.FindIndex(line => Entry().IsMatch(line));
        lines.RemoveAll(line => Entry().IsMatch(line));
        if (keys.Count > 0)
        {
            var lastText = lines.FindLastIndex(line => line.Trim().Length > 0);
            var at = firstEntry >= 0 ? firstEntry : lastText >= 0 ? lastText + 1 : lines.Count;
            var entries = keys.Select(key => "- [@" + key + "]").ToList();
            if (at < lines.Count && lines[at].Trim().Length > 0 || at == lines.Count && map.OffsetOfLine(last + 1) < markdown.Length)
            {
                entries.Add(string.Empty);
            }

            if (at == 0 || lines[at - 1].Trim().Length > 0 && !IsListItem(lines[at - 1]))
            {
                entries.Insert(0, string.Empty);
            }

            lines.InsertRange(at, entries);
        }

        var start = map.OffsetOfLine(first);
        var end = map.OffsetOfLine(last + 1);
        var glue = start == markdown.Length && lines.Count > 0 && !markdown.EndsWith('\n') ? "\n" : string.Empty;
        var next = markdown[..start] + glue + string.Concat(lines.Select(line => line + "\n")) + markdown[end..];
        return new EditResult(next, map.OffsetOfLine(section.SourceLine), 0);
    }

    private static string EntryLines(IReadOnlyList<string> keys)
        => keys.Count == 0 ? string.Empty : string.Join('\n', keys.Select(key => "- [@" + key + "]")) + "\n";

    private static bool IsListItem(string line)
        => line.TrimStart() is { Length: > 1 } trimmed && trimmed[0] is '-' or '*' or '+' && trimmed[1] == ' ';

    private static IReadOnlyList<string> Keys(MarkdownDocument document, Func<int, bool>? skip)
    {
        var keys = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (block, text) in MarkdownProse.Blocks(document, headings: true))
        {
            if (skip?.Invoke(block.Line) == true)
            {
                continue;
            }

            foreach (Match group in Group().Matches(text))
            {
                foreach (Match key in Key().Matches(group.Groups[1].Value))
                {
                    var value = key.Groups[1].Value.TrimEnd(TrailingPunctuation);
                    if (value.Length > 0)
                    {
                        keys.Add(value);
                    }
                }
            }
        }

        return keys.ToList();
    }
}
