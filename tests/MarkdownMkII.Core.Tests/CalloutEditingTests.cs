using Markdig.Extensions.CustomContainers;
using Markdig.Syntax;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class CalloutEditingTests
{
    [Fact]
    public void CycleCalloutKind_Uses_The_Picker_Kinds_And_Keeps_The_Title()
    {
        Assert.Equal(["info", "warning", "danger", "tip", "note", "abstract"], MarkdownEditing.CalloutKinds);
        Assert.Equal(":::abstract\nx\n:::\n", Cycle(":::note\nx\n:::\n"));
        Assert.Equal(":::info\nx\n:::\n", Cycle(":::abstract\nx\n:::\n"));
        Assert.Equal(":::danger Custom title\nx\n:::\n", Cycle(":::warning Custom title\nx\n:::\n"));
        Assert.Equal("  ::::info\nx\n::::\n", Cycle("  ::::custom\nx\n::::\n"));
    }

    [Fact]
    public void InsertCallout_Closes_Before_The_Next_Line()
    {
        const string text = "line1\nline2\n\n# Later\n\nmore";

        var full = MarkdownEditing.InsertCallout(text, 0, 6, "info");

        Assert.Equal(":::info\nline1\n:::\nline2\n\n# Later\n\nmore", full.Text);
        Assert.Equal("line1", full.Text.Substring(full.SelectionStart, full.SelectionLength));
        var document = Markdig.Markdown.Parse(full.Text, PipelineFactory.Preview);
        Assert.Single(document.Descendants<CustomContainer>());
        Assert.Contains(document, block => block is HeadingBlock);
    }

    [Fact]
    public void InsertCallout_And_WrapDetails_Start_On_Their_Own_Line()
    {
        var callout = MarkdownEditing.InsertCallout("hello world", 6, 0, "info");
        Assert.Equal("hello \n:::info\n\n:::\nworld", callout.Text);
        Assert.Equal("hello \n:::info\n".Length, callout.SelectionStart);
        Assert.Single(Markdig.Markdown.Parse(callout.Text, PipelineFactory.Preview).Descendants<CustomContainer>());
        Assert.Equal(":::tip\r\nbody\r\n:::\r\nnext", MarkdownEditing.InsertCallout("body\r\nnext", 0, 6, "tip").Text);

        Assert.Equal("hello \n<details>\n<summary>Tip</summary>\n\nworld\n</details>\n", MarkdownEditing.WrapDetails("hello world", 6, 5, "Tip").Text);
        Assert.Equal("<details>\n<summary>Tip</summary>\n\none\n</details>\n\ntwo\n", MarkdownEditing.WrapDetails("one\ntwo\n", 0, 4, "Tip").Text);
    }

    [Fact]
    public void Callout_Commands_Ignore_Fences_Inside_Code()
    {
        const string fenced = "```\n:::info\nx\n:::\n> quote\n```\n";
        Assert.Null(MarkdownEditing.CycleCalloutKind(fenced, fenced.IndexOf('x', StringComparison.Ordinal), 0));
        Assert.Null(MarkdownEditing.CalloutToQuote(fenced, fenced.IndexOf('x', StringComparison.Ordinal), 0));
        Assert.Null(MarkdownEditing.QuoteToCallout(fenced, fenced.IndexOf("> quote", StringComparison.Ordinal), 0));

        const string sample = ":::info\n```\n:::warning\n:::\n```\nbody\n:::\n";
        var body = sample.IndexOf("body", StringComparison.Ordinal);
        Assert.Equal(":::warning\n```\n:::warning\n:::\n```\nbody\n:::\n", MarkdownEditing.CycleCalloutKind(sample, body, 0)!.Value.Text);
        Assert.Equal("> ```\n> :::warning\n> :::\n> ```\n> body\n", MarkdownEditing.CalloutToQuote(sample, body, 0)!.Value.Text);
    }

    [Theory]
    [InlineData("Note text")]
    [InlineData("code")]
    [InlineData("```js")]
    public void Quote_To_Callout_Takes_In_Code_Inside_The_Quote(string caretAt)
    {
        const string text = "> Note text\n> ```js\n> code\n> ```\n";
        Assert.Equal(":::info\nNote text\n```js\ncode\n```\n:::\n", MarkdownEditing.QuoteToCallout(text, text.IndexOf(caretAt, StringComparison.Ordinal), 0)!.Value.Text);
        Assert.Equal(":::info\nNote text\n```js\ncode\n```\n:::\n", MarkdownEditing.QuoteToCallout(text, 0, text.Length)!.Value.Text);
        Assert.Null(MarkdownEditing.QuoteToCallout(text, 0, text.IndexOf("code", StringComparison.Ordinal)));

        const string sample = ":::info\n```\n:::warning\n:::\n```\nbody\n:::\n";
        var quoted = MarkdownEditing.CalloutToQuote(sample, sample.IndexOf("body", StringComparison.Ordinal), 0)!.Value.Text;
        Assert.Equal(sample, MarkdownEditing.QuoteToCallout(quoted, quoted.IndexOf("body", StringComparison.Ordinal), 0)!.Value.Text);
    }

    private static string Cycle(string text) => MarkdownEditing.CycleCalloutKind(text, 0, 0)!.Value.Text;
}
