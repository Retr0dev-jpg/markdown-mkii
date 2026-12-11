using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Storage.Tests;

public sealed class BulkFailureTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-bulk-failure-tests-" + Guid.NewGuid().ToString("N"));
    private NoteDatabase Database => new(Path.Combine(root, "notes.db"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root))
            Directory.Delete(root, true);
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
    public async Task ADamagedNoteFailsAloneInABulkAction()
    {
        var db = Database;
        var damaged = await db.CreateAsync("Damaged", "text");
        var fine = await db.CreateAsync("Fine", "text");
        Execute(db, "UPDATE Notes SET Cipher=x'00' WHERE Id='" + damaged.Summary.Id + "'");

        var result = await db.ApplyBulkAsync([damaged.Summary.Id, fine.Summary.Id], new(BulkAction.Duplicate));

        Assert.Equal([damaged.Summary.Id], result.FailedIds);
        var copy = Assert.Single(result.CreatedIds);
        Assert.Equal("text", (await db.GetAsync(copy))!.Markdown);
        Assert.Equal(0, result.NotExecuted);
    }

    [Fact]
    public async Task AFailedNoteKeepsThePrivateCatalogOfTheOthers()
    {
        var db = Database;
        await db.ConfigureProtectionAsync("test passphrase for notes");
        var secret = await db.CreateProtectedAsync("Secret title", "hidden");
        var plain = await db.CreateAsync("Plain", "text");

        var result = await db.ApplyBulkAsync([plain.Summary.Id, secret.Summary.Id], new(BulkAction.Category, CategoryId: "missing-category"));

        Assert.Contains(plain.Summary.Id, result.FailedIds);
        Assert.Equal(secret.Summary.Id, Assert.Single(await db.ResolveAsync("Secret title")).Id);
        Assert.Equal("Secret title", (await db.SummaryAsync(secret.Summary.Id))!.Title);
    }
}
