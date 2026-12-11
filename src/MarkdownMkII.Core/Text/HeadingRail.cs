namespace MarkdownMkII.Core.Text;

public sealed record HeadingRailMark(
    int Line,
    int Level,
    string Title,
    double Top,
    double Height,
    bool Current);

public static class HeadingRail
{
    public static IReadOnlyList<HeadingRailMark> Plan(
        IReadOnlyList<OutlineNode> outline,
        int lineCount,
        double height,
        int currentLine = 0,
        int maxMarks = 24)
    {
        if (outline is null || outline.Count == 0 || lineCount <= 0 || height <= 0)
        {
            return [];
        }

        maxMarks = Math.Clamp(maxMarks, 4, 80);
        var span = Math.Max(1, lineCount);
        var marks = new List<HeadingRailMark>(outline.Count);
        foreach (var node in outline)
        {
            var lines = Math.Max(1, node.SourceEndLine - node.SourceLine + 1);
            var top = node.SourceLine / (double)span * height;
            var markHeight = Math.Max(3, lines / (double)span * height);
            var current = currentLine >= node.SourceLine && currentLine <= node.SourceEndLine;
            marks.Add(new HeadingRailMark(node.SourceLine, node.Level, node.Title, top, markHeight, current));
        }

        if (marks.Count <= maxMarks)
        {
            return marks;
        }

        var candidates = marks.Where(mark => mark.Level <= 2).ToList();
        if (candidates.Count == 0)
        {
            candidates = marks;
        }

        if (candidates.Count <= maxMarks)
        {
            return candidates;
        }

        // Spread the marks from the first heading to the last, then keep the one for the caret's section.
        var picked = new SortedSet<int>(Enumerable.Range(0, maxMarks)
            .Select(i => (int)Math.Round(i * (candidates.Count - 1) / (double)(maxMarks - 1))));
        var caret = candidates.FindLastIndex(mark => mark.Current);
        if (caret >= 0 && !picked.Contains(caret))
        {
            picked.Remove(picked.MinBy(index => Math.Abs(index - caret)));
            picked.Add(caret);
        }

        return picked.Select(index => candidates[index]).ToList();
    }
}
