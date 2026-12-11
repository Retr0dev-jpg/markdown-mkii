using System.Globalization;
using System.Text.RegularExpressions;

namespace MarkdownMkII.Core.Text;

public static partial class PlantUmlParser
{
    /// <summary>
    /// Dialects without a real converter, drawn as a plain list: one box per content item in source order, with no
    /// arrows, because nothing in the source links the lines to each other.
    /// </summary>
    private static readonly Dictionary<string, Func<string, IEnumerable<string>>> LineDialects = CreateLineDialects();

    private static Dictionary<string, Func<string, IEnumerable<string>>> CreateLineDialects()
    {
        var dialects = new Dictionary<string, Func<string, IEnumerable<string>>>(StringComparer.Ordinal)
        {
            ["salt"] = line => SaltWidget().Matches(line).Select(match => match.Groups[1].Value.Trim()),
            ["ditaa"] = DitaaBox,
            ["regex"] = line => line.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            ["ebnf"] = line => line
                .Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(token => token.Trim('"', '\'', ';')),
            ["chen"] = EntityName,
            ["ie"] = EntityName,
            ["board"] = line => [line.TrimStart('*').Trim()],
            ["git"] = line => [line.TrimStart('*', ':').Trim()],
            ["files"] = line => [line.StartsWith("file ", StringComparison.OrdinalIgnoreCase) ? line["file ".Length..].Trim() : line],
            ["project"] = line => [line.TrimStart('[', ']').Trim()],
        };
        string[] verbatim =
        [
            "math", "latex", "chronology", "sdl", "bpmn", "jcckit", "wireviz",
            "dot", "neato", "circo", "fdp", "twopi", "osage", "patchwork", "sfdp", "nop", "rackdiag", "packetdiag", "c4",
            "elk", "smetana", "vizjs", "svek", "teoz", "pic", "creole", "eps", "umlet", "jlatexmath", "cute", "flow", "def",
            "map", "list", "network", "xmi", "scxml", "jungle", "info", "entity", "sudoku", "package", "folder", "frame",
            "cloud", "node", "queue", "database", "rectangle", "storage", "card", "stack", "artifact", "hexagon",
            "boundary", "control", "interface", "actor", "agent", "label", "person", "circle", "collections", "together",
            "note", "box", "oval", "rounded", "hidden", "partition", "group", "object", "tree", "legend", "lane", "swim",
            "header", "footer", "title", "caption", "newpage",
        ];
        foreach (var name in verbatim)
        {
            dialects[name] = line => [line];
        }

        return dialects;
    }

    [GeneratedRegex(@"\[([^\[\]]+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex SaltWidget();

    private static IEnumerable<string> DitaaBox(string line)
    {
        if (!line.StartsWith('|') || line.LastIndexOf('|') <= 0)
        {
            return [];
        }

        var inner = line.Trim('|').Trim();
        return inner.All(static ch => ch is '-' or '+' or '=' or ' ') ? [] : [inner];
    }

    private static IEnumerable<string> EntityName(string line)
    {
        if (!line.StartsWith("entity ", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var label = line["entity ".Length..].Trim();
        var brace = label.IndexOf('{');
        return [brace >= 0 ? label[..brace].Trim() : label];
    }

    private static IEnumerable<string> ArchimateElement(string line)
    {
        if (!line.Contains("archimate", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        var quote = line.IndexOf('"');
        var end = line.LastIndexOf('"');
        return quote >= 0 && end > quote ? [line[(quote + 1)..end].Trim()] : [];
    }

    private static bool LooksLikeArchimate(string code)
        => code.Contains("archimate", StringComparison.OrdinalIgnoreCase);

    private static bool IsTitle(string line)
        => line.StartsWith("title", StringComparison.OrdinalIgnoreCase) && (line.Length == 5 || char.IsWhiteSpace(line[5]));

    private static bool TryParseLines(string code, Func<string, IEnumerable<string>> items, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(true, [], [], GraphKind.Flow);
        var nodes = new List<GraphNode>();
        foreach (var raw in Split(code))
        {
            var line = raw.Trim();
            if (line.Length == 0 ||
                line.StartsWith("@start", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@end", StringComparison.OrdinalIgnoreCase) ||
                IsTitle(line))
            {
                continue;
            }

            foreach (var item in items(line))
            {
                if (item.Any(char.IsLetter))
                {
                    nodes.Add(new GraphNode("n" + nodes.Count.ToString(CultureInfo.InvariantCulture), item));
                }
            }
        }

        if (nodes.Count == 0)
        {
            return false;
        }

        // Left to right with no edges stacks the boxes vertically, like a list.
        diagram = new GraphDiagram(true, nodes, [], GraphKind.Flow);
        return true;
    }
}
