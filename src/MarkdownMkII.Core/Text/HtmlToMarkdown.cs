using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MarkdownMkII.Core.Text;

/// <summary>
/// Converts clipboard HTML to Markdown in one pass over the tags. Text is escaped, so whatever a page shows
/// literally, escaped markup included, stays text in the note.
/// </summary>
public static class HtmlToMarkdown
{
    public static bool LooksLikeMarkdown(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return text.Contains("**", StringComparison.Ordinal) ||
               text.Contains("](", StringComparison.Ordinal) ||
               text.Contains("```", StringComparison.Ordinal) ||
               text.Contains("[[", StringComparison.Ordinal) ||
               text.Contains("![", StringComparison.Ordinal) ||
               Regex.IsMatch(text, @"(?m)^#{1,6} ", RegexOptions.CultureInvariant);
    }

    public static string Convert(string html)
    {
        html ??= string.Empty;
        // Table cells arrive as bare fragments, whose leading text ExtractFragment would drop.
        if (html.StartsWith("Version:", StringComparison.OrdinalIgnoreCase) ||
            html.Contains("<!--StartFragment", StringComparison.OrdinalIgnoreCase))
        {
            html = ExtractFragment(html);
        }

        return string.IsNullOrWhiteSpace(html) ? string.Empty : new Converter(html).Run();
    }

    public static string ExtractFragment(string html)
    {
        html ??= string.Empty;
        const string startMarker = "<!--StartFragment-->";
        const string endMarker = "<!--EndFragment-->";
        var markerStart = html.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
        var markerEnd = html.IndexOf(endMarker, StringComparison.OrdinalIgnoreCase);
        if (markerStart >= 0 && markerEnd >= markerStart + startMarker.Length)
        {
            return html[(markerStart + startMarker.Length)..markerEnd];
        }

        // CF_HTML offsets count UTF-8 bytes, not UTF-16 string positions.
        var bytes = Encoding.UTF8.GetBytes(html);
        var start = ReadOffset(html, "StartFragment:");
        var end = ReadOffset(html, "EndFragment:");
        if (start >= 0 && end > start && end <= bytes.Length)
        {
            return Encoding.UTF8.GetString(bytes, start, end - start);
        }

        var htmlStart = ReadOffset(html, "StartHTML:");
        var htmlEnd = ReadOffset(html, "EndHTML:");
        if (htmlStart >= 0 && htmlEnd > htmlStart && htmlEnd <= bytes.Length)
        {
            return Encoding.UTF8.GetString(bytes, htmlStart, htmlEnd - htmlStart);
        }

        var firstTag = html.IndexOf('<');
        return firstTag >= 0 ? html[firstTag..] : html;
    }

    private static int ReadOffset(string html, string marker)
    {
        var index = html.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0)
        {
            return -1;
        }

        index += marker.Length;
        var end = index;
        while (end < html.Length && char.IsDigit(html[end]))
        {
            end++;
        }

        return end > index && int.TryParse(html.AsSpan(index, end - index), out var offset) ? offset : -1;
    }

    private sealed class Converter(string html)
    {
        // Deeper nesting is ignored, which bounds the work for each closing tag.
        private const int MaxDepth = 512;

        private static readonly HashSet<string> VoidElements = new(StringComparer.OrdinalIgnoreCase)
        {
            "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr"
        };

        private static readonly HashSet<string> SkippedElements = new(StringComparer.OrdinalIgnoreCase)
        {
            "head", "iframe", "math", "noscript", "object", "script", "select", "style", "svg", "template", "textarea", "title"
        };

        private static readonly HashSet<string> RawTextElements = new(StringComparer.OrdinalIgnoreCase)
        {
            "script", "style", "textarea", "title"
        };

        private static readonly HashSet<string> BlockElements = new(StringComparer.OrdinalIgnoreCase)
        {
            "address", "article", "aside", "caption", "center", "dd", "details", "dialog", "div", "dl", "dt", "fieldset",
            "figcaption", "figure", "footer", "form", "header", "hgroup", "legend", "main", "nav", "section", "summary",
            "table", "tbody", "tfoot", "thead", "tr"
        };

        private readonly StringBuilder output = new(html.Length / 2 + 16);
        private readonly List<Element> open = [];
        private readonly List<Marker> markers = [];
        private readonly List<Marker> closing = [];
        private readonly List<ListLevel> lists = [];
        private StringBuilder? pre;
        private StringBuilder? code;
        private string? pendingItem;
        private string? pendingHeading;
        private int quote;
        private int breakQuote;
        private int heading;
        private int raw;
        private int pendingBreak;
        private bool space;
        private bool linePrefixed;
        private bool lineHasContent;
        private bool atBlockStart = true;

        [Flags]
        private enum Effects
        {
            None = 0,
            Block = 1,
            Paragraph = 2,
            Heading = 4,
            Quote = 8,
            List = 16,
            Item = 32,
            Raw = 64,
            Marker = 128,
            Pre = 256,
            Code = 512
        }

        public string Run()
        {
            var i = 0;
            while (i < html.Length)
            {
                var lt = html.IndexOf('<', i);
                if (lt < 0)
                {
                    Text(html[i..]);
                    break;
                }

                if (lt > i)
                {
                    Text(html[i..lt]);
                }

                i = Tag(lt);
            }

            while (open.Count > 0)
            {
                Pop();
            }

            FlushClosers();
            return output.ToString().TrimEnd().TrimStart('\n');
        }

        private int Tag(int lt)
        {
            var next = lt + 1 < html.Length ? html[lt + 1] : '\0';
            if (next == '!')
            {
                if (string.CompareOrdinal(html, lt, "<!--", 0, 4) == 0)
                {
                    var end = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                    return end < 0 ? html.Length : end + 3;
                }

                return SkipPast(lt);
            }

            if (next == '?')
            {
                return SkipPast(lt);
            }

            var isClose = next == '/';
            var nameStart = lt + (isClose ? 2 : 1);
            var nameEnd = nameStart;
            while (nameEnd < html.Length && (char.IsAsciiLetterOrDigit(html[nameEnd]) || html[nameEnd] is '-' or ':' or '_'))
            {
                nameEnd++;
            }

            if (nameEnd == nameStart || !char.IsAsciiLetter(html[nameStart]))
            {
                Text("<");
                return lt + 1;
            }

            var name = html[nameStart..nameEnd].ToLowerInvariant();
            var (after, attributes, selfClosing) = ReadAttributes(nameEnd);
            if (isClose)
            {
                Close(name);
                return after;
            }

            return Open(name, attributes, selfClosing, lt, after);
        }

        private (int End, Dictionary<string, string>? Attributes, bool SelfClosing) ReadAttributes(int i)
        {
            Dictionary<string, string>? attributes = null;
            while (i < html.Length)
            {
                var c = html[i];
                if (c == '>')
                {
                    return (i + 1, attributes, false);
                }

                if (c == '/' && i + 1 < html.Length && html[i + 1] == '>')
                {
                    return (i + 2, attributes, true);
                }

                if (char.IsWhiteSpace(c) || c == '/')
                {
                    i++;
                    continue;
                }

                var nameStart = i;
                while (i < html.Length && !char.IsWhiteSpace(html[i]) && html[i] is not ('=' or '>' or '/'))
                {
                    i++;
                }

                var name = html[nameStart..i];
                while (i < html.Length && char.IsWhiteSpace(html[i]))
                {
                    i++;
                }

                var value = string.Empty;
                if (i < html.Length && html[i] == '=')
                {
                    i++;
                    while (i < html.Length && char.IsWhiteSpace(html[i]))
                    {
                        i++;
                    }

                    if (i < html.Length && html[i] is '"' or '\'')
                    {
                        var close = html.IndexOf(html[i], i + 1);
                        close = close < 0 ? html.Length : close;
                        value = html[(i + 1)..close];
                        i = Math.Min(close + 1, html.Length);
                    }
                    else
                    {
                        var valueStart = i;
                        while (i < html.Length && !char.IsWhiteSpace(html[i]) && html[i] != '>')
                        {
                            i++;
                        }

                        value = html[valueStart..i];
                    }
                }

                (attributes ??= new(StringComparer.OrdinalIgnoreCase)).TryAdd(name, WebUtility.HtmlDecode(value));
            }

            return (html.Length, attributes, false);
        }

        private int Open(string name, Dictionary<string, string>? attributes, bool selfClosing, int tagStart, int after)
        {
            if (SkippedElements.Contains(name))
            {
                return selfClosing ? after : SkipElement(name, after);
            }

            if (pre is not null || code is not null)
            {
                // Inside code, tags only color the text.
                if (name == "br")
                {
                    if (pre is not null)
                    {
                        pre.Append('\n');
                    }
                    else
                    {
                        code!.Append(' ');
                    }
                }

                return after;
            }

            switch (name)
            {
                case "br":
                    if (heading > 0)
                    {
                        space = true;
                    }
                    else
                    {
                        LineBreak();
                    }

                    return after;
                case "hr":
                    RequestBreak(2);
                    BlockLines(["---"]);
                    RequestBreak(2);
                    return after;
                case "img":
                    if (raw == 0)
                    {
                        Image(attributes);
                    }

                    return after;
                case "td" or "th":
                    space = true;
                    break;
                case "table" when raw == 0 && !selfClosing && TryTable(tagStart, after, out var tableEnd):
                    return tableEnd;
            }

            if (VoidElements.Contains(name) || selfClosing || open.Count >= MaxDepth)
            {
                return after;
            }

            var effects = Effects.None;
            Marker? marker = null;
            switch (name)
            {
                case "pre" when raw == 0:
                    pre = new StringBuilder();
                    open.Add(new Element(name, Effects.Pre, null));
                    return after;
                case "code" when raw == 0:
                    code = new StringBuilder();
                    open.Add(new Element(name, Effects.Code, null));
                    return after;
                case "p":
                    RequestBreak(2);
                    effects |= Effects.Paragraph;
                    break;
                case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                    RequestBreak(2);
                    pendingHeading = new string('#', name[1] - '0') + " ";
                    heading++;
                    effects |= Effects.Heading;
                    break;
                case "blockquote":
                    RequestBreak(2);
                    quote++;
                    effects |= Effects.Quote;
                    break;
                case "ul" or "ol":
                    RequestBreak(lists.Count == 0 ? 2 : 1);
                    var start = attributes?.GetValueOrDefault("start");
                    lists.Add(new ListLevel(name == "ol", int.TryParse(start, NumberStyles.None, CultureInfo.InvariantCulture, out var first) ? first : 1));
                    effects |= Effects.List;
                    break;
                case "li":
                    RequestBreak(1);
                    if (lists.Count > 0)
                    {
                        var level = lists[^1];
                        level.Indent = 0;
                        pendingItem = level.Ordered ? level.Next++.ToString(CultureInfo.InvariantCulture) + ". " : "- ";
                    }
                    else
                    {
                        pendingItem = "- ";
                    }

                    effects |= Effects.Item;
                    break;
                case "b" or "strong" when !IsNormalWeight(attributes):
                    marker = OpenMarker(MarkerKind.Bold, "**", "**");
                    break;
                case "i" or "em":
                    marker = OpenMarker(MarkerKind.Italic, "*", "*");
                    break;
                case "a" when SafeUrl(attributes?.GetValueOrDefault("href")) is { } url:
                    marker = OpenMarker(MarkerKind.Link, "[", "](" + url + ")");
                    break;
                default:
                    if (BlockElements.Contains(name))
                    {
                        RequestBreak(1);
                        effects |= Effects.Block;
                    }

                    break;
            }

            if (IsPreformatted(attributes))
            {
                raw++;
                effects |= Effects.Raw;
            }

            if (marker is not null)
            {
                effects |= Effects.Marker;
            }

            // Elements without an effect are kept too, so their closing tag does not close an outer element.
            open.Add(new Element(name, effects, marker));
            return after;
        }

        private void Close(string name)
        {
            for (var i = open.Count - 1; i >= 0; i--)
            {
                if (open[i].Name != name)
                {
                    continue;
                }

                while (open.Count > i)
                {
                    Pop();
                }

                return;
            }
        }

        private void Pop()
        {
            var element = open[^1];
            open.RemoveAt(open.Count - 1);
            var effects = element.Effects;
            if (effects.HasFlag(Effects.Marker))
            {
                CloseMarker(element.Marker!);
            }

            if (effects.HasFlag(Effects.Raw))
            {
                raw--;
            }

            if (effects.HasFlag(Effects.Code))
            {
                FlushCode();
            }

            if (effects.HasFlag(Effects.Pre))
            {
                FlushPre();
            }

            if (effects.HasFlag(Effects.Item))
            {
                var started = pendingItem is null && (lists.Count == 0 || lists[^1].Indent > 0);
                pendingItem = null;
                RequestBreak(1);
                if (started)
                {
                    // Paragraph breaks inside an item must not make the list loose.
                    pendingBreak = 1;
                }
            }

            if (effects.HasFlag(Effects.List))
            {
                lists.RemoveAt(lists.Count - 1);
                RequestBreak(lists.Count == 0 ? 2 : 1);
            }

            if (effects.HasFlag(Effects.Quote))
            {
                quote--;
                RequestBreak(2);
            }

            if (effects.HasFlag(Effects.Heading))
            {
                heading--;
                pendingHeading = null;
                RequestBreak(2);
            }

            if (effects.HasFlag(Effects.Paragraph))
            {
                RequestBreak(2);
            }

            if (effects.HasFlag(Effects.Block))
            {
                RequestBreak(1);
            }
        }

        private void Text(string chunk)
        {
            var text = WebUtility.HtmlDecode(chunk);
            if (code is not null)
            {
                code.Append(text);
                return;
            }

            if (pre is not null)
            {
                pre.Append(text.Replace(' ', ' '));
                return;
            }

            if (raw > 0)
            {
                RawText(text.Replace(' ', ' '));
                return;
            }

            var start = -1;
            for (var i = 0; i <= text.Length; i++)
            {
                // NBSP counts as a space: as indentation it would turn a line into a code block.
                if (i < text.Length && !char.IsWhiteSpace(text[i]))
                {
                    if (start < 0)
                    {
                        start = i;
                    }

                    continue;
                }

                if (start >= 0)
                {
                    Word(text[start..i]);
                    start = -1;
                }

                if (i < text.Length)
                {
                    space = true;
                }
            }
        }

        private void Word(string word)
        {
            BeginContent();
            var lineStart = atBlockStart;
            atBlockStart = false;
            lineHasContent = true;
            if (lineStart && IsLineStartMarker(word))
            {
                // A whole word such as "#", "-", "+", "1." or "===" at the start of a line would start a block.
                output.Append(word, 0, word.Length - 1).Append('\\').Append(word[^1]);
                return;
            }

            for (var i = 0; i < word.Length; i++)
            {
                var c = word[i];
                var escape = c switch
                {
                    '*' or '`' or '[' or ']' or '<' or '$' => true,
                    '>' or '~' => lineStart && i == 0,
                    '\\' => i + 1 == word.Length || IsAsciiPunctuation(word[i + 1]),
                    '_' => !(i > 0 && char.IsLetterOrDigit(word[i - 1]) && i + 1 < word.Length && char.IsLetterOrDigit(word[i + 1])),
                    '&' => IsEntity(word, i),
                    _ => false
                };
                if (escape)
                {
                    output.Append('\\');
                }

                output.Append(c);
            }
        }

        private void RawText(string text)
        {
            var lines = TextFileCodec.NormalizeNewlines(text).Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                {
                    LineBreak();
                }

                if (lines[i].Length > 0)
                {
                    BeginContent();
                    output.Append(lines[i]);
                    lineHasContent = true;
                    atBlockStart = false;
                }
            }
        }

        private void Image(Dictionary<string, string>? attributes)
        {
            var source = attributes?.GetValueOrDefault("src")?.Trim();
            // Data, file and cid images would bloat the note or point at a temporary copy.
            if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return;
            }

            BeginContent();
            output.Append("![");
            foreach (var c in Collapse(attributes!.GetValueOrDefault("alt") ?? string.Empty))
            {
                if (c is '[' or ']' or '\\')
                {
                    output.Append('\\');
                }

                output.Append(c);
            }

            output.Append("](").Append(FormatUrl(source!)).Append(')');
            lineHasContent = true;
            atBlockStart = false;
        }

        private bool TryTable(int tagStart, int after, out int end)
        {
            end = FindClose("table", after);
            string markdown;
            try
            {
                markdown = MarkdownTables.FromHtml(html[tagStart..end]);
            }
            catch (RegexMatchTimeoutException)
            {
                markdown = string.Empty;
            }

            if (string.IsNullOrWhiteSpace(markdown))
            {
                return false;
            }

            RequestBreak(2);
            BlockLines(markdown.TrimEnd('\n').Split('\n'));
            RequestBreak(2);
            return true;
        }

        private void FlushCode()
        {
            var text = Collapse(code!.ToString());
            code = null;
            if (text.Length == 0)
            {
                return;
            }

            var fence = new string('`', LongestRun(text, '`') + 1);
            var pad = text[0] == '`' || text[^1] == '`' ? " " : string.Empty;
            BeginContent();
            output.Append(fence).Append(pad).Append(text).Append(pad).Append(fence);
            lineHasContent = true;
            atBlockStart = false;
        }

        private void FlushPre()
        {
            var text = TextFileCodec.NormalizeNewlines(pre!.ToString());
            pre = null;
            if (text.StartsWith('\n'))
            {
                text = text[1..];
            }

            text = text.TrimEnd('\n');
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            var fence = new string('`', Math.Max(3, LongestRun(text, '`') + 1));
            RequestBreak(2);
            BlockLines([fence, .. text.Split('\n'), fence]);
            RequestBreak(2);
        }

        private void BlockLines(IReadOnlyList<string> lines)
        {
            for (var i = 0; i < lines.Count; i++)
            {
                if (i > 0)
                {
                    pendingBreak = 1;
                }

                BeginLine();
                output.Append(lines[i]);
                lineHasContent = true;
                atBlockStart = false;
            }
        }

        private void RequestBreak(int lines)
        {
            if (pre is not null || code is not null)
            {
                return;
            }

            CloseEmittedMarkers();
            NoteBreakQuote();
            pendingBreak = Math.Max(pendingBreak, lines);
            space = false;
        }

        private void LineBreak()
        {
            CloseEmittedMarkers();
            NoteBreakQuote();
            space = false;
            if (pendingBreak == 0 && lineHasContent)
            {
                pendingBreak = 1;
            }
            else
            {
                // Copied code keeps every empty line; prose keeps at most one.
                pendingBreak = raw > 0 ? pendingBreak + 1 : Math.Min(pendingBreak + 1, 2);
            }
        }

        private void BeginLine()
        {
            if (pendingBreak > 0 && output.Length > 0)
            {
                output.Append('\n');
                for (var i = 1; i < pendingBreak; i++)
                {
                    output.Append(QuotePrefix(Math.Min(breakQuote, quote)).TrimEnd()).Append('\n');
                }

                linePrefixed = false;
                lineHasContent = false;
                space = false;
            }

            pendingBreak = 0;
            if (!linePrefixed)
            {
                output.Append(QuotePrefix(quote));
                foreach (var level in lists)
                {
                    output.Append(' ', level.Indent);
                }

                linePrefixed = true;
                atBlockStart = true;
            }

            if (pendingItem is not null)
            {
                output.Append(pendingItem);
                if (lists.Count > 0)
                {
                    lists[^1].Indent = pendingItem.Length;
                }

                pendingItem = null;
                atBlockStart = true;
                space = false;
            }

            if (pendingHeading is not null)
            {
                output.Append(pendingHeading);
                pendingHeading = null;
                atBlockStart = true;
                space = false;
            }
        }

        private void BeginContent()
        {
            BeginLine();
            FlushClosers();
            if (space && lineHasContent)
            {
                output.Append(' ');
            }

            space = false;
            foreach (var marker in markers)
            {
                if (!marker.Emitted)
                {
                    output.Append(marker.Open);
                    marker.Emitted = true;
                    atBlockStart = false;
                }
            }
        }

        /// <summary>Empty lines take the shallowest quote level seen since the break, so a quote does not start early.</summary>
        private void NoteBreakQuote() => breakQuote = pendingBreak == 0 ? quote : Math.Min(breakQuote, quote);

        private static string QuotePrefix(int depth) => depth == 0 ? string.Empty : string.Concat(Enumerable.Repeat("> ", depth));

        private Marker? OpenMarker(MarkerKind kind, string opener, string closer)
        {
            if (raw > 0)
            {
                return null;
            }

            // Adjacent runs with the same formatting, as Word writes them, continue the open marker.
            if (closing.Count > 0 && closing[^1].Kind == kind && closing[^1].Close == closer)
            {
                var resumed = closing[^1];
                closing.RemoveAt(closing.Count - 1);
                markers.Add(resumed);
                return resumed;
            }

            if (markers.Exists(m => m.Kind == kind))
            {
                return null;
            }

            var marker = new Marker(kind, opener, closer);
            markers.Add(marker);
            return marker;
        }

        private void CloseMarker(Marker marker)
        {
            markers.Remove(marker);
            if (marker.Emitted)
            {
                // Written later, so a space after the text goes outside the marker.
                closing.Add(marker);
            }
        }

        private void FlushClosers()
        {
            foreach (var marker in closing)
            {
                output.Append(marker.Close);
                marker.Emitted = false;
            }

            closing.Clear();
        }

        private void CloseEmittedMarkers()
        {
            FlushClosers();
            for (var i = markers.Count - 1; i >= 0; i--)
            {
                if (markers[i].Emitted)
                {
                    // Emphasis cannot span blocks, so it closes here and opens again with the next text.
                    output.Append(markers[i].Close);
                    markers[i].Emitted = false;
                }
            }
        }

        private int SkipElement(string name, int after)
        {
            if (RawTextElements.Contains(name))
            {
                var close = html.IndexOf("</" + name, after, StringComparison.OrdinalIgnoreCase);
                return close < 0 ? html.Length : SkipPast(close);
            }

            return FindClose(name, after);
        }

        /// <summary>Index after the tag that closes <paramref name="name"/>, counting nested elements of the same name.</summary>
        private int FindClose(string name, int from)
        {
            var depth = 1;
            var i = from;
            while (true)
            {
                var lt = html.IndexOf('<', i);
                if (lt < 0)
                {
                    return html.Length;
                }

                if (IsTag(lt + 2, name) && html[lt + 1] == '/')
                {
                    i = SkipPast(lt);
                    if (--depth == 0)
                    {
                        return i;
                    }
                }
                else if (IsTag(lt + 1, name))
                {
                    i = SkipPast(lt);
                    if (html[i - 2] != '/')
                    {
                        depth++;
                    }
                }
                else
                {
                    i = lt + 1;
                }
            }
        }

        private bool IsTag(int at, string name)
            => at + name.Length <= html.Length &&
               string.Compare(html, at, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) == 0 &&
               (at + name.Length == html.Length || char.IsWhiteSpace(html[at + name.Length]) || html[at + name.Length] is '>' or '/');

        private int SkipPast(int from)
        {
            var end = html.IndexOf('>', from);
            return end < 0 ? html.Length : end + 1;
        }

        private static bool IsLineStartMarker(string word)
            => word.Length > 0 && (
                (word.Length <= 6 && word.All(c => c == '#')) ||
                word.All(c => c == '-') ||
                word.All(c => c == '=') ||
                word == "+" ||
                (word.Length is >= 2 and <= 10 && word[^1] is '.' or ')' && word[..^1].All(char.IsAsciiDigit)));

        private static bool IsAsciiPunctuation(char c) => c < 128 && (char.IsPunctuation(c) || char.IsSymbol(c));

        /// <summary>True when an ampersand starts an entity reference, which Markdown would decode again.</summary>
        private static bool IsEntity(string text, int at)
        {
            var i = at + 1;
            if (i < text.Length && text[i] == '#')
            {
                i++;
                var hex = i < text.Length && text[i] is 'x' or 'X';
                if (hex)
                {
                    i++;
                }

                var digits = i;
                while (i < text.Length && (hex ? char.IsAsciiHexDigit(text[i]) : char.IsAsciiDigit(text[i])))
                {
                    i++;
                }

                return i > digits && i < text.Length && text[i] == ';';
            }

            if (i >= text.Length || !char.IsAsciiLetter(text[i]))
            {
                return false;
            }

            while (i < text.Length && char.IsAsciiLetterOrDigit(text[i]))
            {
                i++;
            }

            return i < text.Length && text[i] == ';';
        }

        private static bool IsNormalWeight(Dictionary<string, string>? attributes)
        {
            // Google Docs wraps a whole copy in <b style="font-weight:normal">.
            var weight = StyleValue(attributes, "font-weight");
            return weight is "normal" or "lighter" ||
                   (int.TryParse(weight, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value < 600);
        }

        private static bool IsPreformatted(Dictionary<string, string>? attributes)
            => StyleValue(attributes, "white-space") == "pre";

        private static string? StyleValue(Dictionary<string, string>? attributes, string property)
        {
            if (attributes?.GetValueOrDefault("style") is not { } style)
            {
                return null;
            }

            foreach (var declaration in style.Split(';'))
            {
                var colon = declaration.IndexOf(':');
                if (colon > 0 && declaration[..colon].Trim().Equals(property, StringComparison.OrdinalIgnoreCase))
                {
                    return declaration[(colon + 1)..].Replace("!important", string.Empty, StringComparison.OrdinalIgnoreCase).Trim().ToLowerInvariant();
                }
            }

            return null;
        }

        private static string? SafeUrl(string? href)
        {
            if (string.IsNullOrWhiteSpace(href))
            {
                return null;
            }

            // Browsers ignore whitespace and control characters inside a scheme.
            var probe = new string(href.Where(c => c > ' ').ToArray());
            if (probe.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
                probe.StartsWith("vbscript:", StringComparison.OrdinalIgnoreCase) ||
                probe.StartsWith("data:", StringComparison.OrdinalIgnoreCase) ||
                LocalPaths.IsNetworkPath(href))
            {
                return null;
            }

            return FormatUrl(href);
        }

        private static string FormatUrl(string url)
        {
            url = url.Trim();
            var balanced = url.Count(c => c == '(') == url.Count(c => c == ')');
            var builder = new StringBuilder(url.Length);
            foreach (var c in url)
            {
                if (c == ' ')
                {
                    builder.Append("%20");
                }
                else if (c == '<')
                {
                    builder.Append("%3C");
                }
                else if (c == '>')
                {
                    builder.Append("%3E");
                }
                else if (!balanced && c == '(')
                {
                    builder.Append("%28");
                }
                else if (!balanced && c == ')')
                {
                    builder.Append("%29");
                }
                else if (!char.IsControl(c))
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }

        private static string Collapse(string text)
            => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        private static int LongestRun(string text, char c)
        {
            var longest = 0;
            var run = 0;
            foreach (var ch in text)
            {
                run = ch == c ? run + 1 : 0;
                longest = Math.Max(longest, run);
            }

            return longest;
        }

        private enum MarkerKind
        {
            Bold,
            Italic,
            Link
        }

        private sealed class Marker(MarkerKind kind, string open, string close)
        {
            public MarkerKind Kind { get; } = kind;

            public string Open { get; } = open;

            public string Close { get; } = close;

            public bool Emitted { get; set; }
        }

        private sealed class ListLevel(bool ordered, int next)
        {
            public bool Ordered { get; } = ordered;

            public int Next { get; set; } = next;

            /// <summary>Width of the current item's marker once written; nested lines are indented by it.</summary>
            public int Indent { get; set; }
        }

        private readonly record struct Element(string Name, Effects Effects, Marker? Marker);
    }
}
