using System.Xml.Linq;
using MarkdownMkII.Services;
using MarkdownMkII.Storage;
using Microsoft.Data.Sqlite;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class ErrorMessageTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-errors-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    [Fact]
    public async Task AnExportWithADamagedNoteSaysHowManyNotesWereExported()
    {
        // It was reported as a file open in another program or a full disk, and nothing said the other note was exported.
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        var damaged = await db.CreateAsync("Damaged", "text");
        var fine = await db.CreateAsync("Fine", "text");
        using (var connection = new SqliteConnection("Data Source=" + db.FilePath))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "UPDATE Notes SET Cipher=x'00' WHERE Id='" + damaged.Summary.Id + "'";
            command.ExecuteNonQuery();
        }

        var error = await Record.ExceptionAsync(() => new MarkdownTransfer(db).ExportAsync([damaged.Summary.Id, fine.Summary.Id], Path.Combine(root, "out")));

        Assert.NotNull(error);
        Assert.Equal("ArchiveExportPartial", ErrorMessages.Key(error));
        Assert.Equal("ArchiveExportPartial: 1, 1", ErrorMessages.Text(error));
    }

    [Fact]
    public void AnExportStoppedByALockOrUnlockSaysSoAndCountsTheNotesLeftOut()
    {
        // Notes that failed before the stop are not exported either.
        var stopped = new ExportIncompleteException(new BulkResult(["a", "b"], [], ["c"], 1, 3, false));

        Assert.Equal("ArchiveExportStopped", ErrorMessages.Key(stopped));
        Assert.Equal("ArchiveExportStopped: 2, 4", ErrorMessages.Text(stopped));
    }

    [Theory]
    [InlineData(typeof(InvalidDataException), "ErrorInvalidFile")]
    [InlineData(typeof(UnauthorizedAccessException), "ErrorAccessDenied")]
    [InlineData(typeof(FileNotFoundException), "ErrorNotFound")]
    [InlineData(typeof(DirectoryNotFoundException), "ErrorNotFound")]
    [InlineData(typeof(IOException), "ErrorFileAccess")]
    [InlineData(typeof(FormatException), "ErrorUnexpected")]
    public void FailuresAreExplainedWithoutTheExceptionMessage(Type type, string key)
    {
        // An invalid backup used to show only "notes.db"; messages can also carry paths or note text.
        var exception = (Exception)Activator.CreateInstance(type, "notes.db C:\\Users\\me\\secret.md")!;
        Assert.Equal(key, ErrorMessages.Key(exception));
        Assert.DoesNotContain("notes.db", ErrorMessages.Text(exception));
    }

    [Theory]
    [InlineData("it")]
    [InlineData("en-US")]
    public void EveryExplanationIsLocalized(string language)
    {
        var resources = XDocument.Load(Path.Combine(RepositoryRoot(), "src", "MarkdownMkII.App", "Strings", language, "Resources.resw"));
        var keys = resources.Root!.Elements("data").Select(data => (string?)data.Attribute("name")).ToHashSet();
        foreach (var type in new[] { typeof(InvalidDataException), typeof(UnauthorizedAccessException), typeof(FileNotFoundException), typeof(IOException), typeof(Exception) })
            Assert.Contains(ErrorMessages.Key((Exception)Activator.CreateInstance(type)!), keys);
        foreach (var notExecuted in new[] { 0, 1 })
            Assert.Contains(ErrorMessages.Key(new ExportIncompleteException(new BulkResult([], [], ["a"], 0, notExecuted, false))), keys);
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "MarkdownMkII.slnx")))
                return directory.FullName;
        throw new DirectoryNotFoundException("MarkdownMkII.slnx");
    }
}
