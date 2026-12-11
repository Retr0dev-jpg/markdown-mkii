using System.Text.RegularExpressions;

namespace MarkdownMkII.Core.Text;

public static partial class PlantUmlParser
{
    private static readonly Regex SequenceArrow = new(
        @"^\s*([A-Za-z][\w]*)\s*(->|-->|<-|<--)\s*([A-Za-z][\w]*)\s*(?::\s*(.+))?$",
        RegexOptions.CultureInvariant);

    private static readonly Regex ClassArrow = new(
        @"^\s*([A-Za-z][\w]*)\s*(<\|--|--\|>|--\*|\*--|o--|--o|-->|<--|<\.\.|\.\.>|--)\s*([A-Za-z][\w]*)\s*$",
        RegexOptions.CultureInvariant);

    private static readonly Regex ClassDecl = new(
        @"^\s*class\s+([A-Za-z][\w]*)\b",
        RegexOptions.CultureInvariant);

    private static readonly Regex ActivityStep = new(
        @"^\s*:([^;]+);\s*$",
        RegexOptions.CultureInvariant);

    public static bool TryParse(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Sequence);
        code ??= string.Empty;
        return Dialect(code) switch
        {
            null or "uml" => TryParseUml(code, out diagram),
            "salt" => TryParseSalt(code, out diagram),
            "wbs" => TryParseWbs(code, out diagram),
            "gantt" => TryParseGantt(code, out diagram),
            "json" => TryParseJson(code, out diagram),
            "yaml" => TryParseYaml(code, out diagram),
            "mindmap" => TryParseMindmap(code, out diagram),
            "nwdiag" => TryParseNwdiag(code, out diagram),
            "ditaa" => TryParseDitaa(code, out diagram),
            "regex" => TryParseRegex(code, out diagram),
            "ebnf" => TryParseEbnf(code, out diagram),
            "chen" => TryParseChen(code, out diagram),
            "ie" => TryParseIe(code, out diagram),
            "math" => TryParseMath(code, out diagram),
            "latex" => TryParseLatex(code, out diagram),
            "chronology" => TryParseChronology(code, out diagram),
            "sdl" => TryParseSdl(code, out diagram),
            "bpmn" => TryParseBpmn(code, out diagram),
            "board" => TryParseBoard(code, out diagram),
            "git" => TryParseGitUml(code, out diagram),
            "files" => TryParseFiles(code, out diagram),
            "jcckit" => TryParseJcckit(code, out diagram),
            "wireviz" => TryParseWireviz(code, out diagram),
            "project" => TryParseProject(code, out diagram),
            // Graphviz bodies without a graph line keep the generic line list below.
            "dot" or "neato" or "circo" or "fdp" or "twopi" or "osage" or "sfdp" or "patchwork" when ContainsDotGraph(code)
                => DotParser.TryParse(WithoutDirectives(code), out diagram),
            var other => GenericDialects.TryGetValue(other, out var idPrefix) && TryParseGenericFlow(code, idPrefix, out diagram)
        };
    }

    private static bool ContainsDotGraph(string code)
        => Split(code).Any(line => DotHeader().IsMatch(line));

    [GeneratedRegex(@"^\s*(?:strict\s+)?(?:di)?graph\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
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

    private static bool TryParseUml(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Sequence);
        if (LooksLikeClass(code) && TryParseClass(code, out diagram))
        {
            return true;
        }

        if (LooksLikeActivity(code) && TryParseActivity(code, out diagram))
        {
            return true;
        }

        if (LooksLikeState(code) && TryParseState(code, out diagram))
        {
            return true;
        }

        if (LooksLikeUsecase(code) && TryParseUsecase(code, out diagram))
        {
            return true;
        }

        if (LooksLikeDeployment(code) && TryParseDeployment(code, out diagram))
        {
            return true;
        }

        if (LooksLikeTiming(code) && TryParseTiming(code, out diagram))
        {
            return true;
        }

        if (LooksLikeNwdiag(code) && TryParseNwdiag(code, out diagram))
        {
            return true;
        }

        if (LooksLikeArchimate(code) && TryParseArchimate(code, out diagram))
        {
            return true;
        }

        if (LooksLikeComponent(code) && TryParseComponent(code, out diagram))
        {
            return true;
        }

        return TryParseSequence(code, out diagram);
    }

    private static bool LooksLikeTiming(string code)
        => code.Contains("robust ", StringComparison.OrdinalIgnoreCase) ||
           code.Contains("concise ", StringComparison.OrdinalIgnoreCase);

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
                    : ComponentId(label);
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

    private static bool LooksLikeNwdiag(string code)
        => code.Contains("nwdiag", StringComparison.OrdinalIgnoreCase);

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

            var id = ComponentId(name);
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

    private static readonly Regex SaltWidget = new(
        @"\[([^\]]+)\]",
        RegexOptions.CultureInvariant);

    private static bool TryParseSalt(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Flow);
        var nodes = new Dictionary<string, string>(StringComparer.Ordinal);
        var edges = new List<GraphEdge>();
        string? previous = null;
        var index = 0;
        foreach (Match match in SaltWidget.Matches(code ?? string.Empty))
        {
            var label = match.Groups[1].Value.Trim();
            if (label.Length == 0)
            {
                continue;
            }

            var id = "w" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            index++;
            nodes.TryAdd(id, label);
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

    private static readonly Regex GanttTask = new(
        @"\[([^\]]+)\]",
        RegexOptions.CultureInvariant);

    private static bool TryParseGantt(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Flow);
        var nodes = new Dictionary<string, string>(StringComparer.Ordinal);
        var edges = new List<GraphEdge>();
        string? previous = null;
        var index = 0;
        foreach (Match match in GanttTask.Matches(code ?? string.Empty))
        {
            var label = match.Groups[1].Value.Trim();
            if (label.Length == 0)
            {
                continue;
            }

            var id = "g" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            index++;
            nodes.TryAdd(id, label);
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

        diagram = new GraphDiagram(
            false,
            nodes.Select(pair => new GraphNode(pair.Key, pair.Value)).ToList(),
            edges,
            GraphKind.Flow);
        return true;
    }

    private static bool TryParseFiles(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Flow);
        var nodes = new List<GraphNode>();
        var edges = new List<GraphEdge>();
        string? previous = null;
        var index = 0;
        foreach (var raw in Split(code))
        {
            var line = raw.Trim();
            if (line.StartsWith("file ", StringComparison.OrdinalIgnoreCase))
            {
                line = line["file ".Length..].Trim();
            }

            if (line.Length == 0 ||
                line.StartsWith("@startfiles", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@endfiles", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@startuml", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@enduml", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("title", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var hasLetter = false;
            foreach (var ch in line)
            {
                if (char.IsLetter(ch))
                {
                    hasLetter = true;
                    break;
                }
            }

            if (!hasLetter)
            {
                continue;
            }

            var id = "z" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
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

    private static bool TryParseJcckit(string code, out GraphDiagram diagram)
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
                line.StartsWith("title", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var hasLetter = false;
            foreach (var ch in line)
            {
                if (char.IsLetter(ch))
                {
                    hasLetter = true;
                    break;
                }
            }

            if (!hasLetter)
            {
                continue;
            }

            var id = "q" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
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

    private static bool TryParseWireviz(string code, out GraphDiagram diagram)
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
                line.StartsWith("title", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var hasLetter = false;
            foreach (var ch in line)
            {
                if (char.IsLetter(ch))
                {
                    hasLetter = true;
                    break;
                }
            }

            if (!hasLetter)
            {
                continue;
            }

            var id = "y" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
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

    private static bool TryParseProject(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Flow);
        var nodes = new List<GraphNode>();
        var edges = new List<GraphEdge>();
        string? previous = null;
        var index = 0;
        foreach (var raw in Split(code))
        {
            var line = raw.Trim().TrimStart('[', ']').Trim();
            if (line.Length == 0 ||
                line.StartsWith("@start", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@end", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("title", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var hasLetter = false;
            foreach (var ch in line)
            {
                if (char.IsLetter(ch))
                {
                    hasLetter = true;
                    break;
                }
            }

            if (!hasLetter)
            {
                continue;
            }

            var id = "o" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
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

    private static string[] Split(string code)
        => code.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
}
