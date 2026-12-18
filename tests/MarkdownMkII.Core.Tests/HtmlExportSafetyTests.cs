using MarkdownMkII.Core.Services;

namespace MarkdownMkII.Core.Tests;

public class HtmlExportSafetyTests
{
    [Theory]
    [InlineData("[x](javascript:alert(1))")]
    [InlineData("![i](JaVaScRiPt:alert(2))")]
    [InlineData("<javascript:alert(3)>")]
    [InlineData("[x](java&#9;script:alert(4))")]
    [InlineData("[x](vbscript:msgbox)")]
    [InlineData("[d](data:text/html,<script>x</script>)")]
    [InlineData("[[javascript:alert(5)]]")]
    public void ScriptUrlsAreNotExported(string markdown)
    {
        // The link text may still show the URL; only href and src run it.
        const string unsafeUrl = "(href|src)=\"[^\"]*(script:|data:text)";
        Assert.DoesNotMatch(new System.Text.RegularExpressions.Regex(unsafeUrl, System.Text.RegularExpressions.RegexOptions.IgnoreCase), DocumentParser.ToHtml(markdown));
        Assert.DoesNotMatch(new System.Text.RegularExpressions.Regex(unsafeUrl, System.Text.RegularExpressions.RegexOptions.IgnoreCase), ExportHtmlService.Export(markdown));
    }

    [Fact]
    public void EventAttributesAreDroppedAndOtherAttributesKept()
    {
        var html = DocumentParser.ToHtml("# T {onclick=\"alert(1)\" .cls data-x=\"1\"}\n\n[x](https://example.com){onmouseover=\"alert(2)\" href=\"javascript:alert(3)\"}\n");
        Assert.DoesNotContain("onclick", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onmouseover", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("class=\"cls\"", html);
        Assert.Contains("data-x=\"1\"", html);
        Assert.Contains("href=\"https://example.com\"", html);
    }

    [Fact]
    public void InlineImagesAndOrdinaryLinksStay()
    {
        var html = DocumentParser.ToHtml("![ok](data:image/png;base64,AAA) [web](https://example.com) [note](Other.md#part) [mail](mailto:a@b.c)");
        Assert.Contains("src=\"data:image/png;base64,AAA\"", html);
        Assert.Contains("href=\"https://example.com\"", html);
        Assert.Contains("href=\"Other.md#part\"", html);
        Assert.Contains("href=\"mailto:a@b.c\"", html);
    }
}
