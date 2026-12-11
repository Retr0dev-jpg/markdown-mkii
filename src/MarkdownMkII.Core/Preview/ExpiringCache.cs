using System.Collections.Concurrent;

namespace MarkdownMkII.Core.Preview;

/// <summary>Thread-safe map whose entries are reused for a fixed time; once full it starts over.</summary>
public sealed class ExpiringCache<TKey, TValue>(TimeSpan lifetime, int capacity, Func<long>? clock = null) where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, (TValue Value, long Expires)> entries = new();
    private readonly long lifetimeMilliseconds = (long)lifetime.TotalMilliseconds;
    private readonly Func<long> clock = clock ?? (() => Environment.TickCount64);

    public int Count => entries.Count;

    public TValue GetOrAdd(TKey key, Func<TKey, TValue> create)
    {
        var now = clock();
        if (entries.TryGetValue(key, out var entry) && entry.Expires > now)
        {
            return entry.Value;
        }

        var value = create(key);
        if (entries.Count >= capacity)
        {
            entries.Clear();
        }

        entries[key] = (value, now + lifetimeMilliseconds);
        return value;
    }

    public void Clear() => entries.Clear();
}
