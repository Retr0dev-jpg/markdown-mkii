using System.Globalization;
using System.Text;

namespace MarkdownMkII.Core.Text;

public sealed record GraphNode(string Id, string Label);

public sealed record GraphEdge(string From, string To, string? Label);

public sealed record GraphMessage(string From, string To, string Text, bool Dashed);

public enum GraphKind
{
    Flow,
    Sequence,
    Class
}

/// <summary>PlantUML or DOT diagram reduced to nodes and connections; drawn by MkMermaid through <see cref="ToMermaid"/>.</summary>
public sealed record GraphDiagram(
    bool Horizontal,
    IReadOnlyList<GraphNode> Nodes,
    IReadOnlyList<GraphEdge> Edges,
    GraphKind Kind = GraphKind.Flow,
    IReadOnlyList<GraphMessage>? Messages = null)
{
    public string ToMermaid()
    {
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var labels = new List<(string Id, string Label)>();
        string Id(string name, string? label = null)
        {
            if (!ids.TryGetValue(name, out var id))
            {
                id = (Kind == GraphKind.Sequence ? "p" : "n") + ids.Count.ToString(CultureInfo.InvariantCulture);
                ids[name] = id;
                labels.Add((id, label ?? name));
            }

            return id;
        }

        foreach (var node in Nodes)
        {
            Id(node.Id, node.Label);
        }

        var body = new StringBuilder();
        if (Kind == GraphKind.Sequence)
        {
            foreach (var message in Messages ?? [])
            {
                body.Append("    ").Append(Id(message.From)).Append(message.Dashed ? "-->>" : "->>").Append(Id(message.To))
                    .Append(": ").Append(Escape(message.Text)).Append('\n');
            }

            var head = new StringBuilder("sequenceDiagram\n");
            foreach (var (id, label) in labels)
            {
                head.Append("    participant ").Append(id).Append(" as ").Append(Escape(label)).Append('\n');
            }

            return head.Append(body).ToString();
        }

        foreach (var edge in Edges)
        {
            var from = Id(edge.From);
            var to = Id(edge.To);
            var label = edge.Label;
            var link = "-->";
            if (Kind == GraphKind.Class && label is not null && IsArrowToken(label))
            {
                // PlantUML class relations keep the arrow itself as the label: draw it instead of printing it.
                link = label.Contains('.', StringComparison.Ordinal) ? "-.->" : "-->";
                if (label.StartsWith('<') && !label.EndsWith('>'))
                {
                    (from, to) = (to, from);
                }

                if (!label.Contains('<') && !label.Contains('>'))
                {
                    link = link == "-->" ? "---" : "-.-";
                }

                label = null;
            }

            body.Append("    ").Append(from).Append(' ').Append(link);
            if (!string.IsNullOrWhiteSpace(label))
            {
                body.Append('|').Append(Escape(label)).Append('|');
            }

            body.Append(' ').Append(to).Append('\n');
        }

        var flow = new StringBuilder("flowchart ").Append(Horizontal ? "LR" : "TD").Append('\n');
        foreach (var (id, label) in labels)
        {
            flow.Append("    ").Append(id).Append("[\"").Append(Escape(label)).Append("\"]\n");
        }

        return flow.Append(body).ToString();
    }

    private static bool IsArrowToken(string label) => label.Length > 0 && label.All(c => c is '<' or '>' or '|' or '*' or 'o' or '.' or '-');

    /// <summary>Mermaid entity codes for everything that could be read as syntax, so labels stay literal.</summary>
    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var rune in text.ReplaceLineEndings(" ").EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune) || rune.Value is ' ' or '.' or ',' or '_' or '\'' or '!' or '?' or '(' or ')')
            {
                builder.Append(rune.ToString());
            }
            else
            {
                builder.Append('#').Append(rune.Value.ToString(CultureInfo.InvariantCulture)).Append(';');
            }
        }

        return builder.ToString();
    }
}
