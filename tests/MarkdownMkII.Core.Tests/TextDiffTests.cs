using System.Diagnostics;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class TextDiffTests
{
    [Fact]
    public void Distant_Edits_In_A_Long_Note_Stay_Separate()
    {
        var left = Enumerable.Range(0, 1200).Select(i => "line " + i).ToArray();
        var right = left.ToArray();
        right[10] = "changed 10";
        right[1150] = "changed 1150";

        var diff = TextDiff.Lines(string.Join('\n', left), string.Join('\n', right));

        Assert.Equal(["line 10", "line 1150"], diff.Where(l => l.Kind == '-').Select(l => l.Text));
        Assert.Equal(["changed 10", "changed 1150"], diff.Where(l => l.Kind == '+').Select(l => l.Text));
        Assert.Equal(1198, diff.Count(l => l.Kind == ' '));
    }

    [Fact]
    public void Changed_Lines_List_Removals_First_With_Their_Positions()
    {
        var diff = TextDiff.Lines("a\nb\nc", "a\nx\ny\nc");
        Assert.Equal(
            [new DiffLine(' ', "a", 0, 0), new DiffLine('-', "b", 1, 1), new DiffLine('+', "x", 2, 1), new DiffLine('+', "y", 2, 2), new DiffLine(' ', "c", 2, 3)],
            diff);
    }

    [Fact]
    public void Identical_And_Empty_Texts()
    {
        Assert.Empty(TextDiff.Lines("", ""));
        Assert.All(TextDiff.Lines("a\nb", "a\nb"), line => Assert.Equal(' ', line.Kind));
        Assert.Equal([new DiffLine('+', "a", 0, 0)], TextDiff.Lines(null, "a"));
        Assert.Equal([new DiffLine('-', "a", 0, 0)], TextDiff.Lines("a", ""));
    }

    [Fact]
    public void Random_Edits_Rebuild_Both_Sides_With_A_Minimal_Script()
    {
        var random = new Random(1234);
        for (var round = 0; round < 300; round++)
        {
            var left = Enumerable.Range(0, random.Next(0, 40)).Select(_ => ((char)('a' + random.Next(4))).ToString()).ToArray();
            var right = Enumerable.Range(0, random.Next(0, 40)).Select(_ => ((char)('a' + random.Next(4))).ToString()).ToArray();
            var diff = TextDiff.Lines(string.Join('\n', left), string.Join('\n', right));

            Assert.Equal(left, diff.Where(l => l.Kind != '+').Select(l => l.Text));
            Assert.Equal(right, diff.Where(l => l.Kind != '-').Select(l => l.Text));
            Assert.Equal(LcsLength(left, right), diff.Count(l => l.Kind == ' '));
            foreach (var line in diff)
            {
                if (line.Kind != '+')
                {
                    Assert.Equal(left[line.LeftLine], line.Text);
                }

                if (line.Kind != '-')
                {
                    Assert.Equal(right[line.RightLine], line.Text);
                }
            }
        }
    }

    [Fact]
    public void Unrelated_Large_Texts_Finish_Quickly()
    {
        var left = string.Join('\n', Enumerable.Range(0, 20_000).Select(i => "left " + i));
        var right = string.Join('\n', Enumerable.Range(0, 20_000).Select(i => "right " + i));
        var clock = Stopwatch.StartNew();
        var diff = TextDiff.Lines(left, right);
        clock.Stop();
        Assert.Equal(40_000, diff.Count);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), clock.Elapsed.ToString());
    }

    private static int LcsLength(string[] a, string[] b)
    {
        var dp = new int[a.Length + 1, b.Length + 1];
        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                dp[i, j] = a[i - 1] == b[j - 1] ? dp[i - 1, j - 1] + 1 : Math.Max(dp[i - 1, j], dp[i, j - 1]);
            }
        }

        return dp[a.Length, b.Length];
    }
}
