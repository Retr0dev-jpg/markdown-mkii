using MarkdownMkII.Core.Highlight;
using MarkdownMkII.Editor;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class HighlightSpansTests
{
    [Fact]
    public void AHugeTableBelowTheLargeFileThresholdIsNotPaintedSpanBySpan()
    {
        // 3,000 rows of 10 cells: about 33,000 pipe spans, while the document is far from 10,000 lines.
        var rows = Enumerable.Range(0, 3_000).Select(i => "| " + string.Join(" | ", Enumerable.Range(0, 10).Select(c => "r" + i + "c" + c)) + " |");
        var text = "# Data\n\n| " + string.Join(" | ", Enumerable.Range(0, 10).Select(c => "h" + c)) + " |\n|" + string.Concat(Enumerable.Repeat("---|", 10)) + "\n" + string.Join("\n", rows);

        var spans = HighlightSpans.ToPaint(text, largeFile: false);

        Assert.InRange(spans.Count, 1, HighlightSpans.MaxSpans);
        Assert.Contains(spans, span => span.Kind == MarkdownSpanKind.Heading);
    }

    [Fact]
    public void OrdinaryNotesKeepEverySpan()
    {
        const string text = "# Title\n\nSome **bold** and *italic* with `code` and a [link](x).";

        Assert.Equal(MarkdownSpanClassifier.Classify(text), HighlightSpans.ToPaint(text, largeFile: false));
    }
}
