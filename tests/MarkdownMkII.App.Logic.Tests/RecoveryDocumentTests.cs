using MarkdownMkII.Services;
using MarkdownMkII.Storage;
using Microsoft.Data.Sqlite;
using System.Globalization;
using System.Text;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class RecoveryDocumentTests
{
    [Fact]
    public async Task DownloadIsPortableAndDoesNotActivatePreparedCredentials()
    {
        var root = Path.Combine(Path.GetTempPath(), "mkii-recovery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        try
        {
            using var prepared = await db.PrepareCredentialsAsync(CredentialChange.Configure, "", "test recovery passphrase");
            Assert.NotNull(prepared);
            var note = (await db.CreateAsync("Titolo: prova / note?", "body")).Summary;
            var name = RecoveryDocument.FileName(prepared);
            Assert.DoesNotContain(name, c => Path.GetInvalidFileNameChars().Contains(c));
            Assert.DoesNotContain("Titolo", name);
            var file = Path.Combine(root, name);
            await RecoveryDocument.WriteAsync(file, prepared);
            var bytes = await File.ReadAllBytesAsync(file);
            Assert.Equal(new byte[] { 0xef, 0xbb, 0xbf }, bytes[..3]);
            var text = Encoding.UTF8.GetString(bytes);
            Assert.Contains(prepared.ArchiveId, text);
            Assert.DoesNotContain(note.Id, text);
            Assert.DoesNotContain(note.Title, text);
            Assert.Contains(prepared.RecoveryCode, text);
            Assert.Contains("RecoveryInstructions", text);
            Assert.False((await db.ProtectionSettingsAsync()).Configured);
            var error = await Assert.ThrowsAnyAsync<Exception>(() => RecoveryDocument.WriteAsync(root, prepared));
            Assert.True(error is IOException or UnauthorizedAccessException);
            Assert.False((await db.ProtectionSettingsAsync()).Configured);
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RecoveryDocument.WriteAsync(file, prepared, cancelled.Token));
            await db.CancelCredentialsAsync(prepared);
        }
        finally { await db.LockAsync(); SqliteConnection.ClearAllPools(); Directory.Delete(root, true); }
    }

    [Fact]
    public async Task FileNameUsesTheGregorianCalendarInLocalTime()
    {
        var root = Path.Combine(Path.GetTempPath(), "mkii-recovery-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        var culture = CultureInfo.CurrentCulture;
        try
        {
            using var prepared = await db.PrepareCredentialsAsync(CredentialChange.Configure, "", "test recovery passphrase");
            Assert.NotNull(prepared);
            CultureInfo.CurrentCulture = new CultureInfo("th-TH");
            var name = RecoveryDocument.FileName(prepared);
            Assert.EndsWith("-" + prepared.Created.ToLocalTime().ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt", name);
            Assert.StartsWith("MarkdownMkII-RecoveryFileStem-" + prepared.ArchiveId[..8], name);
            await db.CancelCredentialsAsync(prepared);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            await db.LockAsync(); SqliteConnection.ClearAllPools(); Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task FailedWriteKeepsThePreviousFileAndLeavesNoTemporaryCopy()
    {
        var root = Path.Combine(Path.GetTempPath(), "mkii-recovery-" + Guid.NewGuid().ToString("N"));
        var folder = Path.Combine(root, "out");
        Directory.CreateDirectory(folder);
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        try
        {
            using var prepared = await db.PrepareCredentialsAsync(CredentialChange.Configure, "", "test recovery passphrase");
            Assert.NotNull(prepared);
            var file = Path.Combine(folder, "code.txt");
            await File.WriteAllTextAsync(file, "previous");
            // Only Windows refuses to replace a file that another program holds open; Unix renames over it.
            if (OperatingSystem.IsWindows())
            {
                using (new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    var error = await Assert.ThrowsAnyAsync<Exception>(() => RecoveryDocument.WriteAsync(file, prepared));
                    Assert.True(error is IOException or UnauthorizedAccessException);
                }
                Assert.Equal("previous", await File.ReadAllTextAsync(file));
                Assert.Equal([file], Directory.GetFiles(folder));
            }

            await RecoveryDocument.WriteAsync(file, prepared);
            Assert.Contains(prepared.RecoveryCode, await File.ReadAllTextAsync(file));
            Assert.Equal([file], Directory.GetFiles(folder));
            await db.CancelCredentialsAsync(prepared);
        }
        finally { await db.LockAsync(); SqliteConnection.ClearAllPools(); Directory.Delete(root, true); }
    }
}
