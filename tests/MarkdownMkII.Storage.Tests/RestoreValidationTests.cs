using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Storage.Tests;

/// <summary>A backup that is valid SQLite but lacks parts of the schema must be refused before it replaces anything.</summary>
public sealed class RestoreValidationTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-restore-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    private sealed class MemoryAnchor : IIntegrityAnchor
    {
        private readonly Dictionary<string, byte[]> values = [];
        public byte[]? Load(string archiveId) => values.GetValueOrDefault(archiveId);
        public void Store(string archiveId, byte[] value) => values[archiveId] = value;
        public void Forget(string archiveId) => values.Remove(archiveId);
    }

    [Theory]
    [InlineData("DELETE FROM Protection")]
    [InlineData("UPDATE Protection SET ArchiveId=x'01'")]
    [InlineData("DROP VIEW PublicSearchValues")]
    [InlineData("DROP TRIGGER SearchInsert")]
    [InlineData("DROP TRIGGER PublicSearchTagInsert")]
    [InlineData("DROP TABLE NoteLinks")]
    [InlineData("DROP TABLE Integrity")]
    public async Task APartialBackupIsRefusedAndTheArchiveStaysAsItWas(string damage)
    {
        var db = new NoteDatabase(Path.Combine(root, "notes.db")) { Anchor = new MemoryAnchor() };
        var kept = await db.CreateAsync("Kept", "first");
        var backup = Path.Combine(root, "backup.db");
        await db.BackupAsync(backup);
        var later = await db.CreateAsync("Later", "second");
        using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backup, Pooling = false }.ToString()))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = damage;
            command.ExecuteNonQuery();
        }

        await Assert.ThrowsAsync<InvalidDataException>(() => db.ValidateRestoreAsync(backup));
        await Assert.ThrowsAsync<InvalidDataException>(() => db.RestoreAsync(backup));

        Assert.Equal(2, (await db.QueryAsync(new())).Total);
        Assert.Equal("second", (await db.GetAsync(later.Summary.Id))!.Markdown);
        var created = await db.CreateAsync("After", "third");
        Assert.Single((await db.QueryAsync(new(Search: "third"))).Items);
        Assert.NotNull(await db.GetAsync(kept.Summary.Id));
        Assert.NotNull(await db.GetAsync(created.Summary.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AFileThatIsNotACompleteArchiveIsRefusedAsInvalid(bool truncated)
    {
        var db = new NoteDatabase(Path.Combine(root, "notes.db")) { Anchor = new MemoryAnchor() };
        var kept = await db.CreateAsync("Kept", "first");
        var backup = Path.Combine(root, "backup.db");
        if (truncated)
        {
            await db.BackupAsync(backup);
            var bytes = await File.ReadAllBytesAsync(backup);
            await File.WriteAllBytesAsync(backup, bytes[..(bytes.Length / 2)]);
        }
        else await File.WriteAllTextAsync(backup, "not an archive");

        await Assert.ThrowsAsync<InvalidDataException>(() => db.ValidateRestoreAsync(backup));
        await Assert.ThrowsAsync<InvalidDataException>(() => db.RestoreAsync(backup));

        Assert.Equal(kept.Summary.Id, Assert.Single((await db.QueryAsync(new())).Items).Id);
    }

    [Fact]
    public async Task ACompleteBackupStillRestores()
    {
        var db = new NoteDatabase(Path.Combine(root, "notes.db")) { Anchor = new MemoryAnchor() };
        var kept = await db.CreateAsync("Kept", "first");
        var backup = Path.Combine(root, "backup.db");
        await db.BackupAsync(backup);
        await db.CreateAsync("Later", "second");

        await db.ValidateRestoreAsync(backup);
        Assert.Equal(2, (await db.QueryAsync(new())).Total);
        await db.RestoreAsync(backup);

        Assert.Equal(kept.Summary.Id, Assert.Single((await db.QueryAsync(new())).Items).Id);
    }
}
