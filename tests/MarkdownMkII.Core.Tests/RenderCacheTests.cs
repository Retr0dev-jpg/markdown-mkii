using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Core.Tests;

public class RenderCacheTests
{
    [Fact]
    public void Value_Computed_While_The_Cache_Is_Cleared_Is_Returned_But_Not_Kept()
    {
        var cache = new Lru<string, string>(4);
        var value = cache.GetOrAdd("protected formula", key =>
        {
            cache.Clear();
            return key.ToUpperInvariant();
        });

        Assert.Equal("PROTECTED FORMULA", value);
        Assert.Equal(0, cache.Count);
        Assert.Equal("fresh", cache.GetOrAdd("protected formula", _ => "fresh"));
        Assert.Equal(1, cache.Count);
    }

    [Fact]
    public void Expiring_Entries_Are_Reused_Until_Their_Lifetime_Ends()
    {
        long now = 1_000;
        var calls = 0;
        var cache = new ExpiringCache<string, string?>(TimeSpan.FromSeconds(3), capacity: 8, clock: () => now);
        string? Resolve(string key) => cache.GetOrAdd(key, k => { calls++; return calls % 2 == 0 ? null : k + calls; });

        Assert.Equal("a1", Resolve("a"));
        now += 2_999;
        Assert.Equal("a1", Resolve("a"));
        Assert.Equal(1, calls);
        now += 1;
        Assert.Null(Resolve("a"));
        Assert.Null(Resolve("a"));
        Assert.Equal(2, calls);
    }

    [Fact]
    public void Cleared_Expiring_Entries_Are_Computed_Again()
    {
        var calls = 0;
        var cache = new ExpiringCache<string, int>(TimeSpan.FromMinutes(1), capacity: 8);
        cache.GetOrAdd("a", _ => ++calls);
        cache.Clear();

        Assert.Equal(0, cache.Count);
        Assert.Equal(2, cache.GetOrAdd("a", _ => ++calls));
    }

    [Fact]
    public void Expiring_Cache_Starts_Over_When_Full()
    {
        var cache = new ExpiringCache<int, int>(TimeSpan.FromMinutes(1), capacity: 3);
        for (var i = 0; i < 3; i++)
        {
            cache.GetOrAdd(i, k => k);
        }

        Assert.Equal(3, cache.Count);
        cache.GetOrAdd(3, k => k);
        Assert.Equal(1, cache.Count);
    }
}
