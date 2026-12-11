using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.Storage;

namespace MarkdownMkII.Preview;

/// <summary>
/// Collects the notes that an archive note embeds with ![[...]], for its preview: at most <see cref="MaxDepth"/> levels
/// and <see cref="MaxNotes"/> distinct notes, as docs/limits.md states.
/// </summary>
public sealed class EmbedContextBuilder(
    Func<string, Task<IReadOnlyList<NoteSummary>>> resolve,
    Func<string, Task<string?>> load,
    Func<NoteSummary, EmbeddedNote> lockedPlaceholder,
    Action throwIfStale)
{
    public const int MaxDepth = 4;
    public const int MaxNotes = 32;
    public const int MaxNoteLength = 200_000;

    /// <summary>The key <see cref="NotePreviewContext.Resolve"/> looks up: unescaped, without "note:" and ".md".</summary>
    public static string Key(string target)
    {
        target = Uri.UnescapeDataString(target.Split('#')[0]);
        if (target.StartsWith("note:", StringComparison.OrdinalIgnoreCase)) target = target[5..].TrimStart('/');
        if (target.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) target = target[..^3];
        return target;
    }

    public async Task<NotePreviewContext> BuildAsync(string id, string markdown)
    {
        var embedded = new Dictionary<string, EmbeddedNote>(StringComparer.OrdinalIgnoreCase) { [id] = new(id, "", markdown) };
        // Distinct notes: every note is stored under its id and under each target that names it.
        var notes = 0;
        await Visit(markdown, 0);
        throwIfStale();
        return new(id, embedded);

        async Task Visit(string text, int depth)
        {
            if (depth >= MaxDepth)
                return;
            foreach (var link in WikiLinks.Find(text).Where(l => l.IsEmbed && l.Target.Length > 0 && !WikiIndex.IsMediaTarget(l.Target)))
            {
                if (notes >= MaxNotes)
                    return;
                var key = Key(link.Target);
                if (embedded.ContainsKey(key))
                    continue;
                var matches = await resolve(link.Target);
                if (matches.Count != 1)
                    continue;
                var summary = matches[0];
                if (embedded.TryGetValue(summary.Id, out var previous))
                {
                    embedded[key] = previous;
                    continue;
                }

                if (summary.IsLocked)
                {
                    var placeholder = lockedPlaceholder(summary);
                    embedded[summary.Id] = placeholder;
                    embedded[key] = placeholder;
                    notes++;
                    continue;
                }

                var body = await load(summary.Id);
                throwIfStale();
                if (body is null || body.Length > MaxNoteLength)
                    continue;
                var resolved = new EmbeddedNote(summary.Id, summary.Title, body);
                embedded[summary.Id] = resolved;
                embedded[key] = resolved;
                notes++;
                await Visit(body, depth + 1);
            }
        }
    }
}
