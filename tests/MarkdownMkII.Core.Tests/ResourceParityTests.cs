namespace MarkdownMkII.Core.Tests;

public class ResourceParityTests
{
    [Fact]
    public void Italian_And_English_Share_The_Same_Keys()
    {
        var italian = AppSources.Catalog("it").Keys.ToHashSet(StringComparer.Ordinal);
        var english = AppSources.Catalog("en-US").Keys.ToHashSet(StringComparer.Ordinal);
        Assert.True(italian.Count > 20);
        Assert.Equal(italian, english);
    }

    [Fact]
    public void Every_Formula_And_Diagram_Error_Code_Is_Localized()
    {
        var keys = AppSources.Catalog("it");
        var expected = Enum.GetNames<MkTeX.MathErrorCode>().Select(code => "MathError_" + code)
            .Concat(Enum.GetNames<MkMermaid.MermaidErrorCode>().Select(code => "DiagramError_" + code));
        Assert.All(expected, key => Assert.Contains(key, keys.Keys));
    }
}
