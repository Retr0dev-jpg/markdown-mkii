using MarkdownMkII.Services;
using MarkdownMkII.Storage;
using Microsoft.Data.Sqlite;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class LabelErrorTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-labels-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task OnlyARenameToAnExistingNameIsReportedAsANameConflict()
    {
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        await db.AddCategoryAsync("Work");
        var home = await db.AddCategoryAsync("Home");

        var conflict = await Record.ExceptionAsync(() => db.RenameLabelAsync(true, home, "work"));

        Assert.NotNull(conflict);
        Assert.True(ErrorMessages.IsNameConflict(conflict));
        Assert.False(ErrorMessages.IsNameConflict(new IOException("There is not enough space on the disk.")));
        Assert.False(ErrorMessages.IsNameConflict(new ArgumentException("A name is required.")));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }
}
