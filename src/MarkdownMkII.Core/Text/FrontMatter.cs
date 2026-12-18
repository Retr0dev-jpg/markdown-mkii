using System.Text;
using System.Text.RegularExpressions;

namespace MarkdownMkII.Core.Text;

public static partial class FrontMatter
{
    /// <summary>
    /// Reads top-level <c>key: value</c> entries. Indented lines, block lists and block scalars belong to
    /// the preceding key instead of being read as keys of their own; block lists become a flow list.
    /// </summary>
    public static bool TryParse(string? raw, out IReadOnlyDictionary<string, string> fields)
    {
        var map = new FieldMap();
        fields = map;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        foreach (var entry in Entries(raw))
        {
            if (entry.Key is null)
            {
                continue;
            }

            map[entry.Key] = EntryValue(entry, out var scalar);
            if (scalar)
            {
                map.Scalars.Add(entry.Key);
            }
            else
            {
                map.Scalars.Remove(entry.Key);
            }
        }

        return map.Count > 0;
    }

    /// <summary>Parsed fields that remember which values were quoted or block scalars, so lists do not split them.</summary>
    private sealed class FieldMap() : Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        public HashSet<string> Scalars { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Sets one key and leaves every other line of the front matter untouched.</summary>
    public static string Upsert(string markdown, string key, string value)
        => UpsertFormatted(markdown, key, FormatValue(value ?? string.Empty));

    /// <summary>Like <see cref="Upsert"/>, with a value already written as YAML.</summary>
    private static string UpsertFormatted(string markdown, string key, string formatted)
    {
        markdown ??= string.Empty;
        key = (key ?? string.Empty).Trim();
        if (key.Length == 0)
        {
            return markdown;
        }

        if (!TryLocate(markdown, out var start, out var end, out _))
        {
            return "---\n" + FormatKey(key) + ": " + formatted + "\n---\n" + markdown;
        }

        var entries = Entries(markdown[start..end]);
        var index = entries.FindIndex(entry => KeyEquals(entry.Key, key));
        if (index >= 0)
        {
            var existing = entries[index];
            // Keep the key exactly as written, quotes included.
            var keyText = existing.Lines[0][..KeyColon(existing.Lines[0])];
            entries[index] = existing with { Lines = [keyText + ": " + formatted] };
        }
        else
        {
            var insertAt = entries.Count;
            while (insertAt > 0 && entries[insertAt - 1].Key is null && entries[insertAt - 1].Lines.All(string.IsNullOrWhiteSpace))
            {
                insertAt--;
            }

            entries.Insert(insertAt, new Entry(key, [FormatKey(key) + ": " + formatted]));
        }

        return Replace(markdown, start, end, entries);
    }

    public static bool TrySplit(string markdown, out Dictionary<string, string> fields, out string body)
    {
        fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        body = markdown ?? string.Empty;
        if (markdown is null || !TryLocate(markdown, out var start, out var end, out var bodyStart))
        {
            return false;
        }

        body = markdown[bodyStart..].TrimStart('\r', '\n');
        TryParse(markdown[start..end], out var parsed);
        fields = (FieldMap)parsed;
        return true;
    }

    /// <summary>
    /// Finds the front matter: <paramref name="contentStart"/>..<paramref name="contentEnd"/> is the YAML
    /// between the delimiters and <paramref name="bodyStart"/> follows the closing delimiter line.
    /// </summary>
    internal static bool TryLocate(string markdown, out int contentStart, out int contentEnd, out int bodyStart)
    {
        contentStart = contentEnd = bodyStart = 0;
        var lines = new LineMap(markdown ?? string.Empty);
        if (lines.LineText(0).TrimEnd() != "---")
        {
            return false;
        }

        for (var line = 1; line < lines.LineCount; line++)
        {
            if (lines.LineText(line).TrimEnd() is not ("---" or "..."))
            {
                continue;
            }

            contentStart = lines.OffsetOfLine(1);
            contentEnd = lines.OffsetOfLine(line);
            bodyStart = lines.OffsetOfLine(line + 1);
            return true;
        }

        return false;
    }

    private sealed record Entry(string? Key, List<string> Lines);

    private static List<Entry> Entries(string content)
    {
        var result = new List<Entry>();
        var lines = content.Replace("\r\n", "\n").Split('\n').ToList();
        if (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        Entry? current = null;
        var pending = new List<string>();
        foreach (var line in lines)
        {
            if (TopLevelKey(line) is { } key)
            {
                if (pending.Count > 0) result.Add(new Entry(null, [.. pending]));
                pending.Clear();
                current = new Entry(key, [line]);
                result.Add(current);
            }
            else if (line.Trim().Length == 0 || line.StartsWith('#'))
            {
                pending.Add(line);
            }
            else if (current is not null && (char.IsWhiteSpace(line[0]) || line.StartsWith("- ", StringComparison.Ordinal) || line == "-"))
            {
                current.Lines.AddRange(pending);
                pending.Clear();
                current.Lines.Add(line);
            }
            else
            {
                pending.Add(line);
            }
        }

        if (pending.Count > 0) result.Add(new Entry(null, [.. pending]));
        return result;
    }

    private static string? TopLevelKey(string line)
    {
        var colon = KeyColon(line);
        if (colon < 0)
        {
            return null;
        }

        var key = Unquote(line[..colon].Trim());
        return key.Length == 0 ? null : key;
    }

    private static int KeyColon(string line)
    {
        if (line.Length == 0 || char.IsWhiteSpace(line[0]) || line[0] is '#' or '-' or '[' or '{')
        {
            return -1;
        }

        var from = 1;
        if (line[0] is '"' or '\'')
        {
            from = ClosingQuote(line, 0) + 1;
            if (from == 0)
            {
                return -1;
            }
        }

        for (var i = from; i < line.Length; i++)
        {
            if (line[i] == ':' && (i + 1 == line.Length || line[i + 1] is ' ' or '\t'))
            {
                return i;
            }
        }

        return -1;
    }

    private static string EntryValue(Entry entry, out bool scalar)
    {
        var first = entry.Lines[0];
        var value = first[(KeyColon(first) + 1)..].Trim();
        var rest = entry.Lines.Skip(1).ToList();
        scalar = true;
        if (value.Length > 0 && value[0] is '|' or '>')
        {
            // Every indented line of a block scalar is content, even one starting with '#'.
            var parts = rest.Where(line => !line.StartsWith('#')).Select(line => line.Trim());
            return value[0] == '|' ? string.Join("\n", parts).Trim('\n') : string.Join(" ", parts.Where(p => p.Length > 0));
        }

        if (value.Length > 0 && value[0] is '"' or '\'' && ClosingQuote(value, 0) < 0)
        {
            return Unquote(StripComment(string.Join(" ", new[] { value }.Concat(rest.Select(line => line.Trim())).Where(p => p.Length > 0))));
        }

        value = StripComment(value);
        // A block list item's value starts after its "- ", where a quote opens a scalar.
        var lines = rest.Where(line => !line.TrimStart().StartsWith('#')).Select(line => line.Trim())
            .Select(line => line.StartsWith("- ", StringComparison.Ordinal) ? "- " + StripComment(line[2..].TrimStart()) : StripComment(line))
            .ToList();
        var items = lines.Where(line => line.StartsWith("- ", StringComparison.Ordinal)).ToList();
        if (value.Length == 0 && items.Count > 0)
        {
            scalar = false;
            return "[" + string.Join(", ", items.Select(line => FormatListItem(Unquote(line[2..].Trim())))) + "]";
        }

        if (value.Length > 0 && lines.Count > 0)
        {
            value = string.Join(" ", new[] { value }.Concat(lines).Where(p => p.Length > 0));
        }

        scalar = value.Length >= 2 && value[0] is '"' or '\'' && value[^1] == value[0];
        return Unquote(value);
    }

    /// <summary>Drops a trailing comment: a '#' that starts the value or follows whitespace, outside quotes.</summary>
    private static string StripComment(string value)
    {
        var flow = value.Length > 0 && value[0] is '[' or '{';
        var itemStart = true;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (c is '"' or '\'' && itemStart)
            {
                var end = ClosingQuote(value, i);
                if (end < 0)
                {
                    return value;
                }

                i = end;
                itemStart = false;
                continue;
            }

            if (c == '#' && (i == 0 || value[i - 1] is ' ' or '\t'))
            {
                return value[..i].TrimEnd();
            }

            // Quotes open a scalar only at the start of the value or of a flow list item.
            if (c is not (' ' or '\t'))
            {
                itemStart = flow && c is '[' or '{' or ',';
            }
        }

        return value;
    }

    private static int ClosingQuote(string value, int start)
    {
        var quote = value[start];
        for (var i = start + 1; i < value.Length; i++)
        {
            if (quote == '"' && value[i] == '\\')
            {
                i++;
            }
            else if (value[i] == quote)
            {
                if (quote == '\'' && i + 1 < value.Length && value[i + 1] == '\'')
                {
                    i++;
                    continue;
                }

                return i;
            }
        }

        return -1;
    }

    /// <summary>Quotes a key that would otherwise read back as a comment, a list item or another key.</summary>
    private static string FormatKey(string key)
        => NeedsQuotes(key) || TopLevelKey(key + ": x") != key ? Quote(key) : key;

    /// <summary>Front matter with no keys left stays while it still holds comments.</summary>
    private static bool KeepsFrontMatter(List<Entry> entries)
        => entries.Any(entry => entry.Key is not null || entry.Lines.Any(line => line.Trim().Length > 0));

    private static bool KeyEquals(string? a, string b) => a is not null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private static string Replace(string markdown, int start, int end, List<Entry> entries)
    {
        var newline = markdown.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var builder = new StringBuilder();
        foreach (var line in entries.SelectMany(entry => entry.Lines))
        {
            builder.Append(line).Append(newline);
        }

        return markdown[..start] + builder + markdown[end..];
    }

    /// <summary>
    /// Quotes a scalar only when plain YAML would read it as something else; a typed flow list such as
    /// <c>[a, b]</c> stays a list, while <c>[WIP] Plan</c> or <c>[[Note]]</c> become strings.
    /// </summary>
    internal static string FormatValue(string value)
    {
        value ??= string.Empty;
        if (value.Length == 0 || IsFlowList(value))
        {
            return value;
        }

        return NeedsQuotes(value) ? Quote(value) : value;
    }

    private static bool NeedsQuotes(string value)
        => value != value.Trim() || value.Contains(": ", StringComparison.Ordinal) || value.EndsWith(':') ||
           value.Contains(" #", StringComparison.Ordinal) || value.Contains('\n') || value.Contains('\r') ||
           value[0] is '#' or '&' or '*' or '!' or '|' or '>' or '\'' or '"' or '%' or '@' or '`' or '{' or '[' or ',' ||
           value == "-" || value.StartsWith("- ", StringComparison.Ordinal) || value.StartsWith("? ", StringComparison.Ordinal);

    private static string Quote(string value)
        => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n") + "\"";

    /// <summary>
    /// A single flow list whose items hold no brackets or braces outside quotes. As in YAML, a quote opens only at the
    /// start of an item, so an apostrophe inside a plain item is text.
    /// </summary>
    private static bool IsFlowList(string value)
    {
        if (value.Length < 2 || value[0] != '[' || value[^1] != ']')
        {
            return false;
        }

        var itemStart = true;
        for (var i = 1; i < value.Length - 1; i++)
        {
            var c = value[i];
            if (c is '"' or '\'' && itemStart)
            {
                i = ClosingQuote(value, i);
                if (i < 0)
                {
                    return false;
                }

                itemStart = false;
            }
            else if (c is '[' or ']' or '{' or '}')
            {
                return false;
            }
            else if (c is not (' ' or '\t'))
            {
                itemStart = c == ',';
            }
        }

        return true;
    }

    // YAML reads these as numbers, for example 12345678, 1234e567 or 0.5.
    [GeneratedRegex(@"^[-+]?(\d+\.?\d*|\.\d+)([eE][-+]?\d+)?$")]
    private static partial Regex Numeric();

    private static string FormatListItem(string item)
        => item.IndexOfAny([',', ';', '|', '[', ']', '{', '}', '"', '\'', '#']) >= 0 || item.Contains(": ", StringComparison.Ordinal) || item != item.Trim()
            ? "\"" + item.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""
            : item;

    private static string FormatList(IEnumerable<string> items) => "[" + string.Join(", ", items.Select(FormatListItem)) + "]";

    /// <summary>Splits a flow list on commas, semicolons or pipes outside quotes; a quote opens only at the start of an item.</summary>
    private static IEnumerable<string> SplitList(string raw)
    {
        raw = raw.Trim();
        if (raw.StartsWith('[') && raw.EndsWith(']'))
        {
            raw = raw[1..^1];
        }

        var builder = new StringBuilder();
        var itemStart = true;
        for (var i = 0; i < raw.Length; i++)
        {
            var c = raw[i];
            if (c is '"' or '\'' && itemStart)
            {
                // An unclosed quote takes in the rest of the list.
                var end = ClosingQuote(raw, i) is >= 0 and var closing ? closing : raw.Length - 1;
                builder.Append(raw, i, end - i + 1);
                i = end;
                itemStart = false;
            }
            else if (c is ',' or ';' or '|')
            {
                yield return builder.ToString();
                builder.Clear();
                itemStart = true;
            }
            else
            {
                builder.Append(c);
                itemStart &= c is ' ' or '\t';
            }
        }

        yield return builder.ToString();
    }

    public static IReadOnlyList<string> List(IReadOnlyDictionary<string, string>? fields, params string[] keys)
    {
        if (fields is null || keys is null || keys.Length == 0)
        {
            return [];
        }

        foreach (var key in keys)
        {
            if (string.IsNullOrWhiteSpace(key) || !fields.TryGetValue(key, out var raw))
            {
                continue;
            }

            raw = (raw ?? string.Empty).Trim();
            if (fields is FieldMap map && map.Scalars.Contains(key))
            {
                if (raw.Length > 0)
                {
                    return [raw];
                }

                continue;
            }

            if (raw.Trim('[', ']').Trim().Length == 0)
            {
                continue;
            }

            var items = SplitList(raw)
                .Select(item => Unquote(item.Trim()))
                .Where(item => item.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (items.Count > 0)
            {
                return items;
            }
        }

        return [];
    }

    public static IReadOnlyList<string> Aliases(IReadOnlyDictionary<string, string> fields)
        => List(fields, "aliases", "alias");

    public static string? Id(IReadOnlyDictionary<string, string>? fields)
    {
        if (fields is null)
        {
            return null;
        }

        if (!fields.TryGetValue("id", out var raw) && !fields.TryGetValue("uid", out raw))
        {
            return null;
        }

        raw = Unquote(raw ?? string.Empty).Trim();
        return raw.Length == 0 ? null : raw;
    }

    public static string EnsureId(string markdown, string? id = null)
    {
        markdown ??= string.Empty;
        if (TrySplit(markdown, out var fields, out _) && Id(fields) is not null)
        {
            return markdown;
        }

        var value = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString("N")[..8] : id.Trim();
        return UpsertFormatted(markdown, "id", Numeric().IsMatch(value) ? Quote(value) : FormatValue(value));
    }

    public static string StampUpdated(string markdown, DateTimeOffset now)
    {
        var stamp = now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        if (TrySplit(markdown, out var fields, out _) &&
            fields.TryGetValue("updated", out var current) &&
            string.Equals(current, stamp, StringComparison.Ordinal))
        {
            return markdown;
        }

        return Upsert(markdown, "updated", stamp);
    }

    public static string EnsureCreated(string markdown, DateTimeOffset? now = null)
    {
        markdown ??= string.Empty;
        if (!TrySplit(markdown, out var fields, out _) || fields.ContainsKey("created"))
        {
            return markdown;
        }

        var stamp = (now ?? DateTimeOffset.Now).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return Upsert(markdown, "created", stamp);
    }

    public static string EnsureDate(string markdown, DateTime? now = null, string? stem = null)
    {
        markdown ??= string.Empty;
        var stamp = DailyDate(stem, now ?? DateTime.Now);
        if (TrySplit(markdown, out var fields, out _) &&
            fields.TryGetValue("date", out var current) &&
            !string.IsNullOrWhiteSpace(current))
        {
            return markdown;
        }

        return Upsert(markdown, "date", stamp);
    }

    private static string DailyDate(string? stem, DateTime now)
    {
        if (stem is not null &&
            DateTime.TryParseExact(
                stem,
                "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None,
                out var parsed))
        {
            return parsed.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        }

        return now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    }

    public static string EnsureStatus(string markdown, string? status = "draft")
    {
        markdown ??= string.Empty;
        status = (status ?? "draft").Trim();
        if (status.Length == 0)
        {
            status = "draft";
        }

        if (TrySplit(markdown, out var fields, out _) &&
            fields.TryGetValue("status", out var current) &&
            !string.IsNullOrWhiteSpace(current))
        {
            return markdown;
        }

        return Upsert(markdown, "status", status);
    }

    public static string EnsureAuthor(string markdown, string? author = null)
    {
        markdown ??= string.Empty;
        if (TrySplit(markdown, out var fields, out _) &&
            fields.TryGetValue("author", out var current) &&
            !string.IsNullOrWhiteSpace(current))
        {
            return markdown;
        }

        author = (author ?? string.Empty).Trim();
        if (author.Length == 0)
        {
            author = Environment.UserName;
        }

        if (string.IsNullOrWhiteSpace(author))
        {
            return markdown;
        }

        return Upsert(markdown, "author", author.Trim());
    }

    public static string EnsureCssclass(string markdown, string cssclass)
        => EnsureListItem(markdown, cssclass, "cssclass", "cssclasses");

    public static string EnsureLang(string markdown, string? lang = "it")
    {
        markdown ??= string.Empty;
        lang = (lang ?? "it").Trim();
        if (lang.Length == 0)
        {
            lang = "it";
        }

        if (TrySplit(markdown, out var fields, out _) &&
            fields.TryGetValue("lang", out var current) &&
            !string.IsNullOrWhiteSpace(current))
        {
            return markdown;
        }

        return Upsert(markdown, "lang", lang);
    }

    public static string EnsureType(string markdown, string? type = "note")
    {
        markdown ??= string.Empty;
        type = (type ?? "note").Trim();
        if (type.Length == 0)
        {
            type = "note";
        }

        if (TrySplit(markdown, out var fields, out _) &&
            fields.TryGetValue("type", out var current) &&
            !string.IsNullOrWhiteSpace(current))
        {
            return markdown;
        }

        return Upsert(markdown, "type", type);
    }

    public static string StripEmptyKeys(string markdown)
    {
        markdown ??= string.Empty;
        if (!TryLocate(markdown, out var start, out var end, out var bodyStart))
        {
            return markdown;
        }

        var entries = Entries(markdown[start..end]);
        var removed = entries.RemoveAll(entry => entry.Key is not null && entry.Lines.Count == 1 && EntryValue(entry, out _).Trim().Length == 0);
        if (removed == 0)
        {
            return markdown;
        }

        return KeepsFrontMatter(entries)
            ? Replace(markdown, start, end, entries)
            : markdown[bodyStart..].TrimStart('\r', '\n');
    }

    /// <summary>Sorts keys; comment lines travel with the key that follows them.</summary>
    public static string SortKeys(string markdown)
    {
        markdown ??= string.Empty;
        if (!TryLocate(markdown, out var start, out var end, out _))
        {
            return markdown;
        }

        var groups = new List<(string Key, List<string> Lines)>();
        var pending = new List<string>();
        foreach (var entry in Entries(markdown[start..end]))
        {
            if (entry.Key is null)
            {
                pending.AddRange(entry.Lines);
                continue;
            }

            groups.Add((entry.Key, [.. pending, .. entry.Lines]));
            pending.Clear();
        }

        if (groups.Count == 0)
        {
            return markdown;
        }

        var ordered = groups.OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => new Entry(group.Key, group.Lines)).ToList();
        if (pending.Count > 0) ordered.Add(new Entry(null, pending));
        return Replace(markdown, start, end, ordered);
    }

    public static string EnsureAlias(string markdown, string alias)
        => EnsureListItem(markdown, alias, "aliases", "alias");

    /// <summary>
    /// Adds <paramref name="item"/> to the list under whichever of <paramref name="keys"/> the note already uses,
    /// or under the first key when it uses none.
    /// </summary>
    private static string EnsureListItem(string markdown, string item, params string[] keys)
    {
        markdown ??= string.Empty;
        item = (item ?? string.Empty).Trim();
        if (item.Length == 0)
        {
            return markdown;
        }

        TrySplit(markdown, out var fields, out _);
        var key = keys.FirstOrDefault(name => List(fields, name).Count > 0) ?? keys.FirstOrDefault(fields.ContainsKey) ?? keys[0];
        var values = List(fields, key).ToList();
        if (values.Any(value => string.Equals(value, item, StringComparison.OrdinalIgnoreCase)))
        {
            return markdown;
        }

        values.Add(item);
        return UpsertFormatted(markdown, key, FormatList(values));
    }

    public static string RemoveKey(string markdown, string key)
    {
        markdown ??= string.Empty;
        key = (key ?? string.Empty).Trim();
        if (key.Length == 0 || !TryLocate(markdown, out var start, out var end, out var bodyStart))
        {
            return markdown;
        }

        var entries = Entries(markdown[start..end]);
        if (entries.RemoveAll(entry => KeyEquals(entry.Key, key)) == 0)
        {
            return markdown;
        }

        return KeepsFrontMatter(entries)
            ? Replace(markdown, start, end, entries)
            : markdown[bodyStart..].TrimStart('\r', '\n');
    }

    public static string RenameKey(string markdown, string oldKey, string newKey)
    {
        markdown ??= string.Empty;
        oldKey = (oldKey ?? string.Empty).Trim();
        newKey = (newKey ?? string.Empty).Trim();
        if (oldKey.Length == 0 ||
            newKey.Length == 0 ||
            string.Equals(oldKey, newKey, StringComparison.Ordinal) ||
            !TryLocate(markdown, out var start, out var end, out _))
        {
            return markdown;
        }

        var entries = Entries(markdown[start..end]);
        var index = entries.FindIndex(entry => KeyEquals(entry.Key, oldKey));
        if (index < 0 || entries.Where((_, i) => i != index).Any(entry => KeyEquals(entry.Key, newKey)))
        {
            return markdown;
        }

        var lines = entries[index].Lines.ToList();
        lines[0] = FormatKey(newKey) + lines[0][KeyColon(lines[0])..];
        entries[index] = new Entry(newKey, lines);
        return Replace(markdown, start, end, entries);
    }

    public static string EnsureDescription(string markdown, int maxLength = 160)
    {
        markdown ??= string.Empty;
        maxLength = Math.Clamp(maxLength, 16, 400);
        if (TrySplit(markdown, out var fields, out _) &&
            fields.TryGetValue("description", out var current) &&
            !string.IsNullOrWhiteSpace(current))
        {
            return markdown;
        }

        var body = TrySplit(markdown, out _, out var splitBody) ? splitBody : markdown;
        var description = FirstParagraph(body, maxLength);
        return string.IsNullOrWhiteSpace(description) ? markdown : Upsert(markdown, "description", description);
    }

    private static string? FirstParagraph(string markdown, int maxLength)
    {
        var map = new LineMap(markdown);
        var fenceState = new MarkdownFence();
        for (var i = 0; i < map.LineCount; i++)
        {
            var raw = map.LineText(i);
            var trimmed = raw.Trim();
            if (fenceState.Advance(raw))
            {
                continue;
            }

            if (fenceState.IsOpen || trimmed.Length == 0 || trimmed is "---" or "***" or "___")
            {
                continue;
            }

            if (trimmed[0] is '#' or '>' or '|' || trimmed.StartsWith("- ", StringComparison.Ordinal) ||
                trimmed.StartsWith("* ", StringComparison.Ordinal) || trimmed.StartsWith("+ ", StringComparison.Ordinal))
            {
                continue;
            }

            var collapsed = string.Join(' ', trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (collapsed.Length == 0)
            {
                continue;
            }

            if (collapsed.Length <= maxLength)
            {
                return collapsed;
            }

            // Never cut an emoji or another surrogate pair in half.
            var cut = char.IsHighSurrogate(collapsed[maxLength - 1]) ? maxLength - 1 : maxLength;
            return collapsed[..cut].TrimEnd();
        }

        return null;
    }

    public static string Strip(string markdown)
    {
        markdown ??= string.Empty;
        return TrySplit(markdown, out _, out var body) ? body : markdown;
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
        {
            var inner = value[1..^1];
            var builder = new StringBuilder(inner.Length);
            for (var i = 0; i < inner.Length; i++)
            {
                if (inner[i] == '\\' && i + 1 < inner.Length)
                {
                    var next = inner[++i];
                    builder.Append(next switch { 'n' => '\n', 't' => '\t', _ => next });
                }
                else builder.Append(inner[i]);
            }

            return builder.ToString();
        }

        if (value.Length >= 2 && value[0] == '\'' && value[^1] == '\'')
        {
            return value[1..^1].Replace("''", "'");
        }

        return value;
    }
}
