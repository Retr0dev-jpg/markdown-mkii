using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Storage;
/// <param name="Root">The folder the user selected (or the file's own folder): links in the file may read only files inside it.</param>
public sealed record ImportCandidate(string Path, string Title, long Size, string? Root = null);
public sealed record ImportResult(IReadOnlyList<string> NoteIds, IReadOnlyList<string> Warnings);
/// <summary>
/// An export that did not write every note, which is not a file error: <see cref="Result"/> lists the notes written and
/// those that failed, and its <see cref="BulkResult.NotExecuted"/> counts the notes a lock or unlock left out.
/// </summary>
public sealed class ExportIncompleteException(BulkResult result) : Exception(result.NotExecuted > 0
    ? "The export stopped because the protected notes were locked or unlocked."
    : "Some notes could not be exported.")
{
    public BulkResult Result => result;
}
public sealed partial class MarkdownTransfer(NoteDatabase database)
{
    /// <summary>Larger Markdown files are not imported: the note is parsed, indexed and copied in memory several times. Same limit as opening a file.</summary>
    public const long MaxNoteFileBytes = DocumentStore.MaxFileBytes;

    public static Task<IReadOnlyList<ImportCandidate>> InspectAsync(IEnumerable<string> paths, CancellationToken token = default) => Task.Run<IReadOnlyList<ImportCandidate>>(() =>
    {
        var result = new List<ImportCandidate>();
        var files = paths.SelectMany(p => Directory.Exists(p)
            ? WorkspaceScanner.EnumerateMarkdownFiles(p).Select(file => (File: file, Root: Path.GetFullPath(p)))
            : [(File: p, Root: Path.GetDirectoryName(Path.GetFullPath(p))!)]);
        foreach (var (path, root) in files.DistinctBy(f => f.File, StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            if (!DocumentStore.IsMarkdown(path) || !File.Exists(path))
                continue;
            result.Add(new(Path.GetFullPath(path), Path.GetFileNameWithoutExtension(path), new FileInfo(path).Length, root));
        }

        return result;
    }, token);
    public Task<ImportResult> ImportAsync(IEnumerable<ImportCandidate> selection, CancellationToken token = default, bool includeAttachments = true)
    {
        var items = selection.ToArray();
        return Task.Run(() => ImportCoreAsync(items, token, includeAttachments), token);
    }

    private async Task<ImportResult> ImportCoreAsync(IEnumerable<ImportCandidate> selection, CancellationToken token, bool includeAttachments)
    {
        var notes = new List<(string Path, string Id, string Root)>();
        var warnings = new List<string>();
        foreach (var item in selection.DistinctBy(i => Path.GetFullPath(i.Path), StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            var root = Path.GetFullPath(item.Root ?? Path.GetDirectoryName(Path.GetFullPath(item.Path))!);
            try
            {
                if (new FileInfo(item.Path).Length > MaxNoteFileBytes)
                {
                    warnings.Add(Path.GetFileName(item.Path) + ": " + new AttachmentTooLargeException(MaxNoteFileBytes).Message);
                    continue;
                }

                var snapshot = await new DocumentStore().LoadAsync(item.Path, token);
                var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(snapshot.Text)));
                var previous = await database.FindImportAsync(item.Path, hash);
                if (previous is not null)
                {
                    notes.Add((item.Path, previous.Summary.Id, root));
                    continue;
                }

                var metadata = ImportMetadata.Read(snapshot.Text);
                var fields = metadata.Fields;
                if (metadata.Warning is not null)
                    warnings.Add(item.Title + ": " + metadata.Warning);
                var title = fields.GetValueOrDefault("title");
                if (string.IsNullOrWhiteSpace(title))
                    title = WikiIndex.NoteTitle(item.Path, snapshot.Text);
                Enum.TryParse<NoteColor>(fields.GetValueOrDefault("mkii_color"), true, out var color);
                var note = await database.ImportNoteAsync(item.Path, hash, string.IsNullOrWhiteSpace(title) ? item.Title : title, snapshot.Text,
                    fields.GetValueOrDefault("category"), fields.GetValueOrDefault("mkii_favorite") == "true", color, metadata.Tags, token);
                notes.Add((item.Path, note.Summary.Id, root));
            }
            // One damaged or refused file is reported; the others are still imported.
            catch (Exception ex)when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                warnings.Add(Path.GetFileName(item.Path) + ": " + ex.Message);
            }
        }

        var imported = new ImportedNotes(notes.Select(n => (n.Path, n.Id)));
        foreach (var(path, noteId, root)in notes)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var note = await database.GetAsync(noteId, token);
                if (note is null)
                    continue;
                var markdown = await RewriteLinksAsync(note.Markdown, path, noteId, root, imported, includeAttachments, warnings, token);
                if (markdown != note.Markdown)
                    await database.SaveAsync(note.Summary.Id, markdown, note.Version, true, token);
            }
            // A note open in the editor and saved meanwhile (NoteConflictException) keeps its text:
            // overwriting it would make the editor's next save fail.
            catch (Exception ex)when (ex is not (OperationCanceledException or OutOfMemoryException))
            {
                warnings.Add(Path.GetFileName(path) + ": " + ex.Message);
            }
        }

        return new(notes.Select(n => n.Id).ToArray(), warnings.Distinct().ToArray());
    }

    // Unresolved targets are reported here, once each.
    private async Task<string> RewriteLinksAsync(string markdown, string path, string noteId, string root, ImportedNotes imported, bool includeAttachments, List<string> warnings, CancellationToken token)
    {
        var replacements = new List<(int Start, int Length, string Text)>();
        foreach (var link in MarkdownReference.Parse(markdown))
        {
            var url = link.Target;
            if (url.Length == 0 || url.StartsWith('#') || !link.Wiki && IsExternal(url))
                continue;
            var parts = url.Split('#', 2);
            var fragment = parts.Length > 1 ? "#" + parts[1] : "";
            var full = ResolvePath(Path.GetDirectoryName(path)!, parts[0]);
            string? target = null;
            if (!link.Image && imported.Find(full, link.Wiki ? ResolvePath(root, parts[0]) : null, link.Wiki ? parts[0] : null) is { } targetId)
                target = "note://" + targetId + fragment;
            else if (link.Wiki && !link.Image)
            {
                var matches = await database.ResolveAsync(parts[0], token);
                if (matches.Count == 1)
                    target = "note://" + matches[0].Id + fragment;
            }

            if (target is null && includeAttachments && full is not null && !DocumentStore.IsMarkdown(full) && IsUnder(root, full) && IsPlainFile(root, full))
            {
                try
                {
                    using var input = File.OpenRead(full);
                    var asset = await database.AddAttachmentAsync(input, Path.GetFileName(full), token, noteId);
                    target = "attachment://" + asset;
                }
                catch (Exception ex)when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
                {
                    warnings.Add(Path.GetFileName(full) + ": " + ex.Message);
                }
            }

            if (target is null)
                warnings.Add(Path.GetFileName(path) + ": " + url);
            else
                replacements.Add((link.Start, link.Length, link.ReplaceWith(target)));
        }

        foreach (var replacement in replacements.OrderByDescending(r => r.Start))
            markdown = markdown.Remove(replacement.Start, replacement.Length).Insert(replacement.Start, replacement.Text);
        return markdown;
    }

    /// <summary>
    /// Notes of one import, found like Obsidian finds them: by path from the linking file, then from the
    /// import folder, then by a file name that is unique among the imported files (any Markdown extension,
    /// a .md file first).
    /// </summary>
    private sealed class ImportedNotes
    {
        private readonly Dictionary<string, string> paths = new(StringComparer.OrdinalIgnoreCase);
        // A null id marks a key shared by different notes. A .md file wins the key over other extensions, as
        // [[notes]] names notes.md in Obsidian even next to notes.txt.
        private readonly Dictionary<string, (string? Id, bool Md)> stems = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, (string? Id, bool Md)> names = new(StringComparer.OrdinalIgnoreCase);

        public ImportedNotes(IEnumerable<(string Path, string Id)> notes)
        {
            foreach (var (path, id) in notes)
            {
                var full = Path.GetFullPath(path);
                paths[full] = id;
                var md = Path.GetExtension(full).Equals(".md", StringComparison.OrdinalIgnoreCase);
                Add(stems, Path.ChangeExtension(full, null), id, md);
                Add(names, Path.GetFileNameWithoutExtension(full), id, md);
            }
        }

        private static void Add(Dictionary<string, (string? Id, bool Md)> map, string key, string id, bool md)
        {
            if (!map.TryGetValue(key, out var existing) || md && !existing.Md)
                map[key] = (id, md);
            else if (md == existing.Md && existing.Id != id)
                map[key] = (null, md);
        }

        /// <param name="fromRoot">The wiki target resolved from the import folder; null for ordinary links.</param>
        /// <param name="wikiTarget">The raw wiki target; null for ordinary links, which need an exact path.</param>
        public string? Find(string? full, string? fromRoot, string? wikiTarget)
        {
            if (full is not null && paths.TryGetValue(full, out var exact))
                return exact;
            if (wikiTarget is null)
                return null;
            foreach (var candidate in new[] { full, fromRoot })
                if (candidate is not null && stems.TryGetValue(candidate, out var stem) && stem.Id is not null)
                    return stem.Id;
            var name = Path.GetFileName(wikiTarget.Replace('\\', '/').TrimEnd('/'));
            if (DocumentStore.IsMarkdown(name))
                name = Path.GetFileNameWithoutExtension(name);
            return names.TryGetValue(name, out var unique) ? unique.Id : null;
        }
    }

    private static bool IsExternal(string url) => !LocalPaths.IsNetworkPath(url) && !Path.IsPathRooted(url)
        && !url.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(url, UriKind.Absolute, out _);

    /// <summary>The local file a link names, inside <paramref name="root"/>; lexical only, so it touches no file.</summary>
    internal static string? LocalTarget(string root, string baseDirectory, string target)
        => ResolvePath(baseDirectory, target) is { } full && IsUnder(Path.GetFullPath(root), full) ? full : null;

    // Untrusted text: network and device paths are refused before anything can reach the file system.
    private static string? ResolvePath(string baseDirectory, string target)
    {
        if (LocalPaths.IsNetworkPath(target))
            return null;
        var local = Uri.UnescapeDataString(target);
        if (target.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(target, UriKind.Absolute, out var uri) || !uri.IsFile || uri.IsUnc)
                return null;
            local = uri.LocalPath;
        }

        if (LocalPaths.IsNetworkPath(local))
            return null;
        try
        {
            return Path.GetFullPath(Path.Combine(baseDirectory, local));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }

    private static bool IsUnder(string root, string path)
        => path.StartsWith(Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    // A symbolic link or junction under the root could point anywhere, so none is followed. Folders are
    // checked from the root down, before any path through them is opened.
    private static bool IsPlainFile(string root, string path)
    {
        var chain = new List<string>();
        for (var item = path; item.Length > Path.TrimEndingDirectorySeparator(root).Length; item = Path.GetDirectoryName(item)!)
            chain.Add(item);
        chain.Reverse();
        foreach (var item in chain)
        {
            FileSystemInfo info = item == path ? new FileInfo(item) : new DirectoryInfo(item);
            if (!info.Exists || info.LinkTarget is not null)
                return false;
        }

        return chain.Count > 0;
    }

    public Task ExportAsync(IEnumerable<string> ids, string folder, CancellationToken token = default) => ExportAsync(ids, folder, null, token);
    internal async Task ExportAsync(IEnumerable<string> ids, string folder, IProgress<BulkProgress>? progress, CancellationToken token = default)
    {
        var selected = ids.Distinct().ToArray();
        foreach (var note in await database.SummariesAsync(selected, token: token))
            if (note.IsLocked) throw new NoteLockedException();
        var result = await ExportDetailedAsync(selected, folder, progress, token);
        token.ThrowIfCancellationRequested();
        // A lock or unlock in the meantime stops the export without cancelling the token.
        if (result.FailedIds.Count > 0 || result.NotExecuted > 0) throw new ExportIncompleteException(result);
    }
    public Task<BulkResult> ExportDetailedAsync(IEnumerable<string> ids, string folder, IProgress<BulkProgress>? progress = null, CancellationToken token = default)
    {
        var selection = ids.Distinct().ToArray();
        return Task.Run(() => ExportCoreAsync(selection, folder, progress, token));
    }
    private async Task<BulkResult> ExportCoreAsync(IReadOnlyList<string> ids, string folder, IProgress<BulkProgress>? progress, CancellationToken token)
    {
        var completed = new List<string>(); var failed = new List<string>();
        var deleted = 0;
        // A lock changes the session: text already decrypted must not be written after it.
        var session = database.SessionVersion;
        bool Locked() => database.SessionVersion != session || token.IsCancellationRequested;
        Directory.CreateDirectory(folder);
        var notes = new List<NoteSummary>();
        foreach (var id in ids)
        {
            if (token.IsCancellationRequested) return new(completed, [], failed, 0, ids.Count, false);
            var n = await database.SummaryAsync(id, token);
            if (n is not null)
                notes.Add(n);
        }

        var paths = new Dictionary<string, string>();
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var note in notes)
        {
            var path = DocumentStore.UniqueMarkdownPath(folder, note.Title);
            // Suffix the chosen file name, not the title: a shortened name could drop a suffix on the title.
            var stem = Path.GetFileNameWithoutExtension(path);
            for (var suffix = 2; File.Exists(path) || Directory.Exists(path) || !reserved.Add(path); suffix++)
                path = Path.Combine(folder, stem + "-" + suffix + ".md");
            paths[note.Id] = path;
        }

        foreach (var summary in notes)
        {
            if (token.IsCancellationRequested) break;
            try
            {
            var note = await database.GetAsync(summary.Id, token);
            if (Locked()) break;
            if (note is null)
            {
                deleted++;
                continue;
            }
            var text = note.Markdown;
            foreach (var link in MarkdownReference.Parse(text).OrderByDescending(r => r.Start))
            {
                var parts = link.Target.Split('#', 2);
                var fragment = parts.Length > 1 ? "#" + parts[1] : "";
                string? target = null;
                if (parts[0].StartsWith("attachment:", StringComparison.OrdinalIgnoreCase))
                {
                    // The id comes from the note text and the name from the archive: neither may shape a path.
                    var id = parts[0][11..].TrimStart('/');
                    if (!AttachmentId().IsMatch(id))
                        continue;
                    var name = await database.AttachmentNameAsync(id, note.Summary.Id);
                    if (name is null || AttachmentPath(Path.Combine(folder, "attachments"), id, name) is not { } destination)
                        continue;
                    var relative = "attachments/" + Path.GetFileName(destination);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    if (!File.Exists(destination))
                    {
                        try
                        {
                            await using var output = File.Create(destination);
                            await database.CopyAttachmentAsync(id, output, token, note.Summary.Id);
                        }
                        catch
                        {
                            File.Delete(destination);
                            throw;
                        }

                        if (Locked()) { File.Delete(destination); throw new OperationCanceledException(token); }
                    }

                    target = relative + fragment;
                }
                else if (parts[0].StartsWith("note:", StringComparison.OrdinalIgnoreCase) && paths.TryGetValue(parts[0][5..].TrimStart('/'), out var path))
                {
                    // Wiki embeds stay ![[...]], which other tools read without URL decoding. A name with a character
                    // wikilink syntax reserves is percent-encoded instead, which the import decodes.
                    var file = Path.GetFileName(path);
                    target = (link.Wiki && link.Embed && !link.Image && file.IndexOfAny(['#', '|', '[', ']', '^']) < 0 ? file : Uri.EscapeDataString(file)) + fragment;
                }
                if (target is not null)
                    text = text.Remove(link.Start, link.Length).Insert(link.Start, link.ReplaceWith(target));
            }

            text = ExportMetadata.Apply(text, note.Summary);
            if (Locked()) break;
            await new DocumentStore().SaveAsync(paths[note.Summary.Id], text, TextFileProfile.Utf8Lf, token);
            completed.Add(summary.Id);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or CryptographicException or NoteLockedException
                or InvalidDataException or KeyNotFoundException or System.Text.Json.JsonException)
            { failed.Add(summary.Id); }
            progress?.Report(new(completed.Count, 0, failed.Count, ids.Count));
        }
        // A note deleted meanwhile is skipped, like one already gone: only the notes a stop left out are not executed.
        return new(completed, [], failed, ids.Count - notes.Count + deleted, notes.Count - completed.Count - failed.Count - deleted, false);
    }

    /// <summary>
    /// The file in <paramref name="folder"/> that receives attachment <paramref name="id"/> outside the archive, or null
    /// for an id the app does not create. The id comes from note text and the name from the archive, so neither may shape
    /// the path: only a plain extension is kept, and the file must stay inside the folder.
    /// </summary>
    public static string? AttachmentPath(string folder, string id, string name)
    {
        if (!AttachmentId().IsMatch(id))
            return null;
        var extension = Path.GetExtension(name);
        var root = Path.GetFullPath(folder);
        var path = Path.GetFullPath(Path.Combine(root, id + (FileExtension().IsMatch(extension) ? extension : "")));
        return IsUnder(root, path) ? path : null;
    }

    // App ids are SHA-256 hex or p-<note id>-<hex>; letters, digits, '-' and '_' cannot leave a folder.
    [GeneratedRegex("^[A-Za-z0-9_-]{1,200}$")]
    private static partial Regex AttachmentId();
    [GeneratedRegex(@"^\.[A-Za-z0-9]{1,10}$")]
    private static partial Regex FileExtension();
}
