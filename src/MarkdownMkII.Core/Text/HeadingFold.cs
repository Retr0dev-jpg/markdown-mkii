namespace MarkdownMkII.Core.Text;

public static class HeadingFold
{
    public static bool HasBody(OutlineNode node)
        => node.SourceEndLine > node.TitleEndLine;

    public static IReadOnlyList<OutlineNode> Visible(
        IReadOnlyList<OutlineNode> outline,
        IReadOnlyCollection<int>? foldedStarts)
    {
        if (outline is null || outline.Count == 0)
        {
            return [];
        }

        if (foldedStarts is null || foldedStarts.Count == 0)
        {
            return outline;
        }

        var hidden = new HashSet<int>();
        foreach (var node in outline)
        {
            if (!foldedStarts.Contains(node.SourceLine))
            {
                continue;
            }

            for (var line = node.TitleEndLine + 1; line <= node.SourceEndLine; line++)
            {
                hidden.Add(line);
            }
        }

        return outline.Where(node => !hidden.Contains(node.SourceLine)).ToList();
    }

    public static OutlineNode? NodeAt(IReadOnlyList<OutlineNode> outline, int line)
    {
        if (outline is null || outline.Count == 0)
        {
            return null;
        }

        OutlineNode? exact = null;
        OutlineNode? enclosing = null;
        foreach (var node in outline)
        {
            if (node.SourceLine == line)
            {
                exact = node;
                break;
            }

            if (line < node.SourceLine || line > node.SourceEndLine)
            {
                continue;
            }

            if (enclosing is null || node.Level >= enclosing.Level)
            {
                enclosing = node;
            }
        }

        return exact ?? enclosing;
    }

    public static bool Toggle(ISet<int> foldedStarts, IReadOnlyList<OutlineNode> outline, int line)
    {
        var node = NodeAt(outline, line);
        return node is not null && HasBody(node) && Flip(foldedStarts, node.SourceLine);
    }

    /// <summary>
    /// Toggles the heading that starts on <paramref name="line"/>, else the innermost code fence or list item
    /// around it, else the section around it.
    /// </summary>
    public static bool ToggleAt(ISet<int> foldedStarts, IReadOnlyList<OutlineNode> outline, string text, int line)
    {
        if (outline?.FirstOrDefault(node => node.SourceLine == line && HasBody(node)) is { } heading)
        {
            return Flip(foldedStarts, heading.SourceLine);
        }

        var map = new LineMap(text ?? string.Empty);
        if (FenceFold.Innermost(FenceFold.Ranges(map).Concat(ListFold.Ranges(map)), line) is { } block)
        {
            return Flip(foldedStarts, block.StartLine);
        }

        return Toggle(foldedStarts, outline ?? [], line);
    }

    private static bool Flip(ISet<int> foldedStarts, int start)
    {
        if (!foldedStarts.Add(start))
        {
            foldedStarts.Remove(start);
        }

        return true;
    }

    public static void FoldAll(ISet<int> foldedStarts, IReadOnlyList<OutlineNode> outline, string? text = null)
    {
        foreach (var node in outline)
        {
            if (HasBody(node))
            {
                foldedStarts.Add(node.SourceLine);
            }
        }

        if (text is not null)
        {
            foreach (var start in FenceFold.Starts(text))
            {
                foldedStarts.Add(start);
            }

            foreach (var start in ListFold.Starts(text))
            {
                foldedStarts.Add(start);
            }
        }
    }

    public static void UnfoldAll(ISet<int> foldedStarts) => foldedStarts.Clear();

    /// <summary>
    /// Moves fold starts across an edit from <paramref name="oldText"/> to <paramref name="newText"/>, so each fold
    /// stays on the line it was on; a fold whose start line the edit replaced is dropped.
    /// </summary>
    public static void Remap(ISet<int> foldedStarts, string oldText, string newText)
    {
        if (foldedStarts.Count == 0)
        {
            return;
        }

        oldText ??= string.Empty;
        newText ??= string.Empty;
        var limit = Math.Min(oldText.Length, newText.Length);
        var prefix = 0;
        while (prefix < limit && oldText[prefix] == newText[prefix])
        {
            prefix++;
        }

        var suffix = 0;
        while (suffix < limit - prefix && oldText[^(suffix + 1)] == newText[^(suffix + 1)])
        {
            suffix++;
        }

        var oldMap = new LineMap(oldText);
        var shift = new LineMap(newText).LineCount - oldMap.LineCount;
        var editEnd = oldText.Length - suffix;
        var moved = new List<int>(foldedStarts.Count);
        foreach (var line in foldedStarts)
        {
            if (line < 0 || line >= oldMap.LineCount)
            {
                continue;
            }

            // Lines before the edit keep their number; lines after it move by the lines it added or removed.
            var offset = oldMap.OffsetOfLine(line);
            if (offset < prefix)
            {
                moved.Add(line);
            }
            else if (offset >= editEnd)
            {
                moved.Add(line + shift);
            }
        }

        foldedStarts.Clear();
        foldedStarts.UnionWith(moved);
    }

    /// <summary>Checks one line; to filter many lines, build <see cref="HiddenLines"/> once instead.</summary>
    public static bool IsLineHidden(
        IReadOnlyList<OutlineNode> outline,
        IReadOnlyCollection<int>? foldedStarts,
        int line,
        string? text = null)
        => FoldedRanges(text is null ? null : new LineMap(text), outline, foldedStarts)
            .Any(range => line > range.StartLine && line <= range.EndLine);

    /// <summary>
    /// Unfolds every heading, code fence and list item fold that hides <paramref name="line"/>; false when none does.
    /// </summary>
    public static bool Reveal(ISet<int> foldedStarts, IReadOnlyList<OutlineNode> outline, string text, int line)
    {
        if (foldedStarts.Count == 0)
        {
            return false;
        }

        var hiding = new List<int>();
        foreach (var node in outline ?? [])
        {
            if (HasBody(node) && foldedStarts.Contains(node.SourceLine) && line > node.TitleEndLine && line <= node.SourceEndLine)
            {
                hiding.Add(node.SourceLine);
            }
        }

        var map = new LineMap(text ?? string.Empty);
        foreach (var range in FenceFold.Ranges(map).Concat(ListFold.Ranges(map)))
        {
            if (foldedStarts.Contains(range.StartLine) && line > range.StartLine && line <= range.EndLine)
            {
                hiding.Add(range.StartLine);
            }
        }

        foreach (var start in hiding)
        {
            foldedStarts.Remove(start);
        }

        return hiding.Count > 0;
    }

    /// <summary>Marks every line of <paramref name="text"/> that a fold hides.</summary>
    public static bool[] HiddenLines(
        string text,
        IReadOnlyList<OutlineNode> outline,
        IReadOnlyCollection<int>? foldedStarts)
    {
        var map = new LineMap(text ?? string.Empty);
        var changes = new int[map.LineCount + 1];
        foreach (var range in FoldedRanges(map, outline, foldedStarts))
        {
            var from = Math.Min(range.StartLine + 1, map.LineCount);
            var to = Math.Min(range.EndLine + 1, map.LineCount);
            if (from < to)
            {
                changes[from]++;
                changes[to]--;
            }
        }

        var hidden = new bool[map.LineCount];
        var depth = 0;
        for (var line = 0; line < hidden.Length; line++)
        {
            depth += changes[line];
            hidden[line] = depth > 0;
        }

        return hidden;
    }

    public static IReadOnlyList<(int Start, int Length)> HiddenRanges(
        string text,
        IReadOnlyList<OutlineNode> outline,
        IReadOnlyCollection<int>? foldedStarts)
    {
        if (string.IsNullOrEmpty(text) || foldedStarts is null || foldedStarts.Count == 0)
        {
            return [];
        }

        var map = new LineMap(text);
        var ranges = new List<(int Start, int Length)>();
        foreach (var range in FoldedRanges(map, outline, foldedStarts))
        {
            var from = map.OffsetOfLine(range.StartLine + 1);
            var to = map.OffsetOfLine(range.EndLine + 1);
            if (to > from)
            {
                ranges.Add((from, to - from));
            }
        }

        return ranges;
    }

    /// <summary>Folded headings, then folded fences and list items when the text is known.</summary>
    private static IEnumerable<FenceRange> FoldedRanges(
        LineMap? map,
        IReadOnlyList<OutlineNode>? outline,
        IReadOnlyCollection<int>? foldedStarts)
    {
        if (foldedStarts is null || foldedStarts.Count == 0)
        {
            yield break;
        }

        foreach (var node in outline ?? [])
        {
            if (HasBody(node) && foldedStarts.Contains(node.SourceLine))
            {
                yield return new FenceRange(node.TitleEndLine, node.SourceEndLine);
            }
        }

        if (map is null)
        {
            yield break;
        }

        foreach (var range in FenceFold.Ranges(map).Concat(ListFold.Ranges(map)))
        {
            if (foldedStarts.Contains(range.StartLine))
            {
                yield return range;
            }
        }
    }

    public static void Prune(ISet<int> foldedStarts, IReadOnlyList<OutlineNode> outline, string? text = null)
    {
        if (foldedStarts.Count == 0)
        {
            return;
        }

        var valid = new HashSet<int>();
        if (outline is not null)
        {
            foreach (var node in outline)
            {
                valid.Add(node.SourceLine);
            }
        }

        if (text is not null)
        {
            foreach (var start in FenceFold.Starts(text))
            {
                valid.Add(start);
            }

            foreach (var start in ListFold.Starts(text))
            {
                valid.Add(start);
            }
        }

        foreach (var line in foldedStarts.ToList())
        {
            if (!valid.Contains(line))
            {
                foldedStarts.Remove(line);
            }
        }
    }
}
