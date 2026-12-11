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
