using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Storage.Tests;

public sealed class ExportTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-export-tests-" + Guid.NewGuid().ToString("N"));
    private string Output => Path.Combine(root, "out");
    private NoteDatabase Database => new(Path.Combine(root, "notes.db"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    private sealed class InlineProgress(Action<BulkProgress> report) : IProgress<BulkProgress>
    {
        public void Report(BulkProgress value) => report(value);
    }

    private static void Execute(NoteDatabase db, string sql)
    {
        using var connection = new SqliteConnection("Data Source=" + db.FilePath);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    [Fact]
    public async Task WikiEmbedsOfNotesKeepPlainFileNames()
    {
        var db = Database;
        var meeting = await db.CreateAsync("Meeting notes è");
        var source = await db.CreateAsync("Source", "![[note://" + meeting.Summary.Id + "|Meeting notes è]]\n\n[link](note://" + meeting.Summary.Id + ")\n");

        await new MarkdownTransfer(db).ExportAsync([source.Summary.Id, meeting.Summary.Id], Output);

        var exported = await File.ReadAllTextAsync(Path.Combine(Output, "Source.md"));
        Assert.Contains("![[Meeting notes è.md|Meeting notes è]]", exported);
        Assert.Contains("[link](Meeting%20notes%20%C3%A8.md)", exported);
    }
}
