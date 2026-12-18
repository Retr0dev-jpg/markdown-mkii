using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MarkdownMkII.Core.Text;

/// <summary>
/// @startuml content. As in PlantUML, a diagram type is accepted only when it understands every statement, and the
/// types are tried in PlantUML's order; when none fits, the fence stays a code block.
/// </summary>
public static partial class PlantUmlParser
{
    private const int RegexTimeout = 100;

    // Names may contain dots (packages) but not end with one, so "A..>B" keeps its dotted arrow.
    private const string NamePattern = @"[\p{L}\p{N}_](?:[\p{L}\p{N}_.]*[\p{L}\p{N}_])?";

    private const string DecorationPattern = @"(?:\s*<<[^>]*>>|\s+#[\w#;:./-]+|\s+\$\w+)*";

    // Relation token: optional tail end, a line (dashes, dots, tildes or equals) with an optional [style] and
    // direction, optional head end.
    private const string RelationArrowPattern =
        @"(?:<\||[<*#}+^]|(?<=[\s""])[ox])?(?:-+|\.+|~+|=+)(?:\[[^\]]*\](?:-+|\.+|~+|=+)?)?(?:(?:up|down|left|right|u|d|l|r)(?:-+|\.+|~+|=+))?(?:\|>|[>*#{+^]|[ox](?=[\s""]))?";

    private const string ElementKeywords =
        "actor|usecase|component|interface|node|cloud|database|artifact|folder|queue|storage|frame|package|rectangle|" +
        "file|card|agent|boundary|control|entity|collections|hexagon|label|person|stack|circle";

    private const string ElementShorthand = @"\[(?!\*\])[^\]]+\]|\((?!\*\))[^)]+\)|:[^:]+:";

    private const string ElementEndpoint = ElementShorthand + @"|""[^""]+""|" + NamePattern;

    private static bool TryParseUml(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Sequence);
        var statements = Statements(Split(code), out var notes);
        // Statements, not lines: a keyword in a note, legend or comment must not pick the reader.
        if ((statements.Any(line => NwdiagStart().IsMatch(line)) && TryParseNwdiag(code, out diagram)) ||
            (statements.Any(line => TimingDeclaration().IsMatch(line)) && TryParseTiming(statements, out diagram)) ||
            (statements.Any(line => ArchimateStart().IsMatch(line)) && TryParseLines(code, ArchimateElement, out diagram)))
        {
            return true;
        }

        return TryParseSequence(statements, out diagram) ||
               TryParseClass(statements, notes, out diagram) ||
               TryParseDescription(statements, notes, out diagram) ||
               TryParseState(statements, out diagram) ||
               TryParseActivity(statements, out diagram);
    }

    /// <summary>
    /// Trimmed statements without comments, directives and presentation-only syntax (titles, skin parameters, notes,
    /// legends, ...), which every diagram type accepts. <paramref name="notes"/> receives the note aliases.
    /// </summary>
    private static List<string> Statements(string[] lines, out HashSet<string> notes)
    {
        var statements = new List<string>();
        notes = new HashSet<string>(StringComparer.Ordinal);
        Func<string, bool>? blockEnd = null;
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (blockEnd is not null)
            {
                if (blockEnd(line))
                {
                    blockEnd = null;
                }

                continue;
            }

            if (line.Length == 0 ||
                line.StartsWith('\'') ||
                line.StartsWith('!') ||
                line.StartsWith("@start", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@end", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (line.StartsWith("/'", StringComparison.Ordinal))
            {
                if (!line.AsSpan(2).Contains("'/", StringComparison.Ordinal))
                {
                    blockEnd = static l => l.Contains("'/", StringComparison.Ordinal);
                }

                continue;
            }

            if (NoteStart().Match(line) is { Success: true } note)
            {
                if (note.Groups["alias"].Success)
                {
                    notes.Add(note.Groups["alias"].Value);
                }

                if (!note.Groups["single"].Success)
                {
                    blockEnd = static l => NoteEnd().IsMatch(l);
                }

                continue;
            }

            blockEnd = BlockEnd(line);
            if (blockEnd is not null || IgnoredStatement().IsMatch(line))
            {
                continue;
            }

            statements.Add(line);
        }

        return statements;
    }

    private static Func<string, bool>? BlockEnd(string line)
    {
        if (line.StartsWith("<style>", StringComparison.OrdinalIgnoreCase) && !line.Contains("</style>", StringComparison.OrdinalIgnoreCase))
        {
            return static l => l.Contains("</style>", StringComparison.OrdinalIgnoreCase);
        }

        var block = BlockStart().Match(line);
        if (!block.Success)
        {
            return null;
        }

        if (block.Groups["skin"].Success)
        {
            return static l => l.StartsWith('}');
        }

        var end = "end" + block.Groups["keyword"].Value;
        return l => string.Concat(l.Where(c => !char.IsWhiteSpace(c))).Equals(end, StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"^\s*nwdiag\s*\{", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex NwdiagStart();

    [GeneratedRegex(@"^\s*(?:robust|concise)\s+[""\p{L}_]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex TimingDeclaration();

    [GeneratedRegex(@"^\s*archimate\s", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex ArchimateStart();

    [GeneratedRegex(
        @"^(?:floating\s+)?[rh]?note(?:\s+(?:left|right|top|bottom|over|of|on|link|across)\b[^:""]*|\s+as\s+(?<alias>\S+)|\s+(?<single>""[^""]*"")(?:\s+as\s+(?<alias>\S+))?.*|\s*#\S+)?(?<single>\s*:.*)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        RegexTimeout)]
    private static partial Regex NoteStart();

    [GeneratedRegex(@"^end\s*[rh]?note$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex NoteEnd();

    [GeneratedRegex(
        @"^(?:(?<keyword>title|legend|header|footer)(?:\s+(?:top|bottom|left|right|center))*|(?:left|right|center)\s+(?<keyword>header|footer)|(?<keyword>ref)\s+over\s+[^:]+|(?<skin>skinparam\b[^{]*\{))$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        RegexTimeout)]
    private static partial Regex BlockStart();

    [GeneratedRegex(
        @"^(?:skinparam\s+\S+(?:\s+[^{]*)?|(?:hide|show|remove|restore)\s+[\p{L}@*<$].*|scale\s+(?:[\d.]|max\b).*|(?:left\s+to\s+right|top\s+to\s+bottom)\s+direction|newpage(?:\s.*)?|mainframe\s.*|set\s+(?:namespace)?separator\b.*|allow_?mixing|caption\s.*|skin\s+\S+|title\s.*|(?:(?:left|right|center)\s+)?(?:header|footer)\s.*|ref\s+over\s.*:.*|<style>.*</style>)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        RegexTimeout)]
    private static partial Regex IgnoredStatement();

    [GeneratedRegex(
        @"^(?:participant|actor|boundary|control|entity|database|collections|queue)\s+(?:""(?<qname>[^""]+)""|(?<name>" + NamePattern + @"))(?:\s+as\s+(?:""(?<qalias>[^""]+)""|(?<alias>" + NamePattern + @")))?(?:\s.*)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        RegexTimeout)]
    private static partial Regex ParticipantDeclaration();

    [GeneratedRegex(
        @"^(?<from>""[^""]+""|" + NamePattern + @")\s*(?<arrow><<?-{1,2}(?:\[[^\]]*\]-?)?>{0,2}|-{1,2}(?:\[[^\]]*\]-?)?(?:>{1,2}|\\{1,2}|/{1,2})(?:[ox](?=\s))?)\s*(?<to>""[^""]+""|" + NamePattern + @")(?:\s*(?:\+\+|--|\*\*|!!))?(?:\s*:\s*(?<text>.*))?$",
        RegexOptions.CultureInvariant,
        RegexTimeout)]
    private static partial Regex SequenceMessage();

    [GeneratedRegex(
        @"^(?:(?:activate|deactivate|destroy|autoactivate|autonumber|return|alt|else|opt|loop|par|par2|break|critical|group|box)\b.*|end(?:\s+box)?|={2,}.*={2,}|\.{3}.*|\|\|\|?|\|\|\d+\|\|)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        RegexTimeout)]
    private static partial Regex SequenceExtra();

    [GeneratedRegex(
        @"^(?:abstract\s+class|abstract|class|interface|enum|annotation|entity|exception|struct|protocol|metaclass|stereotype|circle|object)\s+(?:""(?<qname>[^""]+)""(?:\s+as\s+(?<alias>" + NamePattern + @"))?|(?<name>" + NamePattern + @")(?:\s+as\s+""(?<qalias>[^""]+)"")?)(?:<[^<>]*>)?" + DecorationPattern +
        @"(?:\s+extends\s+(?<extends>" + NamePattern + @"(?:\s*,\s*" + NamePattern + @")*))?(?:\s+implements\s+(?<implements>" + NamePattern + @"(?:\s*,\s*" + NamePattern + @")*))?" + DecorationPattern +
        @"(?:\s*(?<open>\{)(?<closed>\s*\})?)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        RegexTimeout)]
    private static partial Regex ClassDeclaration();

    [GeneratedRegex(
        @"^(?<from>""[^""]+""|" + NamePattern + @")\s*(?:""(?<m1>[^""]*)""\s*)?(?<arrow>" + RelationArrowPattern + @")\s*(?:""(?<m2>[^""]*)""\s*)?(?<to>""[^""]+""|" + NamePattern + @")(?:\s*:\s*(?<label>.*))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        RegexTimeout)]
    private static partial Regex ClassRelation();

    [GeneratedRegex(@"^(?<owner>""[^""]+""|" + NamePattern + @")\s*:(?!:).*$", RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex MemberLine();

    [GeneratedRegex(@"^(?:package|namespace|together)\b[^{]*\{$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex ClassContainer();

    [GeneratedRegex(
        @"^(?:(?:" + ElementKeywords + @")/?(?:\s+(?<name>" + ElementEndpoint + @"))?|(?<name>" + ElementShorthand + @")|\(\)\s*(?<name>""[^""]+""|" + NamePattern + @"))(?:\s+as\s+(?<alias>""[^""]+""|" + NamePattern + @"))?" + DecorationPattern + @"(?:\s*(?<open>\{))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        RegexTimeout)]
    private static partial Regex ElementDeclaration();

    [GeneratedRegex(
        @"^(?<from>" + ElementEndpoint + @")\s*(?<arrow>" + RelationArrowPattern + @")\s*(?<to>" + ElementEndpoint + @")(?:\s*:\s*(?<label>.*))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        RegexTimeout)]
    private static partial Regex ElementRelation();

    [GeneratedRegex(
        @"^(?<from>\[\*\]|" + NamePattern + @")\s*(?<arrow>-+(?:\[[^\]]*\]-*)?(?:(?:up|down|left|right|u|d|l|r)-*)?>|<-+(?:\[[^\]]*\]-*)?(?:(?:up|down|left|right|u|d|l|r)-*)?)\s*(?<to>\[\*\]|" + NamePattern + @")(?:\s*:\s*(?<label>.*))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        RegexTimeout)]
    private static partial Regex StateTransition();

    [GeneratedRegex(
        @"^state\s+(?:""(?<qname>[^""]+)""(?:\s+as\s+(?<alias>" + NamePattern + @"))?|(?<name>" + NamePattern + @")(?:\s+as\s+""(?<qalias>[^""]+)"")?)" + DecorationPattern + @"(?:\s*(?:(?<open>\{)|:.*))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        RegexTimeout)]
    private static partial Regex StateDeclaration();

    [GeneratedRegex(@"^(?<state>" + NamePattern + @")\s*:.*$", RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex StateDescription();

    [GeneratedRegex(@"^-+(?:\[[^\]]*\]-*)?>(?:\s*(?<label>[^;]*?))?;?$", RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex ActivityArrow();

    [GeneratedRegex(@"\[[^\]]*\]", RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex ArrowStyle();

    [GeneratedRegex(@"^#[\w#]+(?=:)", RegexOptions.CultureInvariant, RegexTimeout)]
    private static partial Regex ActivityColor();

    private static bool TryParseSequence(List<string> statements, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Sequence);
        var actors = new Dictionary<string, string>(StringComparer.Ordinal);
        var messages = new List<GraphMessage>();
        foreach (var statement in statements)
        {
            var created = statement.StartsWith("create ", StringComparison.OrdinalIgnoreCase);
            var line = created ? statement["create ".Length..].TrimStart() : statement;
            var declaration = ParticipantDeclaration().Match(line);
            if (declaration.Success)
            {
                var (key, label) = Declared(declaration);
                actors[key] = label;
                continue;
            }

            if (created)
            {
                actors.TryAdd(Unquote(line), Unquote(line));
                continue;
            }

            var message = SequenceMessage().Match(line);
            if (message.Success)
            {
                var arrow = message.Groups["arrow"].Value;
                var from = Unquote(message.Groups["from"].Value);
                var to = Unquote(message.Groups["to"].Value);
                var core = arrow.TrimEnd('o', 'x');
                if (core.StartsWith('<') && !core.EndsWith('>'))
                {
                    (from, to) = (to, from);
                }

                actors.TryAdd(from, from);
                actors.TryAdd(to, to);
                var dashed = ArrowStyle().Replace(arrow, string.Empty).Contains("--", StringComparison.Ordinal);
                messages.Add(new GraphMessage(from, to, message.Groups["text"].Value.Trim(), dashed));
                continue;
            }

            if (!SequenceExtra().IsMatch(line))
            {
                return false;
            }
        }

        if (messages.Count == 0)
        {
            return false;
        }

        diagram = new GraphDiagram(false, Nodes(actors), [], GraphKind.Sequence, messages);
        return true;
    }

    private static bool TryParseClass(List<string> statements, HashSet<string> notes, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Class);
        var nodes = new Dictionary<string, string>(StringComparer.Ordinal);
        var edges = new List<GraphEdge>();
        var containers = 0;
        var inBody = false;
        var bodyMayFollow = false;
        foreach (var line in statements)
        {
            if (inBody)
            {
                inBody = !line.StartsWith('}');
                continue;
            }

            if (line == "{" && bodyMayFollow)
            {
                inBody = true;
                continue;
            }

            bodyMayFollow = false;
            var declaration = ClassDeclaration().Match(line);
            if (declaration.Success)
            {
                var (key, label) = Declared(declaration);
                nodes[key] = label;
                foreach (var parent in NameList(declaration.Groups["extends"].Value))
                {
                    nodes.TryAdd(parent, parent);
                    edges.Add(new GraphEdge(key, parent, null));
                }

                foreach (var contract in NameList(declaration.Groups["implements"].Value))
                {
                    nodes.TryAdd(contract, contract);
                    edges.Add(new GraphEdge(key, contract, null, EdgeStyle.DottedArrow));
                }

                inBody = declaration.Groups["open"].Success && !declaration.Groups["closed"].Success;
                bodyMayFollow = !declaration.Groups["open"].Success;
                continue;
            }

            if (ClassContainer().IsMatch(line))
            {
                containers++;
                continue;
            }

            if (line == "}")
            {
                if (containers-- == 0)
                {
                    return false;
                }

                continue;
            }

            var member = MemberLine().Match(line);
            if (member.Success)
            {
                var owner = Unquote(member.Groups["owner"].Value);
                nodes.TryAdd(owner, owner);
                continue;
            }

            var relation = ClassRelation().Match(line);
            if (!relation.Success)
            {
                return false;
            }

            var from = Unquote(relation.Groups["from"].Value);
            var to = Unquote(relation.Groups["to"].Value);
            var arrow = relation.Groups["arrow"].Value;
            if (notes.Contains(from) || notes.Contains(to))
            {
                continue;
            }

            nodes.TryAdd(from, from);
            nodes.TryAdd(to, to);
            if (!arrow.Contains("hidden", StringComparison.OrdinalIgnoreCase))
            {
                var parts = new[] { relation.Groups["m1"].Value, relation.Groups["label"].Value, relation.Groups["m2"].Value }
                    .Select(part => part.Trim())
                    .Where(part => part.Length > 0)
                    .ToList();
                edges.Add(Relation(from, to, ArrowStyle().Replace(arrow, string.Empty), parts.Count == 0 ? null : string.Join(" ", parts)));
            }
        }

        if (nodes.Count == 0 || inBody)
        {
            return false;
        }

        diagram = new GraphDiagram(false, Nodes(nodes), edges, GraphKind.Class);
        return true;
    }

    /// <summary>Use case, component and deployment diagrams, which PlantUML parses together.</summary>
    private static bool TryParseDescription(List<string> statements, HashSet<string> notes, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(true, [], [], GraphKind.Flow);
        var nodes = new Dictionary<string, string>(StringComparer.Ordinal);
        var edges = new List<GraphEdge>();
        var containers = 0;
        foreach (var line in statements)
        {
            var declaration = ElementDeclaration().Match(line);
            // A container may be anonymous ("cloud {"); any other declaration needs a name.
            if (declaration.Success && (declaration.Groups["name"].Success || declaration.Groups["open"].Success))
            {
                var name = declaration.Groups["name"].Value;
                var alias = declaration.Groups["alias"].Value;
                if (alias.Length == 0 && name.Length > 0)
                {
                    nodes[ElementName(name)] = ElementName(name);
                }
                else if (alias.StartsWith('"') && !IsWrapped(name))
                {
                    nodes[name] = Unquote(alias);
                }
                else if (alias.Length > 0)
                {
                    nodes[Unquote(alias)] = ElementName(name);
                }

                containers += declaration.Groups["open"].Success ? 1 : 0;
                continue;
            }

            if (line == "}")
            {
                if (containers-- == 0)
                {
                    return false;
                }

                continue;
            }

            var relation = ElementRelation().Match(line);
            if (!relation.Success)
            {
                return false;
            }

            var from = ElementName(relation.Groups["from"].Value);
            var to = ElementName(relation.Groups["to"].Value);
            var arrow = relation.Groups["arrow"].Value;
            if (notes.Contains(from) || notes.Contains(to))
            {
                continue;
            }

            nodes.TryAdd(from, from);
            nodes.TryAdd(to, to);
            if (!arrow.Contains("hidden", StringComparison.OrdinalIgnoreCase))
            {
                var label = relation.Groups["label"].Value.Trim();
                edges.Add(Relation(from, to, ArrowStyle().Replace(arrow, string.Empty), label.Length == 0 ? null : label));
            }
        }

        if (nodes.Count == 0)
        {
            return false;
        }

        diagram = new GraphDiagram(true, Nodes(nodes), edges, GraphKind.Flow);
        return true;
    }

    private static bool TryParseState(List<string> statements, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(true, [], [], GraphKind.Flow);
        var nodes = new Dictionary<string, string>(StringComparer.Ordinal);
        var edges = new List<GraphEdge>();
        var scopes = new List<string>();
        foreach (var line in statements)
        {
            var transition = StateTransition().Match(line);
            if (transition.Success)
            {
                var reversed = transition.Groups["arrow"].Value.StartsWith('<');
                var source = transition.Groups[reversed ? "to" : "from"].Value;
                var target = transition.Groups[reversed ? "from" : "to"].Value;
                var scope = scopes.Count == 0 ? null : scopes[^1];
                var label = transition.Groups["label"].Value.Trim();
                edges.Add(new GraphEdge(
                    StateNode(source, scope, initial: true, nodes),
                    StateNode(target, scope, initial: false, nodes),
                    label.Length == 0 ? null : label));
                continue;
            }

            var declaration = StateDeclaration().Match(line);
            if (declaration.Success)
            {
                var (key, label) = Declared(declaration);
                nodes[key] = label;
                if (declaration.Groups["open"].Success)
                {
                    scopes.Add(key);
                }

                continue;
            }

            if (line == "}")
            {
                if (scopes.Count == 0)
                {
                    return false;
                }

                scopes.RemoveAt(scopes.Count - 1);
                continue;
            }

            if (line is "--" or "||")
            {
                continue;
            }

            var description = StateDescription().Match(line);
            if (!description.Success)
            {
                return false;
            }

            nodes.TryAdd(description.Groups["state"].Value, description.Groups["state"].Value);
        }

        if (edges.Count == 0)
        {
            return false;
        }

        diagram = new GraphDiagram(true, Nodes(nodes), edges, GraphKind.Flow);
        return true;
    }

    /// <summary>
    /// A state, or for <c>[*]</c> the initial or final pseudo-state of the enclosing composite state. Pseudo-state ids
    /// start with "[*]", which no state name can, so a state called "start" stays separate.
    /// </summary>
    private static string StateNode(string name, string? scope, bool initial, Dictionary<string, string> nodes)
    {
        if (name != "[*]")
        {
            nodes.TryAdd(name, name);
            return name;
        }

        var id = (initial ? "[*]start" : "[*]end") + (scope is null ? string.Empty : ":" + scope);
        nodes.TryAdd(id, initial ? "start" : "end");
        return id;
    }

    private static bool TryParseActivity(List<string> statements, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], []);
        var nodes = new List<GraphNode>();
        var edges = new List<GraphEdge>();
        string? previous = null;
        string? arrowLabel = null;
        var hasStep = false;
        StringBuilder? step = null;
        foreach (var statement in statements)
        {
            if (step is not null)
            {
                step.Append('\n').Append(statement);
                if (EndsActivityStep(statement))
                {
                    Add(step.ToString(1, step.Length - 2).Trim(), terminal: false);
                    step = null;
                }

                continue;
            }

            var line = ActivityColor().Replace(statement, string.Empty);
            if (line.StartsWith(':'))
            {
                hasStep = true;
                if (line.Length > 1 && EndsActivityStep(line))
                {
                    Add(line[1..^1].Trim(), terminal: false);
                }
                else
                {
                    step = new StringBuilder(line);
                }

                continue;
            }

            var keyword = line.ToLowerInvariant();
            if (keyword is "start" or "stop" or "end" or "kill" or "detach")
            {
                // Nothing follows a terminal node: the next step starts a new flow.
                Add(keyword, terminal: keyword != "start");
                continue;
            }

            var arrow = ActivityArrow().Match(line);
            if (!arrow.Success)
            {
                return false;
            }

            arrowLabel = arrow.Groups["label"].Value.Trim() is { Length: > 0 } text ? text : null;
        }

        if (step is not null || !hasStep)
        {
            return false;
        }

        diagram = new GraphDiagram(false, nodes, edges);
        return true;

        void Add(string label, bool terminal)
        {
            var id = "a" + nodes.Count.ToString(CultureInfo.InvariantCulture);
            nodes.Add(new GraphNode(id, label));
            if (previous is not null)
            {
                edges.Add(new GraphEdge(previous, id, arrowLabel));
            }

            arrowLabel = null;
            previous = terminal ? null : id;
        }
    }

    private static bool EndsActivityStep(string line) => line.Length > 0 && line[^1] is ';' or '|' or '<' or '>' or '/' or '\\' or ']' or '}';

    /// <summary>Key and label of a declaration: the alias names the element and the other name is shown.</summary>
    private static (string Key, string Label) Declared(Match declaration)
    {
        var quoted = declaration.Groups["qname"].Success;
        var name = quoted ? declaration.Groups["qname"].Value : declaration.Groups["name"].Value;
        if (declaration.Groups["qalias"].Success)
        {
            return quoted ? (declaration.Groups["qalias"].Value, name) : (name, declaration.Groups["qalias"].Value);
        }

        return declaration.Groups["alias"].Success ? (declaration.Groups["alias"].Value, name) : (name, name);
    }

    private static IEnumerable<string> NameList(string names)
        => names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool IsWrapped(string name)
        => name.Length >= 2 && (name[0], name[^1]) is ('[', ']') or ('(', ')') or (':', ':') or ('"', '"');

    /// <summary>Element name without the <c>[ ]</c>, <c>( )</c>, <c>: :</c> or quote delimiters.</summary>
    private static string ElementName(string name)
        => IsWrapped(name) ? name[1..^1].Trim() : name;

    private static string Unquote(string name)
        => name.Length >= 2 && name[0] == '"' && name[^1] == '"' ? name[1..^1] : name;

    private static List<GraphNode> Nodes(Dictionary<string, string> nodes)
        => nodes.Select(pair => new GraphNode(pair.Key, pair.Value)).ToList();

    /// <summary>Edge for a PlantUML relation token such as <c>&lt;|--</c> or <c>..&gt;</c>: the token is drawn, never printed.</summary>
    private static GraphEdge Relation(string from, string to, string arrow, string? label)
    {
        var head = arrow.Contains('>', StringComparison.Ordinal) || arrow.Contains('<', StringComparison.Ordinal);
        var style = arrow.Contains('.', StringComparison.Ordinal) || arrow.Contains('~', StringComparison.Ordinal)
            ? head ? EdgeStyle.DottedArrow : EdgeStyle.DottedLine
            : head ? EdgeStyle.Arrow : EdgeStyle.Line;
        return arrow.StartsWith('<') && !arrow.EndsWith('>')
            ? new GraphEdge(to, from, label, style)
            : new GraphEdge(from, to, label, style);
    }
}
