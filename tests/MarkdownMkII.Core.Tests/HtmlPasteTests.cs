using System.Diagnostics;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

/// <summary>HTML clipboard fragments as Word, Outlook, Gmail, browsers and VS Code write them.</summary>
public class HtmlPasteTests
{
    private static string Render(string markdown) => Markdig.Markdown.ToHtml(markdown, PipelineFactory.Export);

    [Theory]
    [InlineData("First line<br>Second <b>bold</b>", "First line\nSecond **bold**")]
    [InlineData("<img src=a.png> caption <i>x</i>", "caption *x*")]
    [InlineData("<blockquote>quoted</blockquote><b>x</b>", "> quoted\n\n**x**")]
    [InlineData("<p>a</p><blockquote><p>one</p><p>two</p></blockquote><p>b</p>", "a\n\n> one\n>\n> two\n\nb")]
    [InlineData("<ul><li>one</li><li>two</li></ul>", "- one\n- two")]
    [InlineData("<body><big>big</big> <button>ok</button> <input value=1> <ins>new</ins></body>", "big ok new")]
    public void Tag_Names_Match_Whole_Words(string html, string expected)
        => Assert.Equal(expected, HtmlToMarkdown.Convert(html));

    [Fact]
    public void Unclosed_Tags_Do_Not_Make_Conversion_Quadratic()
    {
        var html = string.Concat(Enumerable.Repeat("line<br><b>bold ", 20_000));
        var clock = Stopwatch.StartNew();
        var markdown = HtmlToMarkdown.Convert(html);
        clock.Stop();
        Assert.StartsWith("line\n**bold", markdown, StringComparison.Ordinal);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), clock.Elapsed.ToString());
    }

    [Fact]
    public void VsCode_Lines_Keep_Their_Breaks_Spaces_And_Indentation()
    {
        const string html = "<div style=\"color: #cccccc;font-family: Consolas;white-space: pre;\"><div><span style=\"color: #569cd6;\">if</span><span>&#160;(a)</span></div>"
            + "<div><span>&#160;&#160;&#160;&#160;int&#160;b&#160;=&#160;2;</span></div><div><br></div><div><span>x *= 2; // [y]</span></div></div>";
        Assert.Equal("if (a)\n    int b = 2;\n\nx *= 2; // [y]", HtmlToMarkdown.Convert(html));
    }

    [Fact]
    public void Gmail_Divs_Become_Lines_And_Nbsp_Becomes_A_Space()
    {
        const string html = "<div dir=\"ltr\"><div>Ciao Marco,</div><div><br></div><div>ecco&nbsp;il&nbsp;file.</div></div>";
        Assert.Equal("Ciao Marco,\n\necco il file.", HtmlToMarkdown.Convert(html));
    }

    [Fact]
    public void Escaped_Markup_In_Text_Stays_Text()
    {
        var markdown = HtmlToMarkdown.Convert("<p>Add &lt;script&gt;alert(1)&lt;/script&gt; and &lt;div&gt; to the page</p>");
        var html = Render(markdown);
        Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<div>", html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<p>*not emphasis* and _this_ and [[wiki]] and `tick` and $5 or $6</p>", "*not emphasis* and _this_ and [[wiki]] and `tick` and $5 or $6")]
    [InlineData("<p># not a heading</p>", "# not a heading")]
    [InlineData("<p>1. not a list</p>", "1. not a list")]
    [InlineData("<p>- not a list</p>", "- not a list")]
    [InlineData("<p>&gt; not a quote</p>", "&gt; not a quote")]
    [InlineData("<p>a &amp;amp; b</p>", "a &amp;amp; b")]
    [InlineData("<p>snake_case_name</p>", "snake_case_name")]
    public void Markdown_Characters_In_Text_Are_Escaped(string html, string visible)
    {
        var rendered = Render(HtmlToMarkdown.Convert(html)).Trim();
        Assert.Equal("<p>" + visible.Replace("&gt;", "&gt;", StringComparison.Ordinal) + "</p>", rendered.Replace("&quot;", "\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Snake_Case_Stays_Readable()
        => Assert.Equal("snake_case_name", HtmlToMarkdown.Convert("<p>snake_case_name</p>"));

    [Fact]
    public void Source_Indentation_Does_Not_Become_A_Code_Block()
        => Assert.Equal("four spaces\nnext", HtmlToMarkdown.Convert("<p>\n        four spaces<br>\n        next\n</p>"));

    [Theory]
    [InlineData("<img src=\"https://example.com/logo.png\" alt=\"Logo\">", "![Logo](https://example.com/logo.png)")]
    [InlineData("<img src=\"data:image/png;base64,AAAA\" alt=\"x\">", "")]
    [InlineData("<img src=\"file:///C:/Temp/clip_image001.png\">", "")]
    [InlineData("<a href=\"javascript:alert(1)\">click</a>", "click")]
    [InlineData("<a href=\"https://x.dev/a b\"><code>Foo()</code></a>", "[`Foo()`](https://x.dev/a%20b)")]
    [InlineData("<a href=\"https://x.dev\"></a>", "")]
    public void Links_And_Images(string html, string expected)
        => Assert.Equal(expected, HtmlToMarkdown.Convert(html));

    [Theory]
    [InlineData("<ol><li>a</li><li>b</li></ol>", "1. a\n2. b")]
    [InlineData("<ol start=\"3\"><li>c</li></ol>", "3. c")]
    [InlineData("<ul><li>a<ul><li>b</li></ul></li><li>c</li></ul>", "- a\n  - b\n- c")]
    [InlineData("<ul><li><p>para</p></li><li>next</li></ul>", "- para\n- next")]
    [InlineData("<p>before</p><ul><li>item</li></ul><p>after</p>", "before\n\n- item\n\nafter")]
    public void Lists(string html, string expected)
        => Assert.Equal(expected, HtmlToMarkdown.Convert(html));

    [Theory]
    [InlineData("<b> bold </b>text", "**bold** text")]
    [InlineData("<b></b>empty", "empty")]
    [InlineData("<b><p>One</p><p>Two</p></b>", "**One**\n\n**Two**")]
    [InlineData("<b style=\"font-weight:normal;\" id=\"docs-internal-guid-1\"><p>One</p><p>Two</p></b>", "One\n\nTwo")]
    [InlineData("<h2>Title <i>x</i></h2><p>body</p>", "## Title *x*\n\nbody")]
    [InlineData("<p>Tom &amp; Jerry &copy; 2024</p>", "Tom & Jerry © 2024")]
    [InlineData("<p>one</p><hr><p>two</p>", "one\n\n---\n\ntwo")]
    [InlineData("<pre><code>List&lt;T&gt;\n  x</code></pre>", "```\nList<T>\n  x\n```")]
    [InlineData("<pre>a ``` b</pre>", "````\na ``` b\n````")]
    [InlineData("<code>a`b</code>", "``a`b``")]
    [InlineData("<script>var x = '<b>';</script><style>b{}</style><!-- <b>c</b> -->text", "text")]
    public void Formatting_Blocks_And_Code(string html, string expected)
        => Assert.Equal(expected, HtmlToMarkdown.Convert(html));

    [Fact]
    public void Table_Cells_Keep_Their_Leading_Text()
    {
        var table = HtmlToMarkdown.Convert("<table><tr><th>Item</th><th>Cost</th></tr><tr><td>Price <b>5</b></td><td>x</td></tr></table>");
        Assert.Contains("| Price **5** | x |", table, StringComparison.Ordinal);
    }

    [Fact]
    public void Clipboard_Header_And_Fragment_Markers_Are_Removed()
    {
        const string body = "<html><body><!--StartFragment--><p>Hi <b>there</b></p><!--EndFragment--></body></html>";
        var header = "Version:0.9\r\nStartHTML:0000000000\r\nEndHTML:0000000000\r\nStartFragment:0000000000\r\nEndFragment:0000000000\r\nSourceURL:https://example.com/\r\n";
        Assert.Equal("Hi **there**", HtmlToMarkdown.Convert(header + body));
    }
}
