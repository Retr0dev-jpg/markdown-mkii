namespace MarkdownMkII.Core.Text;

public readonly record struct DiffLine(char Kind, string Text, int LeftLine, int RightLine);

/// <summary>Line diff with Myers' O(ND) algorithm in linear space (the bisection of diff-match-patch).</summary>
public static class TextDiff
{
    // Beyond this search depth a region is shown as replaced, which bounds the time spent on a full rewrite.
    private const int MaxDepth = 2000;

    public static IReadOnlyList<DiffLine> Lines(string? left, string right)
    {
        var a = Split(left);
        var b = Split(right);
        if (a.Length == 0 && b.Length == 0)
        {
            return [];
        }

        // Lines become numbers, so the search compares integers.
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var x = Array.ConvertAll(a, line => ids.TryGetValue(line, out var id) ? id : ids[line] = ids.Count);
        var y = Array.ConvertAll(b, line => ids.TryGetValue(line, out var id) ? id : ids[line] = ids.Count);
        var runs = new List<Run>();
        Diff(x, 0, x.Length, y, 0, y.Length, runs);
        return Build(a, b, runs);
    }

    private static void Diff(int[] x, int xStart, int xEnd, int[] y, int yStart, int yEnd, List<Run> runs)
    {
        var prefix = 0;
        while (xStart + prefix < xEnd && yStart + prefix < yEnd && x[xStart + prefix] == y[yStart + prefix])
        {
            prefix++;
        }

        Add(runs, Kind.Equal, prefix);
        xStart += prefix;
        yStart += prefix;
        var suffix = 0;
        while (xEnd - suffix > xStart && yEnd - suffix > yStart && x[xEnd - suffix - 1] == y[yEnd - suffix - 1])
        {
            suffix++;
        }

        xEnd -= suffix;
        yEnd -= suffix;
        if (xStart == xEnd || yStart == yEnd)
        {
            Add(runs, Kind.Delete, xEnd - xStart);
            Add(runs, Kind.Insert, yEnd - yStart);
        }
        else
        {
            Bisect(x, xStart, xEnd, y, yStart, yEnd, runs);
        }

        Add(runs, Kind.Equal, suffix);
    }

    /// <summary>Finds the middle of a shortest edit path from both ends and diffs the two halves.</summary>
    private static void Bisect(int[] x, int xStart, int xEnd, int[] y, int yStart, int yEnd, List<Run> runs)
    {
        var n = xEnd - xStart;
        var m = yEnd - yStart;
        var maxD = (n + m + 1) / 2;
        var offset = maxD;
        var length = 2 * maxD + 2;
        var forward = new int[length];
        var backward = new int[length];
        Array.Fill(forward, -1);
        Array.Fill(backward, -1);
        forward[offset + 1] = 0;
        backward[offset + 1] = 0;
        var delta = n - m;
        var front = delta % 2 != 0;
        int k1Start = 0, k1End = 0, k2Start = 0, k2End = 0;
        for (var d = 0; d < Math.Min(maxD, MaxDepth); d++)
        {
            for (var k1 = -d + k1Start; k1 <= d - k1End; k1 += 2)
            {
                var k1Offset = offset + k1;
                var x1 = k1 == -d || (k1 != d && forward[k1Offset - 1] < forward[k1Offset + 1])
                    ? forward[k1Offset + 1]
                    : forward[k1Offset - 1] + 1;
                var y1 = x1 - k1;
                while (x1 < n && y1 < m && x[xStart + x1] == y[yStart + y1])
                {
                    x1++;
                    y1++;
                }

                forward[k1Offset] = x1;
                if (x1 > n)
                {
                    k1End += 2;
                }
                else if (y1 > m)
                {
                    k1Start += 2;
                }
                else if (front)
                {
                    var k2Offset = offset + delta - k1;
                    if (k2Offset >= 0 && k2Offset < length && backward[k2Offset] != -1 && x1 >= n - backward[k2Offset])
                    {
                        Split(x, xStart, xEnd, y, yStart, yEnd, x1, y1, runs);
                        return;
                    }
                }
            }

            for (var k2 = -d + k2Start; k2 <= d - k2End; k2 += 2)
            {
                var k2Offset = offset + k2;
                var x2 = k2 == -d || (k2 != d && backward[k2Offset - 1] < backward[k2Offset + 1])
                    ? backward[k2Offset + 1]
                    : backward[k2Offset - 1] + 1;
                var y2 = x2 - k2;
                while (x2 < n && y2 < m && x[xEnd - x2 - 1] == y[yEnd - y2 - 1])
                {
                    x2++;
                    y2++;
                }

                backward[k2Offset] = x2;
                if (x2 > n)
                {
                    k2End += 2;
                }
                else if (y2 > m)
                {
                    k2Start += 2;
                }
                else if (!front)
                {
                    var k1Offset = offset + delta - k2;
                    if (k1Offset >= 0 && k1Offset < length && forward[k1Offset] != -1)
                    {
                        var x1 = forward[k1Offset];
                        var y1 = offset + x1 - k1Offset;
                        if (x1 >= n - x2)
                        {
                            Split(x, xStart, xEnd, y, yStart, yEnd, x1, y1, runs);
                            return;
                        }
                    }
                }
            }
        }

        // No common line, or more changes than the search depth allows.
        Add(runs, Kind.Delete, n);
        Add(runs, Kind.Insert, m);
    }

    private static void Split(int[] x, int xStart, int xEnd, int[] y, int yStart, int yEnd, int xMiddle, int yMiddle, List<Run> runs)
    {
        Diff(x, xStart, xStart + xMiddle, y, yStart, yStart + yMiddle, runs);
        Diff(x, xStart + xMiddle, xEnd, y, yStart + yMiddle, yEnd, runs);
    }

    private static void Add(List<Run> runs, Kind kind, int count)
    {
        if (count <= 0)
        {
            return;
        }

        if (runs.Count > 0 && runs[^1].Kind == kind)
        {
            runs[^1] = runs[^1] with { Count = runs[^1].Count + count };
        }
        else
        {
            runs.Add(new Run(kind, count));
        }
    }

    /// <summary>Lists each block of changes as its removed lines, then its added lines.</summary>
    private static List<DiffLine> Build(string[] a, string[] b, List<Run> runs)
    {
        var result = new List<DiffLine>(a.Length + b.Length);
        int i = 0, j = 0, removed = 0, added = 0;
        void Flush()
        {
            for (var t = 0; t < removed; t++)
            {
                result.Add(new DiffLine('-', a[i + t], i + t, j));
            }

            i += removed;
            for (var t = 0; t < added; t++)
            {
                result.Add(new DiffLine('+', b[j + t], i, j + t));
            }

            j += added;
            removed = added = 0;
        }

        foreach (var run in runs)
        {
            switch (run.Kind)
            {
                case Kind.Delete:
                    removed += run.Count;
                    break;
                case Kind.Insert:
                    added += run.Count;
                    break;
                default:
                    Flush();
                    for (var t = 0; t < run.Count; t++, i++, j++)
                    {
                        result.Add(new DiffLine(' ', a[i], i, j));
                    }

                    break;
            }
        }

        Flush();
        return result;
    }

    private static string[] Split(string? text)
        => string.IsNullOrEmpty(text) ? [] : TextFileCodec.NormalizeNewlines(text).Split('\n');

    private enum Kind
    {
        Equal,
        Delete,
        Insert
    }

    private readonly record struct Run(Kind Kind, int Count);
}
