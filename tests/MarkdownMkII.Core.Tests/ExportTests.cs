using System.Globalization;
using System.Text.RegularExpressions;
using MarkdownMkII.Core.Models;
using MarkdownMkII.Core.Services;

namespace MarkdownMkII.Core.Tests;

public class ExportTests
{
    [Fact]
    public void Html_Contains_Title_And_Body()
    {
        var html = ExportHtmlService.Export("# Ciao\n\nTesto", "Documento");
        Assert.Contains("<title>Documento</title>", html);
        Assert.Contains("<h1", html);
        Assert.Contains("Testo", html);
        Assert.Contains("markdown-body", html);
        Assert.Contains("<nav class=\"toc\"", html);
        Assert.Contains("href=\"#", html);
    }

    [Fact]
    public void Html_Can_Omit_Toc()
    {
        var html = ExportHtmlService.Export("# Ciao\n\nTesto", "Documento", new ExportSettings { IncludeToc = false });
        Assert.DoesNotContain("<nav class=\"toc\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Html_Highlights_Fenced_CSharp()
    {
        var html = ExportHtmlService.Export("```csharp\nvar x = 1;\n```");
        Assert.Contains("tok-keyword", html);
        Assert.Contains("language-csharp", html);
    }

    [Fact]
    public void Toc_Links_Match_The_Ids_Of_Headings_With_Inline_Html()
    {
        var html = ExportHtmlService.Export("# A <span>b</span>\n\ntext");
        var target = Regex.Match(html, "<nav class=\"toc\"><ol><li class=\"toc-1\"><a href=\"#([^\"]+)\">").Groups[1].Value;
        Assert.NotEmpty(target);
        Assert.Contains("<h1 id=\"" + target + "\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Title_And_Front_Matter_Are_Escaped()
    {
        var html = ExportHtmlService.Export("---\nauthor: <b>x</b>\n---\n# T", "<script>alert(1)</script>");
        Assert.Contains("<title>&lt;script&gt;alert(1)&lt;/script&gt;</title>", html, StringComparison.Ordinal);
        Assert.Contains("<td>&lt;b&gt;x&lt;/b&gt;</td>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Content_Security_Policy_Blocks_Scripts_From_Raw_Html()
    {
        var html = ExportHtmlService.Export("<img src=x onerror=\"alert(1)\">\n\n[x](javascript:alert(1))\n");
        var policy = Regex.Match(html, "<meta http-equiv=\"Content-Security-Policy\" content=\"([^\"]+)\"").Groups[1].Value;
        Assert.Contains("default-src 'none'", policy, StringComparison.Ordinal);
        Assert.DoesNotContain("script-src", policy, StringComparison.Ordinal);
        Assert.True(html.IndexOf("Content-Security-Policy", StringComparison.Ordinal) < html.IndexOf("<body>", StringComparison.Ordinal));
    }

    [Fact]
    public void Language_Comes_From_Front_Matter_Or_The_Interface()
    {
        Assert.Contains("<html lang=\"en\">", ExportHtmlService.Export("---\nlang: en\n---\n# T", culture: CultureInfo.GetCultureInfo("it-IT")), StringComparison.Ordinal);
        Assert.Contains("<html lang=\"en-US\">", ExportHtmlService.Export("# T", culture: CultureInfo.GetCultureInfo("en-US")), StringComparison.Ordinal);
        var unknown = ExportHtmlService.Export("plain");
        Assert.Contains("<html>", unknown, StringComparison.Ordinal);
        Assert.DoesNotContain("Documento", unknown, StringComparison.Ordinal);
    }

    /// <summary>Locking cancels an export still running in the background, so it stops laying out the note.</summary>
    [Fact]
    public void A_Cancelled_Export_Stops()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        const string markdown = "# Plan\n\n$$x^2$$\n\n```mermaid\nflowchart LR\n  A --> B\n```\n\n```csharp\nvar x = 1;\n```\n";
        Assert.ThrowsAny<OperationCanceledException>(() => ExportHtmlService.Export(markdown, "Plan", cancellationToken: cancellation.Token));
        Assert.Contains("<svg", ExportHtmlService.Export(markdown, "Plan", cancellationToken: CancellationToken.None), StringComparison.Ordinal);
    }

    [Fact]
    public void Code_Block_Language_Is_Encoded_Once()
    {
        var html = ExportHtmlService.Export("```a&b\nz\n```\n");
        Assert.Contains("class=\"language-a&amp;b\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("&amp;amp;", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Raw_Html_Code_Blocks_Keep_Their_Markup()
    {
        var html = ExportHtmlService.Export("<pre><code><span style=\"color:red\">warn</span></code></pre>\n");
        Assert.Contains("<span style=\"color:red\">warn</span>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("&lt;span", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("href=\"file:///C:/docs/spec.md\"", "href=\"file:///C:/docs/spec.md\"")]
    [InlineData("href=\"ftp://host/a.md\"", "href=\"ftp://host/a.md\"")]
    [InlineData("href=\"#x.md\"", "href=\"#x.md\"")]
    [InlineData("href=\"/root/a.md\"", "href=\"/root/a.md\"")]
    [InlineData("href=\"sub/a.md#h\"", "href=\"sub/a.html#h\"")]
    public void Only_Relative_Markdown_Links_Are_Rewritten(string href, string expected)
        => Assert.Equal(expected, ExportHtmlService.RewriteMarkdownHrefs(href));
}
