using MarkdownMkII.Core.Highlight;
using MkMermaid;
using MkTeX;

namespace MarkdownMkII.Core.Preview;

/// <summary>
/// Formula layouts, parsed diagrams and code tokens by source text, so reparsing a note does not redo unchanged ones.
/// Memory only: the keys are note content, so <see cref="Clear"/> runs when protected notes lock.
/// </summary>
public static class RenderCache
{
    /// <summary>Layout font size; views scale formulas to the preview font.</summary>
    public const double MathFontSize = 16;

    private static readonly Lru<(string Source, bool Display), MathLayout> Formulas = new(1024);
    private static readonly Lru<string, MermaidDiagram> Diagrams = new(128);
    private static readonly Lru<(string? Language, string Code), string?> Conversions = new(128);
    private static readonly Lru<(string Code, string? Language), IReadOnlyList<CodeToken>> Tokens = new(256);

    // Each edit of a block is a new key: a huge block is tokenized or converted again rather than kept in many versions.
    private const int MaxCachedCodeLength = 20_000;

    public static MathLayout Math(string expression, bool display) =>
        Formulas.GetOrAdd((expression, display), key => MathEngine.Layout(key.Source, new MathOptions { Display = key.Display, FontSize = MathFontSize }));

    public static MermaidDiagram Diagram(string source) => Diagrams.GetOrAdd(source, MermaidEngine.Parse);

    public static IReadOnlyList<CodeToken> Code(string code, string? language) =>
        code.Length > MaxCachedCodeLength
            ? CodeTokenizer.Tokenize(code, language)
            : Tokens.GetOrAdd((code, language), key => CodeTokenizer.Tokenize(key.Code, key.Language));

    /// <summary>The Mermaid a PlantUML or DOT fence converts to, or null; <paramref name="convert"/> runs on a miss.</summary>
    internal static string? Conversion(string? language, string code, Func<string?, string, string?> convert) =>
        code.Length > MaxCachedCodeLength
            ? convert(language, code)
            : Conversions.GetOrAdd((language, code), key => convert(key.Language, key.Code));

    public static void Clear()
    {
        Formulas.Clear();
        Diagrams.Clear();
        Conversions.Clear();
        Tokens.Clear();
    }
}

/// <summary>Thread-safe least-recently-used map with a fixed capacity.</summary>
public sealed class Lru<TKey, TValue>(int capacity) where TKey : notnull
{
    private readonly Dictionary<TKey, LinkedListNode<(TKey Key, TValue Value)>> map = [];
    private readonly LinkedList<(TKey Key, TValue Value)> order = new();
    private readonly Lock gate = new();
    private long generation;

    public int Count
    {
        get { lock (gate) return map.Count; }
    }

    public TValue GetOrAdd(TKey key, Func<TKey, TValue> create)
    {
        long seen;
        lock (gate)
        {
            if (map.TryGetValue(key, out var hit))
            {
                order.Remove(hit);
                order.AddFirst(hit);
                return hit.Value.Value;
            }

            seen = generation;
        }

        var value = create(key);
        lock (gate)
        {
            // A Clear while create ran (protected notes locking) must not let the value back in.
            if (generation != seen)
            {
                return value;
            }

            if (map.TryGetValue(key, out var raced))
            {
                return raced.Value.Value;
            }

            map[key] = order.AddFirst((key, value));
            while (map.Count > capacity && order.Last is { } last)
            {
                order.RemoveLast();
                map.Remove(last.Value.Key);
            }

            return value;
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            map.Clear();
            order.Clear();
            generation++;
        }
    }
}
