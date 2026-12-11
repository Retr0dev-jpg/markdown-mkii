using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Storage.Tests;
public sealed class MarkdownTransferTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-transfer-" + Guid.NewGuid().ToString("N"));
    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    [Fact]
    public async Task ImportExportRoundtripPreservesOriginalsMetadataAssetsAndLinks()
    {
        var input = Path.Combine(root, "input");
        Directory.CreateDirectory(input);
        var a = Path.Combine(input, "A.md");
        var b = Path.Combine(input, "B.md");
        var original = "---\ntitle: Prima\ntags: [uno, due]\ncategory: Lavoro\ncustom:\n  nested: keep\n  list: [1, 2]\n---\n# Prima\n\n[[B|Seconda]]\n\n![foto](photo.png)\n\n`[[ignored]]`\n\n```md\n[[B]]\n```\n";
        await File.WriteAllTextAsync(a, original);
        await File.WriteAllTextAsync(b, "# Seconda\nCorpo");
        await File.WriteAllBytesAsync(Path.Combine(input, "photo.png"), [1, 2, 3, 4]);
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        var transfer = new MarkdownTransfer(db);
        var imported = await transfer.ImportAsync(await MarkdownTransfer.InspectAsync([input]));
        Assert.Empty(imported.Warnings);
        Assert.Equal(2, imported.NoteIds.Count);
        Assert.Equal(original, await File.ReadAllTextAsync(a));
        var first = (await db.ResolveAsync("Prima")).Single();
        var second = (await db.ResolveAsync("Seconda")).Single();
        var note = (await db.GetAsync(first.Id))!;
        Assert.Contains("[Seconda](note://" + second.Id + ")", note.Markdown);
        Assert.Contains("attachment://", note.Markdown);
        Assert.Contains("```md\n[[B]]\n```", note.Markdown);
        Assert.Equal(new[] { "due", "uno" }, note.Summary.Tags);
        var output = Path.Combine(root, "output");
        await transfer.ExportAsync(imported.NoteIds, output);
        var exported = await File.ReadAllTextAsync(Path.Combine(output, "Prima.md"));
        Assert.Contains("custom:\n  nested: keep\n  list: [1, 2]", exported);
        Assert.Contains("[Seconda](Seconda.md)", exported);
        Assert.DoesNotContain("attachment://", exported);
        var other = new NoteDatabase(Path.Combine(root, "other.db"));
        var roundtrip = await new MarkdownTransfer(other).ImportAsync(await MarkdownTransfer.InspectAsync([output]));
        Assert.Empty(roundtrip.Warnings);
        var restored = (await other.GetAsync((await other.ResolveAsync("Prima")).Single().Id))!;
        Assert.Equal("Lavoro", restored.Summary.Category);
        Assert.Equal(note.Summary.Tags, restored.Summary.Tags);
        Assert.Equal(4, (await other.StatsAsync()).Attachments);
    }

    [Fact]
    public async Task ImportedWikiLinksToHeadingsWithSpacesStayLinks()
    {
        var input = Path.Combine(root, "vault");
        Directory.CreateDirectory(input);
        await File.WriteAllTextAsync(Path.Combine(input, "Project.md"), "# Project\n\n## Next steps\n");
        await File.WriteAllTextAsync(Path.Combine(input, "Daily.md"), "See [[Project#Next steps]].\n");
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));

        var result = await new MarkdownTransfer(db).ImportAsync(await MarkdownTransfer.InspectAsync([input]));

        Assert.Empty(result.Warnings);
        var project = Assert.Single(await db.ResolveAsync("Project"));
        var daily = (await db.GetAsync(Assert.Single(await db.ResolveAsync("Daily")).Id))!;
        Assert.Equal("note://" + project.Id, Assert.Single(NoteDatabase.ExtractLinks(daily.Markdown)).Target);
        Assert.Contains("(<note://" + project.Id + "#Next steps>)", daily.Markdown);
    }

    [Fact]
    public async Task WikiLinksResolveByFileNameAnywhereInTheImportedFolder()
    {
        var vault = Path.Combine(root, "vault");
        Directory.CreateDirectory(Path.Combine(vault, "daily"));
        Directory.CreateDirectory(Path.Combine(vault, "projects"));
        Directory.CreateDirectory(Path.Combine(vault, "archive"));
        await File.WriteAllTextAsync(Path.Combine(vault, "projects", "Project X.md"), "# Overview\n");
        await File.WriteAllTextAsync(Path.Combine(vault, "projects", "Plan.markdown"), "# Something else\n");
        await File.WriteAllTextAsync(Path.Combine(vault, "projects", "Notes.md"), "# First notes\n");
        await File.WriteAllTextAsync(Path.Combine(vault, "archive", "Notes.md"), "# Second notes\n");
        await File.WriteAllTextAsync(Path.Combine(vault, "daily", "2024-05-01.md"), "[[Project X]] [[projects/Plan]] [[plan|the plan]] [[Notes]]\n");
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));

        var result = await new MarkdownTransfer(db).ImportAsync(await MarkdownTransfer.InspectAsync([vault]));

        var project = Assert.Single(await db.ResolveAsync("Overview")).Id;
        var plan = Assert.Single(await db.ResolveAsync("Something else")).Id;
        var daily = (await db.GetAsync(Assert.Single(await db.ResolveAsync("2024-05-01")).Id))!;
        Assert.Equal(["note://" + project, "note://" + plan, "note://" + plan], NoteDatabase.ExtractLinks(daily.Markdown).Select(l => l.Target).Take(3));
        Assert.Contains("[[Notes]]", daily.Markdown);
        Assert.Equal(["2024-05-01.md: Notes"], result.Warnings);
    }

    [Fact]
    public async Task WikiLinksPreferTheMdFileToAnotherWithTheSameName()
    {
        var vault = Path.Combine(root, "vault");
        Directory.CreateDirectory(Path.Combine(vault, "sub"));
        Directory.CreateDirectory(Path.Combine(vault, "other"));
        await File.WriteAllTextAsync(Path.Combine(vault, "sub", "notes.md"), "# My notes\n");
        await File.WriteAllTextAsync(Path.Combine(vault, "sub", "notes.txt"), "plain text\n");
        await File.WriteAllTextAsync(Path.Combine(vault, "sub", "a.md"), "[[notes]]\n");
        await File.WriteAllTextAsync(Path.Combine(vault, "other", "c.md"), "[[notes]]\n");
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));

        var result = await new MarkdownTransfer(db).ImportAsync(await MarkdownTransfer.InspectAsync([vault]));

        Assert.Empty(result.Warnings);
        var notes = Assert.Single(await db.ResolveAsync("My notes")).Id;
        foreach (var title in new[] { "a", "c" })
        {
            var note = (await db.GetAsync(Assert.Single(await db.ResolveAsync(title)).Id))!;
            Assert.Equal("note://" + notes, Assert.Single(NoteDatabase.ExtractLinks(note.Markdown)).Target);
        }
    }

    [Fact]
    public async Task AFailedFileLeavesNothingBehindAndTheImportGoesOn()
    {
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "bad.md"), "# Bad\n");
        await File.WriteAllTextAsync(Path.Combine(root, "good.md"), "# Good\n");
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        await db.InitializeAsync();
        using (var connection = new SqliteConnection("Data Source=" + db.FilePath))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TRIGGER RefuseBad BEFORE INSERT ON ImportSources WHEN new.Source LIKE '%BAD.MD' BEGIN SELECT RAISE(ABORT,'refused'); END;";
            command.ExecuteNonQuery();
        }

        var result = await new MarkdownTransfer(db).ImportAsync(await MarkdownTransfer.InspectAsync([root]));

        Assert.Equal("Good", (await db.SummaryAsync(Assert.Single(result.NoteIds)))!.Title);
        Assert.Contains(result.Warnings, w => w.StartsWith("bad.md: ", StringComparison.Ordinal));
        Assert.Empty(await db.ResolveAsync("Bad"));
    }

    [Fact]
    public async Task ADamagedEarlierImportIsReportedWithoutStoppingTheOthers()
    {
        Directory.CreateDirectory(root);
        var first = Path.Combine(root, "first.md");
        await File.WriteAllTextAsync(first, "# First\n");
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        var transfer = new MarkdownTransfer(db);
        await transfer.ImportAsync(await MarkdownTransfer.InspectAsync([first]));
        using (var connection = new SqliteConnection("Data Source=" + db.FilePath))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE Notes SET Cipher=x'00'";
            command.ExecuteNonQuery();
        }
        await File.WriteAllTextAsync(Path.Combine(root, "second.md"), "# Second\n");

        var result = await transfer.ImportAsync(await MarkdownTransfer.InspectAsync([root]));

        Assert.Equal("Second", (await db.SummaryAsync(Assert.Single(result.NoteIds)))!.Title);
        Assert.Contains(result.Warnings, w => w.StartsWith("first.md: ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InPageAnchorsAndReportedLinksAreNotReportedAgain()
    {
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "a.md"), "# A\n\nSee [details](#details) and [[Missing]].\n\n## Details\n");
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));

        var result = await new MarkdownTransfer(db).ImportAsync(await MarkdownTransfer.InspectAsync([root]));

        Assert.Equal(["a.md: Missing"], result.Warnings);
    }

    [Fact]
    public async Task ReimportingAFileWhoseNoteIsInTheTrashCreatesANewNote()
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "a.md");
        await File.WriteAllTextAsync(path, "# A\n");
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        var transfer = new MarkdownTransfer(db);
        var first = Assert.Single((await transfer.ImportAsync(await MarkdownTransfer.InspectAsync([path]))).NoteIds);
        await db.SetStateAsync(first, false, true);

        var second = Assert.Single((await transfer.ImportAsync(await MarkdownTransfer.InspectAsync([path]))).NoteIds);

        Assert.NotEqual(first, second);
        Assert.Equal(second, Assert.Single((await db.QueryAsync(new())).Items).Id);
        Assert.Equal(second, Assert.Single((await transfer.ImportAsync(await MarkdownTransfer.InspectAsync([path]))).NoteIds));
    }

    [Fact]
    public void ReferencesExcludeCodeAndNormalizeWikiWithoutDuplicates()
    {
        var references = NoteDatabase.ExtractLinks("[[Target#Heading|label]] `[[fake]]`\n\n```md\n[[fake]]\n```\n");
        var link = Assert.Single(references);
        Assert.Equal("Target", link.Target);
        Assert.Equal("label", link.Label);
    }

    [Fact]
    public async Task ImportReportsAmbiguousLinksAndMissingAssets()
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "source.md");
        await File.WriteAllTextAsync(path, "[[Duplicate]]\n\n![missing](not-there.png)");
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        await db.CreateAsync("Duplicate");
        await db.CreateAsync("Duplicate");
        var result = await new MarkdownTransfer(db).ImportAsync(await MarkdownTransfer.InspectAsync([path]));
        Assert.Contains(result.Warnings, w => w.Contains("Duplicate"));
        Assert.Contains(result.Warnings, w => w.Contains("not-there.png"));
    }

    [Fact]
    public async Task ExportDoesNotRewriteInternalUrlsInCodeExamples()
    {
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        var target = await db.CreateAsync("Target");
        var source = await db.CreateAsync("Source", "`note://" + target.Summary.Id + "`\n\n[real](note://" + target.Summary.Id + "#heading)");
        var output = Path.Combine(root, "out");
        await new MarkdownTransfer(db).ExportAsync([source.Summary.Id, target.Summary.Id], output);
        var markdown = await File.ReadAllTextAsync(Path.Combine(output, "Source.md"));
        Assert.Contains("`note://" + target.Summary.Id + "`", markdown);
        Assert.Contains("[real](Target.md#heading)", markdown);
    }
}
