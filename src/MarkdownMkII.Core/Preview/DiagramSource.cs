using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Preview;

/// <summary>Which code fences are diagrams, for both the preview and the HTML export.</summary>
public static class DiagramSource
{
    /// <summary>Mermaid source for the fence, or null when it is ordinary code. PlantUML and DOT are converted.</summary>
    public static string? FromFence(string? language, string code)
    {
        if (Is(language, "mermaid"))
        {
            return code;
        }

        if ((Is(language, "plantuml") || Is(language, "uml") || code.StartsWith("@startuml", StringComparison.OrdinalIgnoreCase)) &&
            PlantUmlParser.TryParse(code, out var uml))
        {
            return uml.ToMermaid();
        }

        if ((Is(language, "dot") || Is(language, "graphviz")) && DotParser.TryParse(code, out var dot))
        {
            return dot.ToMermaid();
        }

        return null;
    }

    private static bool Is(string? language, string name) => string.Equals(language, name, StringComparison.OrdinalIgnoreCase);
}
