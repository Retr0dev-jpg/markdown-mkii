using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Preview;

/// <summary>Which code fences are diagrams, for both the preview and the HTML export.</summary>
public static class DiagramSource
{
    /// <summary>Mermaid source for the fence, or null when it is ordinary code. PlantUML and DOT are converted.</summary>
    public static string? FromFence(string? language, string code) => FromFence(language, code, cached: false);

    /// <param name="cached">
    /// Keeps PlantUML and DOT conversions in <see cref="RenderCache"/>, for the preview. The export converts without it,
    /// since it can still be running after a lock has cleared that cache.
    /// </param>
    internal static string? FromFence(string? language, string code, bool cached)
    {
        if (Is(language, "mermaid"))
        {
            return code;
        }

        if (!IsPlantUml(language, code) && !IsDot(language))
        {
            return null;
        }

        return cached ? RenderCache.Conversion(language, code, Convert) : Convert(language, code);
    }

    private static string? Convert(string? language, string code)
    {
        // The converters reject the input they know to be bad; a failure they missed keeps the fence as code too.
        try
        {
            if (IsPlantUml(language, code) && PlantUmlParser.TryParse(code, out var uml))
            {
                return uml.ToMermaid();
            }

            return IsDot(language) && DotParser.TryParse(code, out var dot) ? dot.ToMermaid() : null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    private static bool IsPlantUml(string? language, string code)
        => Is(language, "plantuml") || Is(language, "uml") || code.StartsWith("@startuml", StringComparison.OrdinalIgnoreCase);

    private static bool IsDot(string? language) => Is(language, "dot") || Is(language, "graphviz");

    private static bool Is(string? language, string name) => string.Equals(language, name, StringComparison.OrdinalIgnoreCase);
}
