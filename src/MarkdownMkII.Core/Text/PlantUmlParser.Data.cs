using System.Globalization;
using System.Text;
using System.Text.Json;

namespace MarkdownMkII.Core.Text;

public static partial class PlantUmlParser
{
    private static bool TryParseJson(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Flow);
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(JsonBody(code), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException)
        {
            // ArgumentException: the text holds invalid UTF-16 (a lone surrogate), which cannot be transcoded.
            return false;
        }

        using (doc)
        {
            var nodes = new List<GraphNode>();
            var edges = new List<GraphEdge>();
            var index = 0;
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in root.EnumerateObject())
                {
                    WalkProperty(prop, null, nodes, edges, ref index);
                }
            }
            else if (root.ValueKind == JsonValueKind.Array)
            {
                var itemIndex = 0;
                foreach (var item in root.EnumerateArray())
                {
                    WalkJson(item, null, ItemLabel(item, itemIndex++), nodes, edges, ref index);
                }
            }
            else
            {
                WalkJson(root, null, JsonPrimitive(root), nodes, edges, ref index);
            }

            if (nodes.Count == 0)
            {
                return false;
            }

            diagram = new GraphDiagram(false, nodes, edges, GraphKind.Flow);
            return true;
        }
    }

    /// <summary>The JSON value of a @startjson block: what is left without the directives, #highlight lines and style blocks.</summary>
    private static string JsonBody(string code)
    {
        var body = new StringBuilder();
        var inStyle = false;
        foreach (var raw in Split(code))
        {
            var line = raw.Trim();
            if (inStyle || line.StartsWith("<style>", StringComparison.OrdinalIgnoreCase))
            {
                inStyle = !line.Contains("</style>", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!line.StartsWith("@start", StringComparison.OrdinalIgnoreCase) &&
                !line.StartsWith("@end", StringComparison.OrdinalIgnoreCase) &&
                !line.StartsWith("#highlight", StringComparison.OrdinalIgnoreCase))
            {
                body.Append(raw).Append('\n');
            }
        }

        return body.ToString();
    }

    private static string ItemLabel(JsonElement item, int index)
        => item.ValueKind is JsonValueKind.Object or JsonValueKind.Array
            ? "[" + index.ToString(CultureInfo.InvariantCulture) + "]"
            : JsonPrimitive(item);

    private static void WalkJson(
        JsonElement element,
        string? parentId,
        string label,
        List<GraphNode> nodes,
        List<GraphEdge> edges,
        ref int index)
    {
        var id = "j" + index.ToString(CultureInfo.InvariantCulture);
        index++;
        if (element.ValueKind == JsonValueKind.Object)
        {
            nodes.Add(new GraphNode(id, label));
            if (parentId is not null)
            {
                edges.Add(new GraphEdge(parentId, id, null));
            }

            foreach (var prop in element.EnumerateObject())
            {
                WalkProperty(prop, id, nodes, edges, ref index);
            }

            return;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            nodes.Add(new GraphNode(id, label));
            if (parentId is not null)
            {
                edges.Add(new GraphEdge(parentId, id, null));
            }

            var itemIndex = 0;
            foreach (var item in element.EnumerateArray())
            {
                WalkJson(item, id, ItemLabel(item, itemIndex++), nodes, edges, ref index);
            }

            return;
        }

        nodes.Add(new GraphNode(id, label.Length > 0 ? label : JsonPrimitive(element)));
        if (parentId is not null)
        {
            edges.Add(new GraphEdge(parentId, id, null));
        }
    }

    /// <summary>A property: objects and arrays become a subtree named after the key, values a "key: value" node.</summary>
    private static void WalkProperty(JsonProperty prop, string? parentId, List<GraphNode> nodes, List<GraphEdge> edges, ref int index)
    {
        if (prop.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
        {
            WalkJson(prop.Value, parentId, prop.Name, nodes, edges, ref index);
            return;
        }

        var id = "j" + index.ToString(CultureInfo.InvariantCulture);
        index++;
        nodes.Add(new GraphNode(id, prop.Name + ": " + JsonPrimitive(prop.Value)));
        if (parentId is not null)
        {
            edges.Add(new GraphEdge(parentId, id, null));
        }
    }

    private static string JsonPrimitive(JsonElement element)
        => element.ValueKind switch
        {
            JsonValueKind.String => element.GetString() ?? string.Empty,
            JsonValueKind.Number => element.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Null => "null",
            _ => element.GetRawText()
        };

    private static bool TryParseYaml(string code, out GraphDiagram diagram)
    {
        diagram = new GraphDiagram(false, [], [], GraphKind.Flow);
        var nodes = new List<GraphNode>();
        var edges = new List<GraphEdge>();
        var stack = new List<(int Indent, string Id)>();
        var index = 0;
        foreach (var raw in Split(code))
        {
            if (raw.Length == 0)
            {
                continue;
            }

            var indent = 0;
            while (indent < raw.Length && (raw[indent] == ' ' || raw[indent] == '\t'))
            {
                indent++;
            }

            var line = raw.Trim();
            if (line.Length == 0 ||
                line.StartsWith("#", StringComparison.Ordinal) ||
                line.StartsWith("@startyaml", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@endyaml", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim().Trim('"', '\'');
            if (key.Length == 0)
            {
                continue;
            }

            var label = value.Length == 0 ? key : key + ": " + value;
            var id = "y" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            index++;
            nodes.Add(new GraphNode(id, label));
            while (stack.Count > 0 && stack[^1].Indent >= indent)
            {
                stack.RemoveAt(stack.Count - 1);
            }

            if (stack.Count > 0)
            {
                edges.Add(new GraphEdge(stack[^1].Id, id, null));
            }

            stack.Add((indent, id));
        }

        if (nodes.Count == 0)
        {
            return false;
        }

        diagram = new GraphDiagram(false, nodes, edges, GraphKind.Flow);
        return true;
    }

    private static bool TryParseMindmap(string code, out GraphDiagram diagram)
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
                line.StartsWith("@startmindmap", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("@endmindmap", StringComparison.OrdinalIgnoreCase) ||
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

            var id = "m" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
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
}
