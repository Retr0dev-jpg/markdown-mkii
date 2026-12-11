using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MarkdownMkII.Storage;
public static partial class ExportMetadata
{
    public static string Apply(string markdown, NoteSummary note)
    {
        // Patch only owned top-level fields. Preserve comments, unknown mappings and multiline YAML verbatim.
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["title"] = Quote(note.Title),
            ["tags"] = "[" + string.Join(", ", note.Tags.Select(Quote)) + "]",
            ["category"] = Quote(note.Category ?? ""),
            ["mkii_favorite"] = note.Favorite ? "true" : "false",
            ["mkii_color"] = note.Color.ToString()
        };
        var match = Header().Match(markdown);
        var yaml = match.Success ? match.Groups[1].Value : "";
        var kept = new List<string>();
        var skipping = false;
        foreach (var line in yaml.Replace("\r\n", "\n").Split('\n'))
        {
            var field = Field().Match(line);
            if (field.Success)
                skipping = fields.ContainsKey(field.Groups[1].Value.Trim('"', '\''));
            // Block sequence items may sit at their key's indent ("tags:\n- a"); they still belong to that key.
            else if (line.Length > 0 && !char.IsWhiteSpace(line[0]) && !line.StartsWith('#') && !line.StartsWith("- ", StringComparison.Ordinal) && line != "-")
                skipping = false;
            if (!skipping || line.TrimStart().StartsWith('#'))
                kept.Add(line);
        }

        var preserved = string.Join('\n', kept).TrimEnd('\n');
        var header = (preserved.Length > 0 ? preserved + "\n" : "") + string.Join('\n', fields.Select(p => p.Key + ": " + p.Value));
        return "---\n" + header + "\n---\n" + (match.Success ? markdown[match.Length..] : markdown);
    }

    // A YAML double-quoted scalar that stays readable: only characters YAML parsers would alter are escaped.
    private static string Quote(string value)
    {
        var builder = new StringBuilder(value.Length + 2).Append('"');
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c is '"' or '\\')
                builder.Append('\\').Append(c);
            else if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                builder.Append(c).Append(value[++i]);
            else if (char.IsSurrogate(c))
                builder.Append("\\uFFFD");
            else if (c < ' ' || c is >= '\u007f' and <= '\u009f' or '\u2028' or '\u2029' or '\uFEFF')
                builder.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            else
                builder.Append(c);
        }

        return builder.Append('"').ToString();
    }

    // The delimiters Core's FrontMatter accepts: "---" on the first line, closed by "---" or "...", trailing spaces allowed.
    [GeneratedRegex(@"\A(?:\uFEFF)?---[^\S\r\n]*\r?\n(.*?)^(?:---|\.\.\.)[^\S\r\n]*(?:\r?\n|$)", RegexOptions.Singleline | RegexOptions.Multiline)]
    internal static partial Regex Header();
    [GeneratedRegex("^([A-Za-z_][A-Za-z0-9_-]*|\"[^\"]+\"|'[^']+'):[ \\t]*(.*)$")]
    private static partial Regex Field();
}
