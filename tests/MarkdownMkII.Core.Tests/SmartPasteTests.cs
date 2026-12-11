using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class SmartPasteTests
{
    private const string Url = "https://example.com/a";

    private static string Paste(string marked, string plain, string? converted = null)
    {
        var start = marked.IndexOf('|');
        var end = marked.IndexOf('|', start + 1);
        var text = marked.Replace("|", string.Empty);
        var length = end < 0 ? 0 : end - start - 1;
        return SmartPaste.Apply(text, start, length, plain, converted).Text;
    }

    [Fact]
    public void A_Url_In_Prose_Becomes_A_Link()
        => Assert.Equal("See [example.com](https://example.com/a).", Paste("See |.", Url));

    [Fact]
    public void A_Url_Over_Selected_Words_Links_Them()
        => Assert.Equal("Read [the docs](https://example.com/a) now", Paste("Read |the docs| now", Url));

    [Theory]
    [InlineData("[docs](|)", "[docs](https://example.com/a)")]
    [InlineData("[docs](|", "[docs](https://example.com/a")]
    [InlineData("![logo](|)", "![logo](https://example.com/a)")]
    [InlineData("[a](https://x.org/wiki/F_(b)|", "[a](https://x.org/wiki/F_(b)https://example.com/a")]
    [InlineData("[id]: |", "[id]: https://example.com/a")]
    [InlineData("<|>", "<https://example.com/a>")]
    [InlineData("<a href=\"|\">x</a>", "<a href=\"https://example.com/a\">x</a>")]
    public void A_Url_In_A_Link_Destination_Stays_Plain(string marked, string expected)
        => Assert.Equal(expected, Paste(marked, Url));

    [Fact]
    public void A_Url_After_A_Closed_Link_Becomes_A_Link()
        => Assert.Equal("[a](https://x.org) [example.com](https://example.com/a)", Paste("[a](https://x.org) |", Url));

    [Fact]
    public void A_Selected_Url_Is_Replaced_By_The_Pasted_One()
    {
        Assert.Equal("[x](https://example.com/a)", Paste("[x](|https://old.com|)", Url));
        Assert.Equal("see https://example.com/a here", Paste("see |https://old.com| here", Url));
    }

    [Theory]
    [InlineData("```bash\ncurl |\n```\n")]
    [InlineData("```bash\ncurl |")]
    [InlineData("```bash\n|")]
    [InlineData("Text\n\n    curl |\n")]
    [InlineData("- item\n\n  ```\n  |\n  ```\n")]
    [InlineData("$$\n|\n$$\n")]
    public void A_Url_In_A_Code_Block_Stays_Plain(string marked)
        => Assert.Equal(marked.Replace("|", Url), Paste(marked, Url));

    [Theory]
    [InlineData("Run `|` now")]
    [InlineData("Run `curl |")]
    [InlineData("Run ``a ` |`` now")]
    public void A_Url_In_Inline_Code_Stays_Plain(string marked)
        => Assert.Equal(marked.Replace("|", Url), Paste(marked, Url));

    [Fact]
    public void A_Url_After_Closed_Inline_Code_Becomes_A_Link()
        => Assert.Equal("`x` [example.com](https://example.com/a)", Paste("`x` |", Url));

    [Theory]
    [InlineData("---\nsource: |\n---\n# Title\n")]
    [InlineData("---\ntitle: a\nsource: |")]
    public void A_Url_In_Front_Matter_Stays_Plain(string marked)
        => Assert.Equal(marked.Replace("|", Url), Paste(marked, Url));

    [Fact]
    public void A_Url_Below_Front_Matter_Becomes_A_Link()
        => Assert.Equal("---\ntitle: a\n---\n[example.com](https://example.com/a)", Paste("---\ntitle: a\n---\n|", Url));

    [Fact]
    public void Delimited_Rows_Become_A_Table_Only_Outside_Code()
    {
        const string rows = "a\tb\n1\t2";
        Assert.StartsWith("| a", Paste("|", rows));
        Assert.Equal("```\na\tb\n1\t2\n```", Paste("```\n|\n```", rows));
    }

    [Fact]
    public void Converted_Html_Is_Used_Outside_Code_And_Plain_Text_Inside()
    {
        Assert.Equal("**bold**", Paste("|", "bold", "**bold**"));
        Assert.Equal("```\nbold\n```", Paste("```\n|\n```", "bold", "**bold**"));
    }

    [Fact]
    public void Plain_Text_Is_Inserted_As_Is()
        => Assert.Equal("a hello b", Paste("a |b", "hello "));
}
