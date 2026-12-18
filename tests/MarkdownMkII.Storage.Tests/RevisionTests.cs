using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Storage.Tests;

public sealed class RevisionTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-revision-tests-" + Guid.NewGuid().ToString("N"));
    private NoteDatabase Database => new(Path.Combine(root, "notes.db"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    // Revisions stamped two hours ahead: what the history looks like after the clock is set back.
    private static void MoveRevisionsAhead(NoteDatabase db)
    {
        using var connection = new SqliteConnection("Data Source=" + db.FilePath);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Revisions SET Created=Created+7200000";
        command.ExecuteNonQuery();
    }

    [Fact]
    public async Task ACheckpointAfterTheClockMovedBackIsKeptAndListedFirst()
    {
        var db = Database;
        var note = await db.CreateAsync("Clock", "0");
        for (var i = 1; i < 30; i++)
            note = await db.SaveAsync(note.Summary.Id, i.ToString(), note.Version, true);
        MoveRevisionsAhead(db);

        note = await db.SaveAsync(note.Summary.Id, "after", note.Version, true);

        var revisions = await db.RevisionsAsync(note.Summary.Id);
        Assert.Equal(30, revisions.Count);
        Assert.Equal("after", revisions[0].Markdown);
        Assert.Equal("29", revisions[1].Markdown);
    }

    [Fact]
    public async Task TimedCheckpointsContinueAfterTheClockMovedBack()
    {
        var db = Database;
        var note = await db.CreateAsync("Clock", "first");
        MoveRevisionsAhead(db);

        note = await db.SaveAsync(note.Summary.Id, "second", note.Version);

        Assert.Equal(["second", "first"], (await db.RevisionsAsync(note.Summary.Id)).Select(r => r.Markdown));
    }

    [Fact]
    public async Task SavesWithinAMinuteDoNotAddTimedCheckpoints()
    {
        var db = Database;
        var note = await db.CreateAsync("Clock", "first");
        note = await db.SaveAsync(note.Summary.Id, "second", note.Version);
        Assert.Equal(["first"], (await db.RevisionsAsync(note.Summary.Id)).Select(r => r.Markdown));
    }
}
