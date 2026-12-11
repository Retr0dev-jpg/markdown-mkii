using System.Text;
using MkMermaid;

namespace MarkdownMkII.Core.Text;

/// <summary>
/// Graphviz DOT subset: node, edge and attribute statements, edge chains, subgraphs and ports. Anything else
/// (HTML labels, string concatenation, malformed input) makes <see cref="TryParse"/> fail so the fence stays code.
/// </summary>
public static class DotParser
{
    public static bool TryParse(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], []);
        code ??= string.Empty;
        var tokens = code.Length > MermaidEngine.MaxSourceLength ? null : Tokenize(code);
        if (tokens is null)
        {
            return false;
        }

        var reader = new Reader(tokens);
        if (!reader.Graph() || reader.Labels.Count == 0)
        {
            return false;
        }

        var graph = new GraphDiagram(
            true,
            reader.Labels.Select(pair => new GraphNode(pair.Key, pair.Value)).ToList(),
            reader.Edges);
        if (!graph.FitsMermaid())
        {
            return false;
        }

        diagram = graph;
        return true;
    }

    private enum TokenKind
    {
        Id,
        Quoted,
        Symbol
    }

    private readonly record struct Token(TokenKind Kind, string Text);

    private static List<Token>? Tokenize(string code)
    {
        var tokens = new List<Token>();
        var lineStart = true;
        var i = 0;
        while (i < code.Length)
        {
            var c = code[i];
            var next = i + 1 < code.Length ? code[i + 1] : '\0';
            if (c == '\n')
            {
                lineStart = true;
                i++;
            }
            else if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if ((lineStart && c == '#') || (c == '/' && next == '/'))
            {
                // A line starting with '#' is C preprocessor output, which Graphviz discards.
                while (i < code.Length && code[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '/' && next == '*')
            {
                var end = code.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    return null;
                }

                i = end + 2;
            }
            else
            {
                lineStart = false;
                if (c == '"')
                {
                    var quoted = ReadQuoted(code, ref i);
                    if (quoted is null)
                    {
                        return null;
                    }

                    tokens.Add(new Token(TokenKind.Quoted, quoted));
                }
                else if (c == '-' && next is '>' or '-')
                {
                    tokens.Add(new Token(TokenKind.Symbol, code.Substring(i, 2)));
                    i += 2;
                }
                else if (c is '{' or '}' or '[' or ']' or ';' or ',' or '=' or ':')
                {
                    tokens.Add(new Token(TokenKind.Symbol, c.ToString()));
                    i++;
                }
                else if (IsIdChar(c) || char.IsAsciiDigit(c) || c == '.' || (c == '-' && (char.IsAsciiDigit(next) || next == '.')))
                {
                    var start = i;
                    var numeral = !IsIdChar(c);
                    i++;
                    while (i < code.Length && (numeral ? char.IsAsciiDigit(code[i]) || code[i] == '.' : IsIdChar(code[i]) || char.IsAsciiDigit(code[i])))
                    {
                        i++;
                    }

                    if (numeral && i < code.Length && IsIdChar(code[i]))
                    {
                        return null;
                    }

                    tokens.Add(new Token(TokenKind.Id, code[start..i]));
                }
                else
                {
                    return null;
                }
            }
        }

        return tokens;
    }

    private static bool IsIdChar(char c) => char.IsAsciiLetter(c) || c == '_' || c >= '\u0080';

    /// <summary>Double-quoted string from <paramref name="i"/>; <c>\"</c> and <c>\\</c> are unescaped, <c>\n</c>, <c>\l</c> and <c>\r</c> become line breaks.</summary>
    private static string? ReadQuoted(string code, ref int i)
    {
        var text = new StringBuilder();
        i++;
        while (i < code.Length)
        {
            var c = code[i];
            if (c == '"')
            {
                i++;
                return text.ToString();
            }

            if (c == '\\' && i + 1 < code.Length)
            {
                var escaped = code[i + 1];
                if (escaped is '"' or '\\')
                {
                    text.Append(escaped);
                }
                else if (escaped is 'n' or 'l' or 'r')
                {
                    text.Append('\n');
                }
                else if (escaped != '\n')
                {
                    // Backslash-newline continues the string; other escapes (\N, \G, ...) stay literal.
                    text.Append(c).Append(escaped);
                }

                i += 2;
                continue;
            }

            text.Append(c);
            i++;
        }

        return null;
    }

    private sealed class Reader(List<Token> tokens)
    {
        // Each nested subgraph recurses; without a cap a crafted fence overflows the stack, which cannot be caught.
        private const int MaxSubgraphDepth = 32;

        private readonly List<List<string>> subgraphs = [];
        private int position;

        /// <summary>Node ids in order of first mention, with their label.</summary>
        public Dictionary<string, string> Labels { get; } = new(StringComparer.Ordinal);

        public List<GraphEdge> Edges { get; } = [];

        public bool Graph()
        {
            if (IsKeyword("strict"))
            {
                position++;
            }

            if (!IsKeyword("digraph") && !IsKeyword("graph"))
            {
                return false;
            }

            position++;
            if (IsId())
            {
                position++;
            }

            return Take("{") && Statements() && Take("}") && position == tokens.Count;
        }

        private bool Statements()
        {
            while (position < tokens.Count && !Is("}"))
            {
                if (!Statement())
                {
                    return false;
                }

                if (Is(";"))
                {
                    position++;
                }
            }

            return true;
        }

        private bool Statement()
        {
            if (IsKeyword("graph") || IsKeyword("node") || IsKeyword("edge"))
            {
                position++;
                return Attributes(out _);
            }

            if (IsId() && Is("=", position + 1))
            {
                position += 2;
                return TakeId(out _);
            }

            var single = !IsKeyword("subgraph") && !Is("{");
            if (!Endpoint(out var first))
            {
                return false;
            }

            if (!Is("->") && !Is("--"))
            {
                if (!Is("["))
                {
                    return true;
                }

                if (!Attributes(out var nodeAttributes))
                {
                    return false;
                }

                if (single && nodeAttributes.TryGetValue("label", out var nodeLabel))
                {
                    Labels[first[0]] = nodeLabel;
                }

                return true;
            }

            var groups = new List<List<string>> { first };
            var undirected = new List<bool>();
            while (Is("->") || Is("--"))
            {
                undirected.Add(tokens[position].Text == "--");
                position++;
                if (!Endpoint(out var next))
                {
                    return false;
                }

                groups.Add(next);
            }

            string? label = null;
            if (Is("["))
            {
                if (!Attributes(out var edgeAttributes))
                {
                    return false;
                }

                label = edgeAttributes.GetValueOrDefault("label");
            }

            for (var i = 0; i < undirected.Count; i++)
            {
                // Subgraph endpoints multiply: check before expanding, since FitsMermaid would refuse the result anyway.
                if (Edges.Count + (long)groups[i].Count * groups[i + 1].Count > MermaidEngine.MaxConnections)
                {
                    return false;
                }

                foreach (var from in groups[i])
                {
                    foreach (var to in groups[i + 1])
                    {
                        Edges.Add(new GraphEdge(from, to, label, undirected[i] ? EdgeStyle.Line : EdgeStyle.Arrow));
                    }
                }
            }

            return true;
        }

        /// <summary>A node id (ports dropped) or a subgraph, which stands for every node mentioned in it.</summary>
        private bool Endpoint(out List<string> ids)
        {
            ids = [];
            if (IsKeyword("subgraph") || Is("{"))
            {
                if (subgraphs.Count >= MaxSubgraphDepth)
                {
                    return false;
                }

                if (IsKeyword("subgraph"))
                {
                    position++;
                    if (IsId())
                    {
                        position++;
                    }
                }

                subgraphs.Add([]);
                var ok = Take("{") && Statements() && Take("}");
                ids = subgraphs[^1].Distinct(StringComparer.Ordinal).ToList();
                subgraphs.RemoveAt(subgraphs.Count - 1);
                // The enclosing subgraph gets the nodes once here instead of every mention at every level.
                if (subgraphs.Count > 0)
                {
                    subgraphs[^1].AddRange(ids);
                }

                return ok;
            }

            if (!TakeId(out var id))
            {
                return false;
            }

            for (var port = 0; port < 2 && Is(":"); port++)
            {
                position++;
                if (!TakeId(out _))
                {
                    return false;
                }
            }

            if (Labels.TryAdd(id, id) && Labels.Count > MermaidEngine.MaxElements)
            {
                return false;
            }

            if (subgraphs.Count > 0)
            {
                subgraphs[^1].Add(id);
            }

            ids.Add(id);
            return true;
        }

        private bool Attributes(out Dictionary<string, string> attributes)
        {
            attributes = new Dictionary<string, string>(StringComparer.Ordinal);
            if (!Is("["))
            {
                return false;
            }

            while (Is("["))
            {
                position++;
                while (!Is("]"))
                {
                    if (!TakeId(out var key) || !Take("=") || !TakeId(out var value))
                    {
                        return false;
                    }

                    attributes[key] = value;
                    if (Is(",") || Is(";"))
                    {
                        position++;
                    }
                }

                position++;
            }

            return true;
        }

        private bool TakeId(out string id)
        {
            id = string.Empty;
            if (!IsId())
            {
                return false;
            }

            id = tokens[position].Text;
            position++;
            return true;
        }

        private bool Take(string symbol)
        {
            if (!Is(symbol))
            {
                return false;
            }

            position++;
            return true;
        }

        private bool Is(string symbol, int at = -1)
        {
            at = at < 0 ? position : at;
            return at < tokens.Count && tokens[at].Kind == TokenKind.Symbol && tokens[at].Text == symbol;
        }

        /// <summary>An id or quoted string; the keywords are reserved unless quoted.</summary>
        private bool IsId() =>
            position < tokens.Count &&
            (tokens[position].Kind == TokenKind.Quoted ||
             (tokens[position].Kind == TokenKind.Id && !IsReserved(tokens[position].Text)));

        private bool IsKeyword(string keyword) =>
            position < tokens.Count &&
            tokens[position].Kind == TokenKind.Id &&
            tokens[position].Text.Equals(keyword, StringComparison.OrdinalIgnoreCase);

        private static bool IsReserved(string text) =>
            text.Equals("node", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("edge", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("graph", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("digraph", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("subgraph", StringComparison.OrdinalIgnoreCase) ||
            text.Equals("strict", StringComparison.OrdinalIgnoreCase);
    }
}
