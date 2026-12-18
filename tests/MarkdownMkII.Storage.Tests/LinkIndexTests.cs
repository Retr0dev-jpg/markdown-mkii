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
    public async Task TitlesResolveIgnoringCaseInEveryAlphabet()
    {
        var db = Database;
        var etude = await db.CreateAsync("Étude", "body");
        var uber = await db.CreateAsync("Über 100% Plan_A", "body");
        await db.ConfigureProtectionAsync("test passphrase for notes");
        var secret = await db.CreateProtectedAsync("Ñandú", "hidden");

        Assert.Equal(etude.Summary.Id, Assert.Single(await db.ResolveAsync("étude")).Id);
        Assert.Equal(etude.Summary.Id, Assert.Single(await db.ResolveAsync("ÉTUDE")).Id);
        Assert.Equal(uber.Summary.Id, Assert.Single(await db.ResolveAsync("über  100% plan_a")).Id);
        Assert.Equal(secret.Summary.Id, Assert.Single(await db.ResolveAsync("ñandÚ")).Id);
        Assert.Empty(await db.ResolveAsync("etude"));
        Assert.Empty(await db.ResolveAsync("über 100x plan_a"));
    }

    [Fact]
    public async Task ImportedWikiLinksFindTitlesThatDifferInTheCaseOfAnAccentedLetter()
    {
        Directory.CreateDirectory(root);
        var db = Database;
        var target = await db.CreateAsync("Étude", "body");
        var source = Path.Combine(root, "source.md");
        await File.WriteAllTextAsync(source, "See [[étude]].\n");

        var result = await new MarkdownTransfer(db).ImportAsync(await MarkdownTransfer.InspectAsync([source]));

        Assert.Empty(result.Warnings);
        var note = (await db.GetAsync(Assert.Single(result.NoteIds)))!;
        Assert.Equal("note://" + target.Summary.Id, Assert.Single(NoteDatabase.ExtractLinks(note.Markdown)).Target);
    }

    [Fact]
    public async Task WikiLinksWithTheTableSeparatorAreBacklinksAndResolveOnImport()
    {
        Directory.CreateDirectory(root);
        var db = Database;
        var plan = await db.CreateAsync("Project Plan", "body");
        const string table = "| Link |\n| --- |\n| [[Project Plan\\|Plan]] |\n";
        var index = await db.CreateAsync("Index", table);
        var source = Path.Combine(root, "source.md");
        await File.WriteAllTextAsync(source, table);

        var result = await new MarkdownTransfer(db).ImportAsync(await MarkdownTransfer.InspectAsync([source]));

        Assert.Empty(result.Warnings);
        var imported = (await db.GetAsync(Assert.Single(result.NoteIds)))!;
        Assert.Equal("note://" + plan.Summary.Id, Assert.Single(NoteDatabase.ExtractLinks(imported.Markdown)).Target);
        Assert.Contains(index.Summary.Id, (await db.BacklinksAsync(plan.Summary.Id, "Project Plan")).Select(link => link.Id));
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
