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
}
