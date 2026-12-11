using MarkdownMkII.Core.Editor;

namespace MarkdownMkII.Core.Tests;

public class EditorTextSyncTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("\r", "")]
    [InlineData("abc\r", "abc")]
    [InlineData("abc\r\r", "abc\n")]
    [InlineData("a\rb\r", "a\nb")]
    [InlineData("a\r\nb\r", "a\nb")]
    [InlineData("a\vb\fc\r", "a\nb\nc")]
    [InlineData("abc\0\0", "abc")]
    [InlineData("abc\r\0", "abc")]
    public void A_Story_Becomes_Model_Text(string story, string expected)
        => Assert.Equal(expected, EditorTextSync.FromStory(story));

    [Theory]
    [InlineData("", "x")]
    [InlineData("x", "")]
    [InlineData("aaa", "aa")]
    [InlineData("hello world", "hello brave world")]
    [InlineData("same", "same")]
    [InlineData("ab😀c", "ab😃c")]
    [InlineData("😀", "🨀")]
    [InlineData("x😀", "y😀")]
    [InlineData("é a", "è a")]
    public void The_Changed_Range_Rebuilds_The_Text(string current, string text)
    {
        var (start, length, replacement) = EditorTextSync.ChangedRange(current, text);
        Assert.Equal(text, current[..start] + replacement + current[(start + length)..]);
        Assert.False(start > 0 && char.IsHighSurrogate(current[start - 1]), "The range starts inside a surrogate pair.");
        Assert.False(start + length < current.Length && char.IsLowSurrogate(current[start + length]), "The range ends inside a surrogate pair.");
    }

    [Fact]
    public void A_Changed_Emoji_Is_Replaced_Whole()
    {
        Assert.Equal((2, 2, "😃"), EditorTextSync.ChangedRange("ab😀c", "ab😃c"));
        Assert.Equal((0, 2, "🨀"), EditorTextSync.ChangedRange("😀", "🨀"));
    }

    [Fact]
    public void Only_The_Edited_Span_Is_Replaced()
        => Assert.Equal((6, 0, "brave "), EditorTextSync.ChangedRange("hello world", "hello brave world"));
}
