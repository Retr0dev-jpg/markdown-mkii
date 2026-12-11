using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.Storage;

namespace MarkdownMkII.Preview;

/// <summary>
/// Collects the notes that an archive note embeds with ![[...]], for its preview: at most <see cref="MaxDepth"/> levels
/// and <see cref="MaxNotes"/> distinct notes read, as docs/limits.md states.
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

    public async Task<NotePreviewContext> BuildAsync(string id, string markdown)
    {
        var embedded = new Dictionary<string, EmbeddedNote>(StringComparer.OrdinalIgnoreCase) { [id] = new(id, "", markdown) };
        // Distinct notes read, too long ones included: reading (and decrypting) is what the cap bounds. Embedded notes are
        // stored under their id and under the key of each target that names them, the key NotePreviewContext.Resolve looks up.
        var notes = 0;
        // Read but too long to embed: a repeat is neither read nor counted again.
        var oversized = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
                // Stored in the form NotePreviewContext.Resolve looks up.
                var key = NotePreviewContext.Key(link.Target);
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

                if (oversized.Contains(summary.Id))
                    continue;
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
                notes++;
                if (body is null || body.Length > MaxNoteLength)
                {
                    oversized.Add(summary.Id);
                    continue;
                }

                var resolved = new EmbeddedNote(summary.Id, summary.Title, body);
                embedded[summary.Id] = resolved;
                embedded[key] = resolved;
                await Visit(body, depth + 1);
            }
        }
    }
}

/// <summary>
/// The last context built, reused while the note keeps the same embed targets in the same session and no other note
/// changes: building reads, and for protected notes decrypts, every embedded note.
/// </summary>
public sealed class EmbedContextCache
{
    private (string Id, long Session, string Targets, NotePreviewContext Context)? entry;

    /// <summary>Changes with every invalidation, so a build that raced with one is not stored.</summary>
    public long Version { get; private set; }

    public NotePreviewContext? Get(string id, long session, string markdown)
    {
        if (entry is not { } cached || cached.Id != id || cached.Session != session || cached.Targets != Targets(markdown))
        {
            return null;
        }

        // Self-embeds (![[#heading]]) read the open note, whose text changes with every edit.
        var root = new EmbeddedNote(id, "", markdown);
        var embedded = new Dictionary<string, EmbeddedNote>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, note) in cached.Context.Embedded)
        {
            embedded[key] = note.Id == id ? root : note;
        }

        return new(id, embedded);
    }

    public void Set(long version, string id, long session, string markdown, NotePreviewContext context)
    {
        if (version == Version)
        {
            entry = (id, session, Targets(markdown), context);
        }
    }

    /// <summary>Saving the open note keeps the context: the embedded notes come from other records.</summary>
    public void OnArchiveChanged(bool content, IReadOnlyList<string> ids)
    {
        if (content && entry is { } cached && ids.Count > 0 && ids.All(changed => changed == cached.Id))
        {
            return;
        }

        Clear();
    }

    public void Clear()
    {
        Version++;
        entry = null;
    }

    private static string Targets(string markdown) => string.Join('\n', WikiLinks.Find(markdown)
        .Where(link => link.IsEmbed && link.Target.Length > 0 && !WikiIndex.IsMediaTarget(link.Target))
        .Select(link => NotePreviewContext.Key(link.Target)));
}
