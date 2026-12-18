using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Markdig.Helpers;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Text;
using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Storage;
public sealed partial class NoteDatabase
{
    // An in-page anchor (#section) normalizes to an empty target: it links no note.
    public static IReadOnlyList<NoteLink> ExtractLinks(string markdown) => MarkdownReference.Parse(markdown).Where(r => !r.Image).Select(r => new NoteLink(NormalizeLinkTarget(r.Target), r.Label, r.Line)).Where(l => l.Target.Length > 0).ToArray();
    private static string NormalizeLinkTarget(string target)
    {
        target = Uri.UnescapeDataString(target.Split('#')[0]);
        if (target.StartsWith("wiki:", StringComparison.OrdinalIgnoreCase))
            target = target[5..].TrimStart('/');
        if (target.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            target = target[..^3];
        return target;
    }

    private static void IndexLinks(SqliteConnection db, string id, string markdown) => IndexLinks(db, id, ExtractLinks(markdown));
    private static void IndexLinks(SqliteConnection db, string id, IReadOnlyList<NoteLink> links)
    {
        // Most saves leave the links as they are; rewriting them would only grow the WAL.
        var stored = new List<NoteLink>();
        using (var cmd = Command(db, "SELECT Target,Label,Line FROM NoteLinks WHERE NoteId=$id ORDER BY rowid", ("$id", id)))
        using (var r = cmd.ExecuteReader())
            while (r.Read()) stored.Add(new(r.GetString(0), r.GetString(1), r.GetInt32(2)));
        if (stored.SequenceEqual(links))
            return;
        Execute(db, "DELETE FROM NoteLinks WHERE NoteId=$id", ("$id", id));
        foreach (var link in links)
            Execute(db, "INSERT INTO NoteLinks(NoteId,Target,Label,Line) VALUES($id,$target,$label,$line)", ("$id", id), ("$target", link.Target), ("$label", link.Label), ("$line", link.Line));
    }

    public Task<IReadOnlyList<NoteSummary>> ResolveAsync(string target, CancellationToken token = default) => Read<IReadOnlyList<NoteSummary>>(db =>
    {
        target = NormalizeLinkTarget(target);
        if (target.Length == 0)
            return [];
        var id = target.StartsWith("note:", StringComparison.OrdinalIgnoreCase) ? target[5..].TrimStart('/') : target;
        List<NoteSummary> Summaries(string rows, params (string, object?)[] parameters)
        {
            using var cmd = Command(db, $"SELECT {SummaryColumns} FROM Catalog n LEFT JOIN CatalogCategories c ON c.Id=n.CategoryId WHERE n.rowid IN({rows}) ORDER BY n.Modified DESC LIMIT 100", parameters);
            using var r = cmd.ExecuteReader();
            var found = new List<NoteSummary>();
            while (r.Read())
                found.Add(Summary(r));
            return found;
        }

        // The catalog title is the session one when present, else the public one (indexed by NotesTitle).
        var result = Summaries($"SELECT rowid FROM main.Notes WHERE Id=$id AND Trashed=0 UNION ALL SELECT rowid FROM main.Notes WHERE Title=$title COLLATE NOCASE AND Trashed=0 AND rowid NOT IN({SessionRows}) UNION ALL SELECT x.rowid FROM session.Metadata m CROSS JOIN main.Notes x ON x.Id=m.Id WHERE m.Title=$title COLLATE NOCASE AND x.Trashed=0",
            ("$id", id), ("$title", target));
        if (result.Count > 0 || target.All(char.IsAscii))
            return result;
        // NOCASE folds only A-Z, so "étude" misses "Étude". LIKE, with non-ASCII letters as wildcards, narrows
        // the title index cheaply before the app's own folding compares.
        return Summaries($"SELECT rowid FROM main.Notes INDEXED BY NotesTitle WHERE Trashed=0 AND Title LIKE $shape ESCAPE '\\' AND normalize_label(Title)=$key AND rowid NOT IN({SessionRows}) UNION ALL SELECT x.rowid FROM session.Metadata m CROSS JOIN main.Notes x ON x.Id=m.Id WHERE m.Title LIKE $shape ESCAPE '\\' AND normalize_label(m.Title)=$key AND x.Trashed=0",
            ("$shape", LikeShape(CleanLabel(target))), ("$key", Normalize(target)));
    }, token);

    private static string LikeShape(string value)
    {
        var shape = new StringBuilder(value.Length);
        foreach (var rune in value.EnumerateRunes())
        {
            if (!rune.IsAscii)
                shape.Append('_');
            else
            {
                if (rune.Value is '%' or '_' or '\\') shape.Append('\\');
                shape.Append((char)rune.Value);
            }
        }

        return shape.ToString();
    }
    public Task<IReadOnlyList<(string Id, string Title, int Line)>> BacklinksAsync(string id, string title) => Read<IReadOnlyList<(string, string, int)>>(db =>
    {
        // One indexed lookup per kind of target (LinksTarget, LinksTargetNoCase), then the linking notes by id.
        // An empty title would match every link indexed with an empty target.
        using var cmd = Command(db, "SELECT DISTINCT n.Id,n.Title,l.Line FROM (SELECT NoteId,Line FROM NoteLinks WHERE Target IN($uri,$short) UNION ALL SELECT NoteId,Line FROM NoteLinks WHERE Target=$title COLLATE NOCASE AND $title<>'' UNION ALL SELECT NoteId,Line FROM session.Links WHERE Target IN($uri,$short) OR Target=$title COLLATE NOCASE AND $title<>'') l CROSS JOIN Catalog n ON n.Id=l.NoteId WHERE n.Trashed=0 LIMIT 200", ("$uri", "note://" + id), ("$short", "note:" + id), ("$title", title.Trim()));
        using var r = cmd.ExecuteReader();
        var result = new List<(string, string, int)>();
        while (r.Read())
            result.Add((r.GetString(0), r.GetString(1), r.GetInt32(2)));
        return result;
    });
    /// <summary>Largest attachment accepted: it is held in memory, encrypted in one piece and stored as one BLOB.</summary>
    public const long MaxAttachmentBytes = 256L * 1024 * 1024;

    public async Task<string> AddAttachmentAsync(Stream input, string name, CancellationToken token = default, string? noteId = null)
    {
        // Read before taking the archive lock, so a slow or large source does not stall saves and reads.
        // Encryption happens off the UI thread; no intermediate plaintext file is created.
        var bytes = await ReadAttachmentAsync(input, token).ConfigureAwait(false);
        try
        {
            return await Write(db =>
            {
                if (noteId is not null) RequireAccess(db, noteId);
                return noteId is not null && Protected(db, noteId) ? AddProtectedAttachment(db, noteId, name, bytes) : AddPublicAttachment(db, name, bytes);
            }, token).ConfigureAwait(false);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    private static async Task<byte[]> ReadAttachmentAsync(Stream input, CancellationToken token)
    {
        var expected = input.CanSeek ? Math.Max(0, input.Length - input.Position) : 0;
        if (expected > MaxAttachmentBytes) throw new AttachmentTooLargeException(MaxAttachmentBytes);
        var buffer = new MemoryStream((int)expected);
        var chunk = new byte[81920];
        byte[]? result = null;
        try
        {
            int read;
            while ((read = await input.ReadAsync(chunk, token).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > MaxAttachmentBytes) throw new AttachmentTooLargeException(MaxAttachmentBytes);
                buffer.Write(chunk, 0, read);
            }
            result = buffer.Length == buffer.Capacity ? buffer.GetBuffer() : buffer.ToArray();
            return result;
        }
        finally
        {
            // Protected attachments are plaintext here.
            CryptographicOperations.ZeroMemory(chunk);
            if (!ReferenceEquals(buffer.GetBuffer(), result)) CryptographicOperations.ZeroMemory(buffer.GetBuffer());
        }
    }

    // Attachments linked from an unprotected note and its revisions. A protected note owns its attachments,
    // which are deleted with it.
    private static List<string> PublicAttachmentLinks(SqliteConnection db, string noteId)
    {
        var result = new List<string>();
        using var cmd = Command(db, "SELECT Markdown FROM Notes WHERE Id=$id AND Protected=0 AND Markdown LIKE '%attachment:%' UNION ALL SELECT r.Markdown FROM Revisions r JOIN Notes n ON n.Id=r.NoteId WHERE r.NoteId=$id AND n.Protected=0 AND r.Markdown LIKE '%attachment:%'", ("$id", noteId));
        using var r = cmd.ExecuteReader();
        while (r.Read()) result.AddRange(AttachmentIds(r.GetString(0)));
        return result;
    }

    // Public attachments have no owner row to cascade from. A candidate goes once no unprotected note or revision
    // links it or shows it by file name (as FindAttachmentAsync resolves the name); attachments never linked yet
    // (just added by the editor) are not candidates. The archive is read once for all of them, and a text is parsed
    // only if it can name one. Returns how many were removed.
    private static int RemoveOrphanedAttachments(SqliteConnection db, IEnumerable<string> candidates)
    {
        var pending = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var id in candidates.Distinct(StringComparer.Ordinal))
            if (Scalar(db, "SELECT Name FROM Attachments WHERE Id=$id AND OwnerId IS NULL", ("$id", id)) is string name)
                pending[id] = name;
        if (pending.Count == 0) return 0;
        var names = new HashSet<string>(pending.Values.Where(name => name.Length > 0), StringComparer.OrdinalIgnoreCase);
        var keys = SearchValues.Create([.. pending.Keys.Where(id => id.Length > 0), .. names], StringComparison.OrdinalIgnoreCase);
        var named = new Dictionary<string, string?>(StringComparer.Ordinal);
        // Every link and image has a '[', and an autolink a '<'.
        using (var cmd = Command(db, "SELECT Markdown FROM Notes WHERE Protected=0 AND (instr(Markdown,'[')>0 OR instr(Markdown,'<')>0) UNION ALL SELECT r.Markdown FROM Revisions r JOIN Notes n ON n.Id=r.NoteId WHERE n.Protected=0 AND (instr(r.Markdown,'[')>0 OR instr(r.Markdown,'<')>0)"))
        using (var r = cmd.ExecuteReader())
            while (pending.Count > 0 && r.Read())
            {
                var text = r.GetString(0);
                if (!MayName(text, keys)) continue;
                foreach (var reference in MarkdownReference.Parse(text))
                {
                    if (reference.Target.StartsWith("attachment:", StringComparison.OrdinalIgnoreCase))
                        pending.Remove(reference.Target[11..].Split('#')[0].TrimStart('/'));
                    else if (ReferencedName(reference) is { } name && names.Contains(name))
                    {
                        if (!named.TryGetValue(name, out var id)) named[name] = id = PublicAttachmentNamed(db, name);
                        if (id is not null) pending.Remove(id);
                    }
                }
            }
        var removed = 0;
        foreach (var id in pending.Keys)
            removed += Execute(db, "DELETE FROM Attachments WHERE Id=$id AND OwnerId IS NULL", ("$id", id));
        return removed;
    }

    // A link can spell an id or a name with character references and backslash escapes, which the Markdown parser
    // undoes in link destinations but not in wikilink targets, and with percent-encoding, which the preview undoes in
    // file names. A text that contains a key in none of these forms names no candidate.
    private static bool MayName(string text, SearchValues<string> keys)
    {
        if (text.AsSpan().ContainsAny(keys)) return true;
        var unescaped = text.AsSpan().ContainsAny('&', '\\') ? HtmlHelper.Unescape(text) : null;
        if (unescaped is not null && unescaped.AsSpan().ContainsAny(keys)) return true;
        return text.Contains('%') && (Uri.UnescapeDataString(text).AsSpan().ContainsAny(keys)
            || unescaped is not null && Uri.UnescapeDataString(unescaped).AsSpan().ContainsAny(keys));
    }

    // The file name a relative image or link shows an attachment by in an archive note, as the preview passes it to
    // FindAttachmentAsync (PreviewBuilder.ResolveMediaUrl); null for a target with a scheme, a full path or a host.
    private static string? ReferencedName(MarkdownReference reference)
    {
        var target = reference.Target;
        if (target.Length == 0 || UriScheme().IsMatch(target) || LocalPaths.IsNetworkPath(target) || Path.IsPathFullyQualified(target))
            return null;
        // A wikilink target ends at its first '#'; a link destination at the last one (LinkResolver.SplitFragment).
        var path = reference.Wiki ? target.Split('#')[0] : LinkResolver.SplitFragment(target).Path;
        var name = AttachmentName(Path.GetFileName(Uri.UnescapeDataString(path).Replace('\\', '/')));
        return name.Length == 0 ? null : name;
    }

    // As LinkResolver.HasScheme: two or more characters, so a drive letter is not a scheme.
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9+.-]+:")]
    private static partial Regex UriScheme();

    // What a file name resolves to when the note has no protected attachment with that name: the newest public one.
    private static string? PublicAttachmentNamed(SqliteConnection db, string name)
        => Scalar(db, "SELECT Id FROM Attachments WHERE OwnerId IS NULL AND Name=$name COLLATE NOCASE ORDER BY rowid DESC LIMIT 1", ("$name", name)) as string;

    public Task CopyAttachmentAsync(string id, Stream destination, CancellationToken token = default, string? noteId = null) => Read(db =>
    {
        var asset = ReadAttachment(db, id, noteId) ?? throw new FileNotFoundException("Attachment not found");
        // A lock cancels the token; decrypted bytes must not reach the destination after that.
        try { token.ThrowIfCancellationRequested(); destination.Write(asset.Bytes); return true; }
        finally { CryptographicOperations.ZeroMemory(asset.Bytes); }
    }, token);
    public Task<string?> AttachmentNameAsync(string id, string? noteId = null) => Read(db =>
    {
        using var cmd = Command(db, "SELECT Name,OwnerId,CipherName FROM Attachments WHERE Id=$id", ("$id", id));
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        if (r.IsDBNull(1)) return r.GetString(0);
        var owner = r.GetString(1);
        if (noteId is not null && owner != noteId) throw new NoteLockedException();
        return WithNoteKey(db, owner, key => NoteCipher.DecryptText(key, (byte[])r[2], Context(owner, "asset-name:" + id)));
    });
    /// <summary>
    /// Resolves a relative image or file reference to an attachment with that file name: first among the
    /// note's own protected attachments, then among public ones, newest first.
    /// </summary>
    public Task<string?> FindAttachmentAsync(string name, string? noteId = null) => Read(db =>
    {
        name = AttachmentName(name);
        if (name.Length == 0) return null;
        if (noteId is not null && Protected(db, noteId) && IsUnlocked)
        {
            var owned = new List<(string Id, byte[] Name)>();
            using (var cmd = Command(db, "SELECT Id,CipherName FROM Attachments WHERE OwnerId=$owner", ("$owner", noteId)))
            using (var r = cmd.ExecuteReader())
                while (r.Read()) owned.Add((r.GetString(0), (byte[])r[1]));
            foreach (var (id, cipher) in owned)
                if (string.Equals(WithNoteKey(db, noteId, key => NoteCipher.DecryptText(key, cipher, Context(noteId, "asset-name:" + id))), name, StringComparison.OrdinalIgnoreCase))
                    return id;
        }

        return PublicAttachmentNamed(db, name);
    });
    public Task<bool> IsProtectedAttachmentAsync(string id) => Read(db => Scalar(db, "SELECT OwnerId FROM Attachments WHERE Id=$id", ("$id", id)) is string);
    public async Task BackupAsync(string destination)
    {
        await InitializeAsync().ConfigureAwait(false);
        await writer.WaitAsync().ConfigureAwait(false);
        try
        {
            await Task.Run(() =>
            {
                using var db = Open();
                if (Convert.ToBoolean(Scalar(db, "SELECT Maintenance FROM Protection WHERE Id=1"))) Scrub(db);
                using var backup = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = destination, Pooling = false }.ToString());
                backup.Open();
                db.BackupDatabase(backup);
            }).ConfigureAwait(false);
        }
        finally
        {
            writer.Release();
        }
    }

    /// <summary>Checks a backup without touching the archive; throws <see cref="InvalidDataException"/> when a restore would refuse it.</summary>
    public Task ValidateRestoreAsync(string source) => Task.Run(() => OpenValidatedBackup(source).Dispose());

    public async Task RestoreAsync(string source)
    {
        await InitializeAsync().ConfigureAwait(false);
        await writer.WaitAsync().ConfigureAwait(false);
        try
        {
            await Task.Run(() =>
            {
                using var backup = OpenValidatedBackup(source);
                using var db = Open();
                ClearSession();
                ForgetAnchor();
                backup.BackupDatabase(db);
                MigrateProtection(db);
                EnsureIndexes(db);
                // Restoring is an explicit choice of an older state: the restored seal becomes the new reference.
                ForgetAnchor();
            }).ConfigureAwait(false);
        }
        finally
        {
            writer.Release();
        }
    }

    /// <summary>
    /// Opens a backup read-only and checks what a restore relies on before anything is replaced: schema version,
    /// integrity, tables and columns, associations, protection settings, views and triggers.
    /// </summary>
    private static SqliteConnection OpenValidatedBackup(string source)
    {
        var backup = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = source, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
        try
        {
            backup.Open();
            var sourceVersion = Convert.ToInt32(Scalar(backup, "PRAGMA user_version"));
            if (sourceVersion is not (1 or 2 or 3) || !Equals(Scalar(backup, "PRAGMA integrity_check"), "ok"))
                throw new InvalidDataException("Invalid archive.");
            foreach (var(table, columns)in new[]
            {
                ("Notes", "Id,Title,Markdown,Preview,Created,Modified,Version,Favorite,Color,CategoryId,Archived,Trashed"),
                ("Categories", "Id,Name,Normalized"),
                ("Tags", "Id,Name,Normalized"),
                ("NoteTags", "NoteId,TagId"),
                ("Revisions", "Id,NoteId,Markdown,Created"),
                ("Attachments", "Id,Name,Data"),
                ("NoteLinks", "NoteId,Target,Label,Line"),
                ("ImportSources", "Source,Hash,NoteId"),
                ("NoteSearch", "Title,Markdown")
            }

            )
                using (var check = Command(backup, $"SELECT {columns} FROM {table} LIMIT 0"))
                using (var reader = check.ExecuteReader())
                {
                }

            if (Scalar(backup, "PRAGMA foreign_key_check")is not null)
                throw new InvalidDataException("Invalid archive associations.");
            if (sourceVersion >= 2)
                foreach (var (table, columns) in new[] { ("PublicMetadataSearch", "Title,Tags,Category"), ("Protection", "ArchiveId,Salt,Iterations,PasswordKey,RecoveryKey,Verifier,HideDetails,IdleMinutes,Maintenance"), ("Notes", "Protected,Cipher,Metadata,WrappedKey"), ("Revisions", "Cipher"), ("Attachments", "OwnerId,CipherName") })
                    using (var check = Command(backup, $"SELECT {columns} FROM {table} LIMIT 0"))
                    using (var reader = check.ExecuteReader()) { }
            if (sourceVersion == 3)
                foreach (var (table, columns) in new[] { ("Integrity", "Kind,Id,Digest"), ("IntegrityPending", "Kind,Id,Row"), ("Protection", "IntegrityKey,IntegritySeal,IntegrityGeneration") })
                    using (var check = Command(backup, $"SELECT {columns} FROM {table} LIMIT 0"))
                    using (var reader = check.ExecuteReader()) { }
            // Checked before the copy: once it replaces the archive, a missing row, view or trigger breaks
            // every later write and the rollback restore too. Integrity triggers are recreated on open.
            if (sourceVersion >= 2 && Convert.ToInt64(Scalar(backup, "SELECT count(*) FROM Protection WHERE Id=1 AND typeof(ArchiveId)='text' AND length(ArchiveId)>0 AND typeof(HideDetails)='integer' AND typeof(IdleMinutes)='integer' AND typeof(Maintenance)='integer'" + (sourceVersion == 3 ? " AND typeof(IntegrityGeneration)='integer'" : ""))) != 1)
                throw new InvalidDataException("Invalid archive protection settings.");
            var required = new List<(string Type, string Name)> { ("trigger", "SearchInsert"), ("trigger", "SearchDelete"), ("trigger", "SearchUpdate") };
            if (sourceVersion >= 2)
                required.AddRange([("view", "PublicSearchValues"), ("trigger", "PublicSearchInsert"), ("trigger", "PublicSearchDelete"), ("trigger", "PublicSearchUpdate"),
                    ("trigger", "PublicSearchTagInsert"), ("trigger", "PublicSearchTagDelete"), ("trigger", "PublicSearchTagRename"), ("trigger", "PublicSearchCategoryRename")]);
            foreach (var (type, name) in required)
                if (Scalar(backup, "SELECT 1 FROM sqlite_master WHERE type=$type AND name=$name", ("$type", type), ("$name", name)) is null)
                    throw new InvalidDataException("Invalid archive structure.");
            return backup;
        }
        catch (SqliteException ex)
        {
            // Not a database, a damaged file, or a missing table or column: as invalid as a failed check.
            backup.Dispose();
            throw new InvalidDataException("Invalid archive.", ex);
        }
        catch
        {
            backup.Dispose();
            throw;
        }
    }
}
