using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Storage.Tests;

public sealed class CategoryTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-category-tests-" + Guid.NewGuid().ToString("N"));
    private NoteDatabase Database => new(Path.Combine(root, "notes.db"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    [Fact]
    public async Task FiltersUsePrivateValuesWhileUnlockedAndPublicOnesWhileLocked()
    {
        var db = Database;
        await db.ConfigureProtectionAsync("test passphrase for notes");
        var work = await db.AddCategoryAsync("Lavoro");
        var secret = await db.CreateProtectedAsync("Segreto", "hidden");
        await db.SetProtectionSettingsAsync(true, 5);
        await db.UpdateMetadataAsync(secret.Summary.Id, "Segreto", true, NoteColor.None, work, ["x"]);
        var marked = await db.CreateAsync("Marked", "text");
        await db.UpdateMetadataAsync(marked.Summary.Id, "Marked", true, NoteColor.None, work, ["x"]);
        var plain = await db.CreateAsync("Plain", "text");
        async Task<string[]> Ids(NoteQuery query) => (await db.QueryAsync(query)).Items.Select(n => n.Id).Order().ToArray();
        string[] Sorted(params string[] ids) => ids.Order().ToArray();

        Assert.Equal(Sorted(secret.Summary.Id, marked.Summary.Id), await Ids(new(Collection: NoteCollection.Favorites)));
        Assert.Equal(Sorted(secret.Summary.Id, marked.Summary.Id), await Ids(new(CategoryId: work)));
        Assert.Equal(Sorted(plain.Summary.Id), await Ids(new(CategoryId: "")));
        Assert.Equal(Sorted(secret.Summary.Id, marked.Summary.Id), await Ids(new(Tag: "X")));
        Assert.Equal(2, Assert.Single(await db.LabelsAsync(true)).Count);
        Assert.Equal(secret.Summary.Id, Assert.Single(await db.ResolveAsync("segreto")).Id);

        await db.LockAsync();

        Assert.Equal(Sorted(marked.Summary.Id), await Ids(new(Collection: NoteCollection.Favorites)));
        Assert.Equal(Sorted(marked.Summary.Id), await Ids(new(CategoryId: work)));
        Assert.Equal(Sorted(secret.Summary.Id, plain.Summary.Id), await Ids(new(CategoryId: "")));
        Assert.Equal(Sorted(marked.Summary.Id), await Ids(new(Tag: "x")));
        Assert.Equal(1, Assert.Single(await db.LabelsAsync(true)).Count);
        Assert.Empty(await db.ResolveAsync("segreto"));
    }

    [Fact]
    public async Task ACategoryOnlyHiddenProtectedNotesUseCanBeGivenToPublicNotes()
    {
        var db = Database;
        await db.ConfigureProtectionAsync("test passphrase for notes");
        var secret = await db.CreateProtectedAsync("Secret", "hidden");
        await db.SetProtectionSettingsAsync(true, 5);
        await db.SetPrivateCategoryAsync(secret.Summary.Id, "Salute");
        var category = Assert.Single(await db.LabelsAsync(true));
        var plain = await db.CreateAsync("Plain", "text");
        var other = await db.CreateAsync("Other", "text");

        await db.UpdateMetadataAsync(plain.Summary.Id, "Plain", false, NoteColor.None, category.Id, []);
        var bulk = await db.ApplyBulkAsync([other.Summary.Id], new(BulkAction.Category, CategoryId: category.Id));

        Assert.Empty(bulk.FailedIds);
        foreach (var id in new[] { plain.Summary.Id, other.Summary.Id })
        {
            var summary = (await db.SummaryAsync(id))!;
            Assert.Equal(category.Id, summary.CategoryId);
            Assert.Equal("Salute", summary.Category);
        }
        var label = Assert.Single(await db.LabelsAsync(true));
        Assert.Equal((category.Id, "Salute", 3), (label.Id, label.Name, label.Count));
        await db.LockAsync();
        Assert.Equal("Salute", (await db.SummaryAsync(plain.Summary.Id))!.Category);
    }
}
