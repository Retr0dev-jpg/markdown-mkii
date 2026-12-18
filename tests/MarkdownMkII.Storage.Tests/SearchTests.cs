using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Storage.Tests;

public sealed class SearchTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-search-tests-" + Guid.NewGuid().ToString("N"));
    private NoteDatabase Database => new(Path.Combine(root, "notes.db"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    [Fact]
    public async Task DecomposedQueriesFindComposedText()
    {
        var db = Database;
        var note = await db.CreateAsync("Note", "Un'étude rapide");
        var decomposed = "e" + (char)0x301 + "tude";

        Assert.Equal(note.Summary.Id, Assert.Single((await db.QueryAsync(new(Search: decomposed))).Items).Id);
    }

    [Fact]
    public async Task EachWordMayMatchADifferentIndex()
    {
        var db = Database;
        var category = await db.AddCategoryAsync("Lavoro");
        var note = await db.CreateAsync("Plan", "budget for next year");
        await db.UpdateMetadataAsync(note.Summary.Id, "Plan", false, NoteColor.None, category, ["finance"]);
        await db.CreateAsync("Unrelated", "budget only");

        Assert.Equal(note.Summary.Id, Assert.Single((await db.QueryAsync(new(Search: "budget finance"))).Items).Id);
        Assert.Equal(note.Summary.Id, Assert.Single((await db.QueryAsync(new(Search: "lavoro budg"))).Items).Id);
        Assert.Empty((await db.QueryAsync(new(Search: "budget missing"))).Items);
        Assert.Equal([note.Summary.Id], await db.QueryIdsAsync(new(Search: "finance year")));
    }

    [Theory]
    [InlineData("\"quoted")]
    [InlineData("a-b")]
    [InlineData("title:x")]
    [InlineData("NEAR(budget year)")]
    [InlineData("(budget")]
    [InlineData("*")]
    [InlineData("budget AND OR NOT")]
    [InlineData("^budget")]
    [InlineData("   ")]
    public async Task QuerySyntaxInSearchTextNeverFails(string search)
    {
        var db = Database;
        await db.CreateAsync("Plan", "budget for next year");

        var page = await db.QueryAsync(new(Search: search));

        Assert.True(page.Items.Count <= 1);
    }
}
