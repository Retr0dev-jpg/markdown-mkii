using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Preview;

public readonly record struct CodeRun(int Start, int Length, CodeTokenKind Kind);

/// <summary>Colored runs of a code block. The tokenizer emits one token per space or bracket, far more than runs need.</summary>
public static class CodeRuns
{
    /// <summary>Longer code is drawn as plain text: coloring it would build hundreds of thousands of runs on every refresh.</summary>
    public const int MaxColoredLength = 50_000;

    /// <summary>Contiguous runs covering the code once: gaps are plain, whitespace takes the kind before it, equal kinds merge.</summary>
    public static IReadOnlyList<CodeRun> Build(string code, IReadOnlyList<CodeToken> tokens)
    {
        var runs = new List<CodeRun>();
        if (code.Length == 0)
        {
            return runs;
        }

        if (code.Length > MaxColoredLength || tokens.Count == 0)
        {
            runs.Add(new(0, code.Length, CodeTokenKind.Plain));
            return runs;
        }

        var cursor = 0;
        foreach (var token in tokens.OrderBy(token => token.Start))
        {
            var start = Math.Max(token.Start, cursor);
            var end = (int)Math.Min((long)token.Start + token.Length, code.Length);
            if (token.Length <= 0 || end <= start)
            {
                continue;
            }

            Add(cursor, start, CodeTokenKind.Plain);
            Add(start, end, token.Kind);
            cursor = end;
        }

        Add(cursor, code.Length, CodeTokenKind.Plain);
        return runs;

        void Add(int from, int to, CodeTokenKind kind)
        {
            if (to <= from)
            {
                return;
            }

            if (runs.Count > 0)
            {
                var last = runs[^1];
                if (last.Kind == kind || code.AsSpan(from, to - from).IsWhiteSpace())
                {
                    runs[^1] = last with { Length = to - last.Start };
                    return;
                }
            }

            runs.Add(new(from, to - from, kind));
        }
    }
}
