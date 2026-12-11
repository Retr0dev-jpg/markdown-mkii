using MarkdownMkII.Core.Services;

namespace MarkdownMkII.Core.Editor;

/// <summary>
/// Maps between the RichEdit story and the model text. The story stores each line break as a single CR,
/// so offsets in one are offsets in the other.
/// </summary>
public static class EditorTextSync
{
    /// <summary>The model text of a RichEdit story.</summary>
    public static string FromStory(string story)
    {
        story = (story ?? string.Empty).TrimEnd('\0');
        // RichEdit ends every story with a paragraph mark of its own.
        if (story.EndsWith('\r')) story = story[..^1];
        // RichEdit stores Shift+Enter as a vertical tab and page breaks as form feeds; Markdown has neither.
        return DocumentStore.NormalizeNewlines(story).Replace('\v', '\n').Replace('\f', '\n');
    }

    /// <summary>
    /// The span of <paramref name="current"/> to replace, and its replacement, to obtain <paramref name="text"/>.
    /// The span never splits a surrogate pair, which RichEdit would store as two broken characters.
    /// </summary>
    public static (int Start, int Length, string Replacement) ChangedRange(string current, string text)
    {
        var prefix = 0;
        var limit = Math.Min(current.Length, text.Length);
        while (prefix < limit && current[prefix] == text[prefix]) prefix++;
        if (prefix > 0 && char.IsHighSurrogate(current[prefix - 1])) prefix--;
        var suffix = 0;
        while (suffix < limit - prefix && current[^(suffix + 1)] == text[^(suffix + 1)]) suffix++;
        if (suffix > 0 && char.IsLowSurrogate(current[^suffix])) suffix--;
        return (prefix, current.Length - suffix - prefix, text.Substring(prefix, text.Length - suffix - prefix));
    }
}
