using MarkdownMkII.Core.Highlight;

namespace MarkdownMkII.Core.Tests;

public class MarkdownSpanClassifierTests
{
    private static List<MarkdownSpan> Spans(string markdown, MarkdownSpanKind kind)
        => MarkdownSpanClassifier.Classify(markdown).Where(span => span.Kind == kind).ToList();

    private static List<(int Start, int Length)> Ranges(string markdown, MarkdownSpanKind kind)
        => Spans(markdown, kind).Select(span => (span.Start, span.Length)).ToList();

    [Theory]
    [InlineData("```bash\nps aux | grep x | wc -l\n```\n")]
    [InlineData("$$\n|x| + |y|\n$$\n")]
    [InlineData("Shell: a | b | c\n")]
    public void Pipes_Outside_Tables_Are_Not_Table_Pipes(string markdown)
        => Assert.Empty(Spans(markdown, MarkdownSpanKind.TablePipe));

    [Fact]
    public void Every_Delimiter_Of_A_Table_Is_A_Table_Pipe_But_Not_Pipes_In_Code_Or_Math()
    {
        const string markdown = "| a | b |\n|---|---|\n| `x\\|y` | $|z|$ |\n";
        var pipes = Spans(markdown, MarkdownSpanKind.TablePipe).Select(span => span.Start).ToList();

        var expected = new List<int>();
        for (var i = 0; i < markdown.Length; i++)
        {
            if (markdown[i] == '|')
            {
                expected.Add(i);
            }
        }

        var code = markdown.IndexOf('`');
        var math = markdown.IndexOf('$');
        expected.RemoveAll(i => i > code && i < markdown.IndexOf('`', code + 1) || i > math && i < markdown.LastIndexOf('$'));
        Assert.Equal(expected, pipes);
    }

    [Theory]
    [InlineData("```bash\nif [[ -f \"$f\" ]]; then\n  echo ok\nfi\n```\n")]
    [InlineData("`[[not a link]]`\n")]
    public void Double_Brackets_In_Code_Are_Not_Wikilinks(string markdown)
        => Assert.Empty(Spans(markdown, MarkdownSpanKind.WikiLink));

    [Fact]
    public void A_Wikilink_Gets_One_Span()
    {
        var spans = MarkdownSpanClassifier.Classify("See [[notes]] and ![[pic.png]] here").Where(span => span.Start >= 4).ToList();

        Assert.Equal([(4, 9), (18, 12)], spans.Where(span => span.Kind == MarkdownSpanKind.WikiLink).Select(span => (span.Start, span.Length)));
        Assert.DoesNotContain(spans, span => span.Kind is MarkdownSpanKind.Link or MarkdownSpanKind.Image);
    }

    [Fact]
    public void Links_In_Front_Matter_Are_Highlighted_Over_It()
    {
        const string markdown = "---\nup: \"[[Plan]]\"\nsource: \"[spec](spec.md)\"\n---\n# Notes\n";
        var spans = MarkdownSpanClassifier.Classify(markdown).ToList();

        Assert.Equal([(markdown.IndexOf("[[", StringComparison.Ordinal), 8)], Ranges(markdown, MarkdownSpanKind.WikiLink));
        Assert.Equal([(markdown.IndexOf("[spec]", StringComparison.Ordinal), 15)], Ranges(markdown, MarkdownSpanKind.Link));
        Assert.True(spans.FindIndex(span => span.Kind == MarkdownSpanKind.FrontMatter) < spans.FindIndex(span => span.Kind == MarkdownSpanKind.WikiLink));
    }

    [Fact]
    public void Every_List_Item_Marker_Is_Highlighted()
    {
        Assert.Equal([(0, 1), (4, 1), (8, 1)], Ranges("- a\n- b\n- c", MarkdownSpanKind.ListMarker));
        Assert.Equal([(0, 3), (6, 3)], Ranges("10. x\n11. y", MarkdownSpanKind.ListMarker));
        Assert.Equal([(0, 2), (7, 2)], Ranges("1) one\n2) two", MarkdownSpanKind.ListMarker));
        Assert.Equal([(0, 1), (6, 1)], Ranges("- a\n  - b", MarkdownSpanKind.ListMarker));
    }

    [Fact]
    public void Every_Quote_Marker_Is_Highlighted()
    {
        Assert.Equal([(0, 1), (6, 1)], Ranges("> one\n> two", MarkdownSpanKind.Quote));
        Assert.Equal([(0, 1), (2, 1), (6, 1), (8, 1)], Ranges("> > x\n> > y", MarkdownSpanKind.Quote));
        Assert.Equal([(0, 1)], Ranges("> a\nb", MarkdownSpanKind.Quote));
        Assert.Equal([(0, 1), (7, 1)], Ranges("> one\r\n> two", MarkdownSpanKind.Quote));
        Assert.Equal([(2, 1), (8, 1)], Ranges("- > a\n  > b", MarkdownSpanKind.Quote));
    }

    [Fact]
    public void Task_Markers_Are_Highlighted()
        => Assert.Equal([(2, 3)], Ranges("- [ ] task", MarkdownSpanKind.TaskMarker));

    [Fact]
    public void Spans_Sharing_A_Start_Are_Ordered_Outer_First()
    {
        // Many setext headings opening with a bold word: enough spans for an unstable sort to reorder equal starts.
        var markdown = string.Concat(Enumerable.Repeat("**Release** notes\n=========\n\n", 40));
        var spans = MarkdownSpanClassifier.Classify(markdown);

        for (var i = 1; i < spans.Count; i++)
        {
            Assert.True(spans[i - 1].Start < spans[i].Start || spans[i - 1].Start == spans[i].Start && spans[i - 1].Length >= spans[i].Length,
                $"{spans[i - 1]} before {spans[i]}");
        }

        Assert.Equal(40, spans.Count(span => span.Kind == MarkdownSpanKind.Strong));
    }

    [Fact]
    public void Large_Files_Get_Only_Block_Spans()
    {
        const string markdown = "---\na: 1\n---\n# Title\n\n- **item** [[link]]\n\n> quote\n\n| a | b |\n|---|---|\n\n```\ncode\n```\n\n$$\nx\n$$\n\n---\n";
        var kinds = MarkdownSpanClassifier.Classify(markdown, largeFile: true).Select(span => span.Kind).ToHashSet();

        Assert.Equal([MarkdownSpanKind.Heading, MarkdownSpanKind.CodeFence, MarkdownSpanKind.FrontMatter, MarkdownSpanKind.ThematicBreak, MarkdownSpanKind.Math], kinds.Order());
    }
}
