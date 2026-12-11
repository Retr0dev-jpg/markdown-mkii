using Markdig.Syntax;
using MarkdownMkII.Core.Highlight;

namespace MarkdownMkII.Editor;

/// <summary>Spans one highlight pass paints: each is a RichEdit range call on the UI thread after every edit.</summary>
public static class HighlightSpans
{
    public const int MaxSpans = 20_000;

    /// <summary>Above <see cref="MaxSpans"/> the reduced large-file classification applies, still capped.</summary>
    public static IReadOnlyList<MarkdownSpan> ToPaint(string text, bool largeFile, MarkdownDocument? syntax = null)
    {
        var spans = Classify(text, largeFile, syntax);
        if (spans.Count > MaxSpans && !largeFile)
        {
            spans = Classify(text, largeFile: true, syntax);
        }

        return spans.Count > MaxSpans ? spans.Take(MaxSpans).ToArray() : spans;
    }

    private static IReadOnlyList<MarkdownSpan> Classify(string text, bool largeFile, MarkdownDocument? syntax) =>
        syntax is null ? MarkdownSpanClassifier.Classify(text, largeFile) : MarkdownSpanClassifier.Classify(syntax, text, largeFile);
}
