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

    // '#' starts a heading in a wikilink and ']' ends it, so these names are percent-encoded, which the import decodes.
    [Fact]
    public async Task WikiEmbedsOfNamesWithWikiSyntaxRoundTrip()
    {
        var db = Database;
        string[] titles = ["Meeting #3", "[WIP] Spec", "A|B", "Note ^1"];
        var embedded = new List<string>();
        foreach (var title in titles)
            embedded.Add((await db.CreateAsync(title, "body")).Summary.Id);
        var index = await db.CreateAsync("Index", string.Concat(embedded.Select(id => "![[note://" + id + "|Part]]\n\n")));

        await new MarkdownTransfer(db).ExportAsync([index.Summary.Id, .. embedded], Output);

        Assert.Contains("![[Meeting%20%233.md|Part]]", await File.ReadAllTextAsync(Path.Combine(Output, "Index.md")));
        var other = new NoteDatabase(Path.Combine(root, "other.db"));
        var imported = await new MarkdownTransfer(other).ImportAsync(await MarkdownTransfer.InspectAsync([Output]));
        Assert.Empty(imported.Warnings);
        var ids = new Dictionary<string, string>();
        foreach (var id in imported.NoteIds)
            ids.Add((await other.SummaryAsync(id))!.Title, id);
        var restored = (await other.GetAsync(ids["Index"]))!;
        foreach (var title in titles)
            Assert.Contains("![[note://" + ids[title] + "|Part]]", restored.Markdown);
    }

    [Fact]
    public async Task AttachmentIdsAndExtensionsFromTheArchiveCannotNameOtherFiles()
    {
        var db = Database;
        await db.InitializeAsync();
        var hash = new string('a', 64);
        Execute(db, "INSERT INTO Attachments(Id,Name,Data) VALUES('../../evil','x.png',x'01'),('" + hash + "','x.p:ng',x'02')");
        var note = await db.CreateAsync("Note", "![a](attachment://../../evil)\n\n![b](attachment://" + hash + ")\n");

        await new MarkdownTransfer(db).ExportAsync([note.Summary.Id], Output);

        Assert.False(File.Exists(Path.Combine(root, "evil.png")));
        Assert.False(File.Exists(Path.GetFullPath(Path.Combine(Output, "attachments", "../../evil.png"))));
        Assert.Equal([hash], Directory.GetFiles(Path.Combine(Output, "attachments")).Select(Path.GetFileName));
        var exported = await File.ReadAllTextAsync(Path.Combine(Output, "Note.md"));
        Assert.Contains("(attachment://../../evil)", exported);
        Assert.Contains("(attachments/" + hash + ")", exported);
    }

    [Fact]
    public async Task AnExportStoppedByASessionChangeIsAnError()
    {
        var db = Database;
        await db.ConfigureProtectionAsync("test passphrase for notes");
        var ids = new List<string>();
        for (var i = 0; i < 3; i++)
            ids.Add((await db.CreateAsync("Note " + i, "text")).Summary.Id);

        var error = await Assert.ThrowsAsync<IOException>(() => new MarkdownTransfer(db).ExportAsync(ids, Output,
            new InlineProgress(_ => db.LockAsync().GetAwaiter().GetResult())));

        Assert.Single(Directory.GetFiles(Output, "*.md"));
        Assert.DoesNotContain("could not be exported", error.Message);
    }

    [Fact]
    public async Task ADamagedNoteFailsAloneAndTheOthersAreExported()
    {
        var db = Database;
        var damaged = await db.CreateAsync("Damaged", "text");
        var fine = await db.CreateAsync("Fine", "text");
        Execute(db, "UPDATE Notes SET Cipher=x'00' WHERE Id='" + damaged.Summary.Id + "'");

        var result = await new MarkdownTransfer(db).ExportDetailedAsync([damaged.Summary.Id, fine.Summary.Id], Output);

        Assert.Equal([damaged.Summary.Id], result.FailedIds);
        Assert.Equal([fine.Summary.Id], result.ChangedIds);
        Assert.True(File.Exists(Path.Combine(Output, "Fine.md")));
        await Assert.ThrowsAsync<IOException>(() => new MarkdownTransfer(db).ExportAsync([damaged.Summary.Id, fine.Summary.Id], Path.Combine(root, "again")));
    }

    [Fact]
    public async Task NotesWithTheSameTitleNeverOverwriteFiles()
    {
        var db = Database;
        var first = await db.CreateAsync("Same", "one");
        var second = await db.CreateAsync("Same", "two");
        Directory.CreateDirectory(Output);
        await File.WriteAllTextAsync(Path.Combine(Output, "Same-2.md"), "keep");

        await new MarkdownTransfer(db).ExportAsync([first.Summary.Id, second.Summary.Id], Output);

        Assert.Equal("keep", await File.ReadAllTextAsync(Path.Combine(Output, "Same-2.md")));
        Assert.Equal(3, Directory.GetFiles(Output, "*.md").Length);
    }
}
