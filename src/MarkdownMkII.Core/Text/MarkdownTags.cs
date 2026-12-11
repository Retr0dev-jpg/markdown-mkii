using System.Text.RegularExpressions;

namespace MarkdownMkII.Core.Text;

public static partial class MarkdownTags
{
    [GeneratedRegex(@"(?<![&\w])#([A-Za-z][\w\-]{0,40})")]
    private static partial Regex Pattern();

    public static IReadOnlyList<string> Extract(
        string markdown,
        IReadOnlyDictionary<string, string>? frontMatter = null)
    {
        var tags = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        markdown ??= string.Empty;
        var map = new LineMap(markdown);
        var fenceState = new MarkdownFence();
        for (var line = 0; line < map.LineCount; line++)
        {
            var text = map.LineText(line);
            var trimmed = text.TrimStart();
            if (fenceState.Advance(text))
            {
                continue;
            }

            if (fenceState.IsOpen || IsAtxHeading(trimmed))
            {
                continue;
            }

            foreach (Match match in Pattern().Matches(text))
            {
                var tag = match.Groups[1].Value;
                if (tag.Length > 0)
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

    private static bool IsAtxHeading(string trimmed)
    {
        var i = 0;
        while (i < trimmed.Length && trimmed[i] == '#')
        {
            i++;
        }

        return i is >= 1 and <= 6 && i < trimmed.Length && trimmed[i] == ' ';
    }
}
