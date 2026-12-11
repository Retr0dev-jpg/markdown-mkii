namespace MarkdownMkII.Core.Text;

public static partial class PlantUmlParser
{
    // Dialects without a specialized renderer retain the existing sequential fallback.
    private static readonly Dictionary<string, string> GenericDialects = new(StringComparer.Ordinal)
    {
        ["dot"] = "n",
        ["neato"] = "m",
        ["circo"] = "r",
        ["fdp"] = "s",
        ["twopi"] = "t",
        ["osage"] = "p",
        ["patchwork"] = "g",
        ["sfdp"] = "f",
        ["nop"] = "e",
        ["rackdiag"] = "a",
        ["packetdiag"] = "b",
        ["c4"] = "d",
        ["elk"] = "i",
        ["smetana"] = "j",
        ["vizjs"] = "k",
        ["svek"] = "l",
        ["teoz"] = "m",
        ["pic"] = "n",
        ["creole"] = "o",
        ["eps"] = "p",
        ["umlet"] = "q",
        ["jlatexmath"] = "r",
        ["cute"] = "s",
        ["flow"] = "t",
        ["def"] = "u",
        ["map"] = "v",
        ["list"] = "w",
        ["network"] = "x",
        ["xmi"] = "y",
        ["scxml"] = "z",
        ["jungle"] = "aa",
        ["info"] = "ab",
        ["entity"] = "ac",
        ["sudoku"] = "ad",
        ["package"] = "ae",
        ["folder"] = "af",
        ["frame"] = "ag",
        ["cloud"] = "ah",
        ["node"] = "ai",
        ["queue"] = "aj",
        ["database"] = "ak",
        ["rectangle"] = "al",
        ["storage"] = "am",
        ["card"] = "an",
        ["stack"] = "ao",
        ["artifact"] = "ap",
        ["hexagon"] = "aq",
        ["boundary"] = "ar",
        ["control"] = "as",
        ["interface"] = "at",
        ["actor"] = "au",
        ["agent"] = "av",
        ["label"] = "aw",
        ["person"] = "ax",
        ["circle"] = "ay",
        ["collections"] = "az",
        ["together"] = "ba",
        ["note"] = "bb",
        ["box"] = "bc",
        ["oval"] = "bd",
        ["rounded"] = "be",
        ["hidden"] = "bf",
        ["partition"] = "bg",
        ["group"] = "bh",
        ["object"] = "bi",
        ["tree"] = "bj",
        ["legend"] = "bk",
        ["lane"] = "bl",
        ["swim"] = "bm",
        ["header"] = "bn",
        ["footer"] = "bo",
        ["title"] = "bp",
        ["caption"] = "bq",
        ["newpage"] = "br",
    };

    private static bool TryParseGenericFlow(string code, string idPrefix, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Flow);
        var nodes = new List<GraphNode>();
        var edges = new List<GraphEdge>();
        string? previous = null;
        var index = 0;
        foreach (var raw in Split(code))
        {
            var line = raw.Trim();
            if (line.Length == 0 ||
                line.StartsWith("@start", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@end", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("title", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("digraph", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("graph", StringComparison.OrdinalIgnoreCase) ||
                line is "{" or "}")
            {
                continue;
            }

            if (!line.Any(char.IsLetter))
            {
                continue;
            }

            var id = idPrefix + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            index++;
            nodes.Add(new GraphNode(id, line));
            if (previous is not null)
            {
                edges.Add(new GraphEdge(previous, id, null));
            }

            previous = id;
        }

        if (nodes.Count == 0)
        {
            return false;
        }

        diagram = new GraphDiagram(false, nodes, edges, GraphKind.Flow);
        return true;
    }
}
