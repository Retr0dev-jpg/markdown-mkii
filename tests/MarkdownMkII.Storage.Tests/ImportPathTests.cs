using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Storage.Tests;

/// <summary>Imported Markdown is untrusted: its links may only read files inside the folder the user chose.</summary>
public sealed class ImportPathTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-import-path-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    private async Task<(NoteDatabase Db, ImportResult Result)> ImportAsync(string selected, bool attachments = true)
    {
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        var result = await new MarkdownTransfer(db).ImportAsync(await MarkdownTransfer.InspectAsync([selected]), includeAttachments: attachments);
        return (db, result);
    }

    [Fact]
    public async Task LinksThatLeaveTheImportedFolderAreNotRead()
    {
        var vault = Path.Combine(root, "vault");
        Directory.CreateDirectory(Path.Combine(vault, "notes"));
        Directory.CreateDirectory(Path.Combine(vault, "assets"));
        var secret = Path.Combine(root, "secret.png");
        await File.WriteAllBytesAsync(secret, [9, 9, 9, 9]);
        await File.WriteAllBytesAsync(Path.Combine(vault, "assets", "inside.png"), [1, 2, 3]);
        await File.WriteAllTextAsync(Path.Combine(vault, "notes", "a.md"),
            "![up](../../secret.png)\n\n![abs](<" + secret.Replace('\\', '/') + ">)\n\n![ok](../assets/inside.png)\n");

        var (db, result) = await ImportAsync(vault);

        var markdown = (await db.GetAsync(Assert.Single(result.NoteIds)))!.Markdown;
        Assert.Contains("../../secret.png", markdown);
        Assert.Contains(secret.Replace('\\', '/'), markdown);
        Assert.DoesNotContain("../assets/inside.png", markdown);
        Assert.Equal(3, (await db.StatsAsync()).Attachments);
        Assert.Equal(2, result.Warnings.Count(w => w.Contains("secret.png")));
    }

    [Fact]
    public async Task ASingleFileCannotReachOutsideItsFolder()
    {
        var folder = Path.Combine(root, "downloads");
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(root, "private.txt.png"), [7]);
        var note = Path.Combine(folder, "note.md");
        await File.WriteAllTextAsync(note, "[x](../private.txt.png)\n");

        var (db, result) = await ImportAsync(note);

        Assert.Equal(0, (await db.StatsAsync()).Attachments);
        Assert.Contains(result.Warnings, w => w.Contains("private.txt.png"));
    }

    [Theory]
    [InlineData("//attacker.invalid/share/p.png")]
    [InlineData("\\\\attacker.invalid\\share\\p.png")]
    [InlineData("%5C%5Cattacker.invalid%5Cshare%5Cp.png")]
    [InlineData("file://attacker.invalid/share/p.png")]
    [InlineData("//./pipe/mkii-test")]
    [InlineData("\\\\?\\C:\\Windows\\win.ini")]
    public void NetworkAndDevicePathsAreRejectedBeforeAnyFileAccess(string target)
    {
        Assert.Null(MarkdownTransfer.LocalTarget(root, root, target));
    }

    [Theory]
    [InlineData("img/a.png", "img\\a.png")]
    [InlineData("img%20dir/a%20b.png", "img dir\\a b.png")]
    [InlineData("sub/../a.png", "a.png")]
    public void RelativeTargetsResolveInsideTheRoot(string target, string expected)
    {
        Assert.Equal(Path.Combine(root, expected.Replace('\\', Path.DirectorySeparatorChar)), MarkdownTransfer.LocalTarget(root, root, target));
    }

    [Theory]
    [InlineData("../outside.png")]
    [InlineData("/Windows/win.ini")]
    [InlineData("file:///etc/passwd")]
    public void TargetsOutsideTheRootAreRejected(string target)
    {
        Assert.Null(MarkdownTransfer.LocalTarget(root, root, target));
    }

    // Drive letters name a root only on Windows; elsewhere C:/Windows is a relative folder name.
    [Theory]
    [InlineData("C:/Windows/win.ini")]
    [InlineData("file:///C:/Windows/win.ini")]
    public void DrivePathsOutsideTheRootAreRejected(string target)
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Null(MarkdownTransfer.LocalTarget(root, root, target));
    }

    [Fact]
    public async Task LinkedFoldersInsideTheRootAreNotFollowed()
    {
        var vault = Path.Combine(root, "vault");
        var outside = Path.Combine(root, "outside");
        Directory.CreateDirectory(vault);
        Directory.CreateDirectory(outside);
        await File.WriteAllBytesAsync(Path.Combine(outside, "key.png"), [5]);
        try { Directory.CreateSymbolicLink(Path.Combine(vault, "assets"), outside); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { return; }
        await File.WriteAllTextAsync(Path.Combine(vault, "a.md"), "![k](assets/key.png)\n");

        var (db, result) = await ImportAsync(vault);

        Assert.Equal(0, (await db.StatsAsync()).Attachments);
        Assert.Contains(result.Warnings, w => w.Contains("key.png"));
    }
}
