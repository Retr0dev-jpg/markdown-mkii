namespace MarkdownMkII.Storage;
public sealed partial class NoteDatabase
{
    internal Task<NoteDocument?> FindImportAsync(string path, string hash) => Read(db =>
    {
        var id = Scalar(db, "SELECT NoteId FROM ImportSources WHERE Source=$source AND Hash=$hash", ("$source", Path.GetFullPath(path).ToUpperInvariant()), ("$hash", hash)) as string;
        return id is null ? null : Get(db, id);
    });

    /// <summary>Creates an imported note with its labels and import record in one transaction, so a failure leaves nothing behind.</summary>
    internal Task<NoteDocument> ImportNoteAsync(string path, string hash, string title, string markdown, string? category, bool favorite, NoteColor color, IEnumerable<string> tags, CancellationToken token = default) => Write(db =>
    {
        var id = InsertNote(db, title, markdown);
        var categoryId = string.IsNullOrWhiteSpace(category) ? null : EnsureLabel(db, "Categories", category);
        UpdateMetadata(db, id, CleanLabel(title), favorite, color, categoryId, tags);
        Execute(db, "INSERT OR REPLACE INTO ImportSources(Source,Hash,NoteId) VALUES($source,$hash,$id)", ("$source", Path.GetFullPath(path).ToUpperInvariant()), ("$hash", hash), ("$id", id));
        return Get(db, id)!;
    }, token);
}
