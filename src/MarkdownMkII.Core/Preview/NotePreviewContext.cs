namespace MarkdownMkII.Core.Preview;

public sealed record EmbeddedNote(string Id, string Title, string Markdown);

/// <summary>Only the notes embedded by the current document, never the entire archive.</summary>
public sealed record NotePreviewContext(string CurrentId, IReadOnlyDictionary<string, EmbeddedNote> Embedded)
{
    public EmbeddedNote? Resolve(string target)
    {
        var key = Key(target);
        if (Embedded.TryGetValue(key, out var note))
        {
            return note;
        }

        // Keys can be raw link text ("Note.md", "A%20B"): compare them in the same form.
        foreach (var (raw, candidate) in Embedded)
        {
            if (string.Equals(Key(raw), key, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>Lookup form of an embed target: unescaped, without heading, note: or wiki: prefix and .md extension.</summary>
    public static string Key(string target)
    {
        target = Uri.UnescapeDataString((target ?? string.Empty).Split('#')[0]).Trim();
        if (target.StartsWith("note:", StringComparison.OrdinalIgnoreCase) || target.StartsWith("wiki:", StringComparison.OrdinalIgnoreCase))
        {
            target = target[5..].TrimStart('/');
        }

        return target.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? target[..^3] : target;
    }
}
