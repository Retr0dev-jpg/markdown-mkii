using System.Text.RegularExpressions;
using MkMermaid;

namespace MarkdownMkII.Core.Text;

public static partial class PlantUmlParser
{
    public static bool TryParse(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Sequence);
        code ??= string.Empty;
        if (code.Length > MermaidEngine.MaxSourceLength)
        {
            return false;
        }

        try
        {
            if (TryParseDialect(code, out diagram) && diagram.FitsMermaid())
            {
                return true;
            }
        }
        catch (RegexMatchTimeoutException)
        {
        }

        diagram = new GraphDiagram(false, [], [], GraphKind.Sequence);
        return false;
    }

    private static bool TryParseDialect(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Sequence);
        return Dialect(code) switch
        {
            null or "uml" => TryParseUml(code, out diagram),
            "wbs" => TryParseWbs(code, out diagram),
            "gantt" => TryParseGantt(code, out diagram),
            "json" => TryParseJson(code, out diagram),
            "yaml" => TryParseYaml(code, out diagram),
            "mindmap" => TryParseMindmap(code, out diagram),
            "nwdiag" => TryParseNwdiag(code, out diagram),
            // Graphviz bodies without a graph line keep the generic line list below.
            "dot" or "neato" or "circo" or "fdp" or "twopi" or "osage" or "sfdp" or "patchwork" when ContainsDotGraph(code)
                => DotParser.TryParse(WithoutDirectives(code), out diagram),
            var other => LineDialects.TryGetValue(other, out var items) && TryParseLines(code, items, out diagram)
        };
    }

    private static bool ContainsDotGraph(string code)
        => Split(code).Any(line => DotHeader().IsMatch(line));

    [GeneratedRegex(@"^\s*(?:strict\s+)?(?:di)?graph\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex DotHeader();

    private static string WithoutDirectives(string code)
        => string.Join('\n', Split(code).Where(line =>
            !line.TrimStart().StartsWith("@start", StringComparison.OrdinalIgnoreCase) &&
            !line.TrimStart().StartsWith("@end", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Name after the first <c>@start</c> directive line (<c>uml</c>, <c>json</c>, ...), lower case; null without one.</summary>
    private static string? Dialect(string code)
    {
        foreach (var raw in Split(code))
        {
            var line = raw.Trim();
            if (!line.StartsWith("@start", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var end = "@start".Length;
            while (end < line.Length && (char.IsAsciiLetterOrDigit(line[end]) || line[end] == '_'))
            {
                end++;
            }

            return line["@start".Length..end].ToLowerInvariant();
        }

        return null;
    }

    [GeneratedRegex(@"^(?:robust|concise)\s+(?:""(?<label>[^""]+)""|(?<label>[\p{L}_][\w.]*))(?:\s+as\s+(?<alias>[\p{L}_][\w.]*))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex TimingActor();

    [GeneratedRegex(@"^(?<actor>[\p{L}_][\w.]*)\s+is\s+(?<state>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex TimingState();

    [GeneratedRegex(@"^@(?<time>[+-]?[\d.]+)$", RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex TimingTime();

    /// <summary>Timing diagram as lifelines; each "X is State" becomes a message from X to itself, after the current @time.</summary>
    private static bool TryParseTiming(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Sequence);
        var actors = new Dictionary<string, string>(StringComparer.Ordinal);
        var messages = new List<GraphMessage>();
        string? time = null;
        foreach (var raw in Split(code))
        {
            var line = raw.Trim();
            var tick = TimingTime().Match(line);
            if (tick.Success)
            {
                time = tick.Groups["time"].Value;
                continue;
            }

            var actor = TimingActor().Match(line);
            if (actor.Success)
            {
                var label = actor.Groups["label"].Value.Trim();
                actors[actor.Groups["alias"].Success ? actor.Groups["alias"].Value : label] = label;
                continue;
            }

            var state = TimingState().Match(line);
            if (!state.Success)
            {
                continue;
            }

            var id = state.Groups["actor"].Value;
            var value = Unquote(state.Groups["state"].Value.Trim());
            actors.TryAdd(id, id);
            messages.Add(new GraphMessage(id, id, time is null ? value : "@" + time + " " + value, false));
        }

        if (actors.Count == 0)
        {
            return false;
        }

        diagram = new GraphDiagram(false, Nodes(actors), [], GraphKind.Sequence, messages);
        return true;
    }

    [GeneratedRegex(@"^network(?:\s+(?<name>[^{]+?))?\s*\{$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex NwdiagNetwork();

    [GeneratedRegex(@"^group\b[^{]*\{$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex NwdiagGroup();

    [GeneratedRegex(@"^[\w.-]+\s*=", RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex NwdiagAttribute();

    [GeneratedRegex(@"^(?<from>""[^""]+""|[\w.-]+)\s*--\s*(?<to>""[^""]+""|[\w.-]+)(?:\s*\[.*\])?$", RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex NwdiagPeer();

    [GeneratedRegex(@"^(?<name>""[^""]+""|[\w.-]+)(?:\s*\[.*\])?$", RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex NwdiagHost();

    /// <summary>
    /// Networks and hosts, each network linked to its hosts, so a host listed in two networks joins them. Attributes
    /// (<c>address = ...</c>, <c>[shape = cloud]</c>) and group blocks are not drawn.
    /// </summary>
    private static bool TryParseNwdiag(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Flow);
        var nodes = new Dictionary<string, string>(StringComparer.Ordinal);
        var edges = new List<GraphEdge>();
        string? network = null;
        var groupDepth = 0;
        foreach (var raw in Split(code))
        {
            var line = raw.Trim().TrimEnd(';').TrimEnd();
            if (groupDepth > 0)
            {
                groupDepth += line.EndsWith('{') ? 1 : line == "}" ? -1 : 0;
                continue;
            }

            if (line.Length == 0 || line.StartsWith('\'') || line.StartsWith('@') || line.StartsWith("nwdiag", StringComparison.OrdinalIgnoreCase) ||
                NwdiagAttribute().IsMatch(line))
            {
                continue;
            }

            if (NwdiagGroup().IsMatch(line))
            {
                groupDepth = 1;
                continue;
            }

            if (line == "}")
            {
                network = null;
                continue;
            }

            var block = NwdiagNetwork().Match(line);
            if (block.Success)
            {
                // A space cannot occur in a host name, so network keys never collide with hosts.
                var name = Unquote(block.Groups["name"].Value.Trim());
                network = "network " + (name.Length > 0 ? name : nodes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                nodes.TryAdd(network, name.Length > 0 ? name : "network");
                continue;
            }

            var peer = NwdiagPeer().Match(line);
            if (peer.Success)
            {
                var from = Unquote(peer.Groups["from"].Value);
                var to = Unquote(peer.Groups["to"].Value);
                nodes.TryAdd(from, from);
                nodes.TryAdd(to, to);
                edges.Add(new GraphEdge(from, to, null, EdgeStyle.Line));
                continue;
            }

            var host = NwdiagHost().Match(line);
            if (!host.Success)
            {
                continue;
            }

            var key = Unquote(host.Groups["name"].Value);
            nodes.TryAdd(key, key);
            if (network is not null)
            {
                edges.Add(new GraphEdge(network, key, null, EdgeStyle.Line));
            }
        }

        if (nodes.Count == 0)
        {
            return false;
        }

        diagram = new GraphDiagram(false, Nodes(nodes), edges, GraphKind.Flow);
        return true;
    }

    private static bool TryParseWbs(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Flow);
        var nodes = new List<GraphNode>();
        var edges = new List<GraphEdge>();
        var stack = new List<(int Level, string Id)>();
        var index = 0;
        foreach (var raw in Split(code))
        {
            var line = raw.Trim();
            if (line.Length == 0 ||
                line.StartsWith("@startwbs", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@endwbs", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@startuml", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@enduml", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("'", StringComparison.Ordinal) ||
                line.StartsWith("title ", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var level = 0;
            while (level < line.Length && line[level] == '*')
            {
                level++;
            }

            if (level == 0)
            {
                continue;
            }

            var label = line[level..].Trim();
            if (label.Length == 0)
            {
                continue;
            }

            var id = "b" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            index++;
            nodes.Add(new GraphNode(id, label));
            while (stack.Count > 0 && stack[^1].Level >= level)
            {
                stack.RemoveAt(stack.Count - 1);
            }

            if (stack.Count > 0)
            {
                edges.Add(new GraphEdge(stack[^1].Id, id, null));
            }

            stack.Add((level, id));
        }

        if (nodes.Count == 0)
        {
            return false;
        }

        diagram = new GraphDiagram(false, nodes, edges, GraphKind.Flow);
        return true;
    }

    [GeneratedRegex(@"\[(?<name>[^\[\]]+)\](?<reference>'s\s+(?:end|start))?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex GanttTask();

    [GeneratedRegex(@"^\[(?<name>[^\[\]]+)\]\s+as\s+\[(?<alias>[^\[\]]+)\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex GanttAlias();

    [GeneratedRegex(@"^\[(?<from>[^\[\]]+)\]\s*->\s*\[(?<to>[^\[\]]+)\]", RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex GanttArrow();

    /// <summary>
    /// One node per task (the first bracket on a line), and an edge only where the source links two tasks:
    /// "[B] starts at [A]'s end" or "[A] -> [B]". Unrelated tasks are not chained.
    /// </summary>
    private static bool TryParseGantt(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(true, [], [], GraphKind.Flow);
        var nodes = new Dictionary<string, string>(StringComparer.Ordinal);
        var aliases = new Dictionary<string, string>(StringComparer.Ordinal);
        var edges = new List<GraphEdge>();
        string Task(string name)
        {
            var key = aliases.GetValueOrDefault(name.Trim(), name.Trim());
            nodes.TryAdd(key, key);
            return key;
        }

        foreach (var raw in Split(code))
        {
            var line = raw.Trim();
            var alias = GanttAlias().Match(line);
            if (alias.Success)
            {
                aliases[alias.Groups["alias"].Value.Trim()] = alias.Groups["name"].Value.Trim();
            }

            var arrow = GanttArrow().Match(line);
            if (arrow.Success)
            {
                edges.Add(new GraphEdge(Task(arrow.Groups["from"].Value), Task(arrow.Groups["to"].Value), null));
                continue;
            }

            var tasks = GanttTask().Matches(line);
            if (tasks.Count == 0 || tasks[0].Groups["reference"].Success)
            {
                continue;
            }

            var task = Task(tasks[0].Groups["name"].Value);
            foreach (Match reference in tasks.Skip(1).Where(match => match.Groups["reference"].Success))
            {
                edges.Add(new GraphEdge(Task(reference.Groups["name"].Value), task, null));
            }
        }

        if (nodes.Count == 0)
        {
            return false;
        }

        diagram = new GraphDiagram(true, Nodes(nodes), edges, GraphKind.Flow);
        return true;
    }

    private static string[] Split(string code)
        => code.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
}
