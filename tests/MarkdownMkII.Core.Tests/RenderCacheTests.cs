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
}
