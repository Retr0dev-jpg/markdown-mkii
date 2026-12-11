using System.Text.RegularExpressions;

namespace MarkdownMkII.Core.Text;

public static partial class PlantUmlParser
{
    public static bool TryParse(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Sequence);
        code ??= string.Empty;
        try
        {
            return TryParseDialect(code, out diagram);
        }
        catch (RegexMatchTimeoutException)
        {
            diagram = new GraphDiagram(false, [], [], GraphKind.Sequence);
            return false;
        }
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

    private static readonly Regex TimingActor = new(
        @"^\s*(?:robust|concise)\s+(?:""([^""]+)""|([A-Za-z][\w]*))(?:\s+as\s+([A-Za-z][\w]*))?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex TimingState = new(
        @"^\s*([A-Za-z][\w]*)\s+is\s+(.+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool TryParseTiming(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(true, [], [], GraphKind.Sequence);
        var nodes = new Dictionary<string, string>(StringComparer.Ordinal);
        var edges = new List<GraphEdge>();
        string? previous = null;
        foreach (var raw in Split(code))
        {
            var line = raw.Trim();
            if (line.Length == 0 ||
                line.StartsWith("@startuml", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@enduml", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("'", StringComparison.Ordinal) ||
                line.StartsWith("@"))
            {
                continue;
            }

            var actor = TimingActor.Match(line);
            if (actor.Success)
            {
                var label = actor.Groups[1].Success ? actor.Groups[1].Value.Trim() : actor.Groups[2].Value.Trim();
                var id = actor.Groups[3].Success && actor.Groups[3].Value.Length > 0
                    ? actor.Groups[3].Value.Trim()
                    : label;
                if (id.Length == 0)
                {
                    continue;
                }

                nodes.TryAdd(id, string.IsNullOrWhiteSpace(label) ? id : label);
                if (previous is not null)
                {
                    edges.Add(new GraphEdge(previous, id, null));
                }

                previous = id;
                continue;
            }

            var state = TimingState.Match(line);
            if (!state.Success)
            {
                continue;
            }

            var actorId = state.Groups[1].Value.Trim();
            nodes.TryAdd(actorId, actorId);
        }

        if (nodes.Count == 0)
        {
            return false;
        }

        diagram = new GraphDiagram(
            true,
            nodes.Select(pair => new GraphNode(pair.Key, pair.Value)).ToList(),
            edges,
            GraphKind.Sequence);
        return true;
    }

    private static bool TryParseNwdiag(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Flow);
        var nodes = new Dictionary<string, string>(StringComparer.Ordinal);
        var edges = new List<GraphEdge>();
        string? previousInNetwork = null;
        foreach (var raw in Split(code))
        {
            var line = raw.Trim();
            if (line.Length == 0 ||
                line.StartsWith("@startuml", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@enduml", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("'", StringComparison.Ordinal) ||
                line.StartsWith("nwdiag", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("network ", StringComparison.OrdinalIgnoreCase) ||
                line is "{" or "}")
            {
                if (line.StartsWith("network ", StringComparison.OrdinalIgnoreCase) || line == "}")
                {
                    previousInNetwork = null;
                }

                continue;
            }

            var name = line.TrimEnd(';').Trim();
            if (name.Length == 0 || !char.IsLetter(name[0]))
            {
                continue;
            }

            var id = name;
            nodes.TryAdd(id, name);
            if (previousInNetwork is not null)
            {
                edges.Add(new GraphEdge(previousInNetwork, id, null));
            }

            previousInNetwork = id;
        }

        if (nodes.Count == 0)
        {
            return false;
        }

        diagram = new GraphDiagram(
            false,
            nodes.Select(pair => new GraphNode(pair.Key, pair.Value)).ToList(),
            edges,
            GraphKind.Flow);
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
