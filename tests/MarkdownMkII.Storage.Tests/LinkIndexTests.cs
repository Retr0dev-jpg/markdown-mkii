using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Storage.Tests;

public sealed class LinkIndexTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-link-index-tests-" + Guid.NewGuid().ToString("N"));
    private NoteDatabase Database => new(Path.Combine(root, "notes.db"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    [Fact]
    public void InPageAnchorsAreNotNoteLinks()
    {
        Assert.Equal(["Other"], NoteDatabase.ExtractLinks("[see](#details) [[#Heading]] [x](Other.md#part)").Select(l => l.Target));
    }

    [Fact]
    public async Task ANoteWithAnEmptyTitleHasNoBacklinksFromAnchors()
    {
        var db = Database;
        var untitled = await db.CreateAsync("", "body");
        var other = await db.CreateAsync("Other", "[see](#details)\n\n## Details\n");
        // Archives indexed before this fix hold empty targets for in-page anchors.
        using (var connection = new SqliteConnection("Data Source=" + db.FilePath))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO NoteLinks(NoteId,Target,Label,Line) VALUES($id,'','see',0)";
            command.Parameters.AddWithValue("$id", other.Summary.Id);
            command.ExecuteNonQuery();
        }

        Assert.Empty(await db.BacklinksAsync(untitled.Summary.Id, ""));
        Assert.Empty(await db.ResolveAsync(""));
        Assert.Empty(await db.ResolveAsync("#details"));
    }
}
