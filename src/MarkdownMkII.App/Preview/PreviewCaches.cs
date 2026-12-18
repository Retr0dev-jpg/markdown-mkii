using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Preview;

/// <summary>Every in-memory cache keyed by note content (formulas, diagrams, label metrics) or read from local files (headings).</summary>
internal static class PreviewCaches
{
    public static void Clear()
    {
        RenderCache.Clear();
        DiagramView.Clear();
        XamlTextMeasurer.Clear();
        WikiIndex.ClearHeadingCache();
    }
}
