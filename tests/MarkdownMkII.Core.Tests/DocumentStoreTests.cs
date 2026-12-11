using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class DocumentStoreTests
{
    [Fact]
    public async Task WriteAtomic_Roundtrips_Utf8()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "note.md");
            var store = new DocumentStore();
            await store.SaveAsync(path, "ciao\nmondo");
            var loaded = await store.LoadAsync(path);
            Assert.Equal("ciao\nmondo", loaded.Text);
            Assert.Equal(TextEncodingKind.Utf8, loaded.Profile.Encoding);
            Assert.True(DocumentStore.IsMarkdown(path));
            var stamp = loaded.LastWriteTimeUtc;
            Assert.False(DocumentStore.IsNewerOnDisk(path, stamp));
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(2));
            Assert.True(DocumentStore.IsNewerOnDisk(path, stamp));
            await store.SaveAsync(path, "ciao\nmondo", new TextFileProfile(TextEncodingKind.Utf16Be, NewlineKind.Crlf));
            var again = await store.LoadAsync(path);
            Assert.Equal("ciao\nmondo", again.Text);
            Assert.Equal(TextEncodingKind.Utf16Be, again.Profile.Encoding);
            Assert.Equal(NewlineKind.Crlf, again.Profile.Newline);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task SavingWithLoadedProfileKeepsBomAndCrlfBytes()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "local.md");
            byte[] original = [0xEF, 0xBB, 0xBF, .. "# Titolo\r\n\r\nàèì\r\n"u8];
            await File.WriteAllBytesAsync(path, original);
            var store = new DocumentStore();
            var loaded = await store.LoadAsync(path);
            Assert.Equal("# Titolo\n\nàèì\n", loaded.Text);

            await store.SaveAsync(path, loaded.Text, loaded.Profile);

            Assert.Equal(original, await File.ReadAllBytesAsync(path));
            Assert.Single(Directory.GetFiles(dir));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task EditingAnAnsiFileKeepsItsAccentedBytes()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "appunti.txt");
            byte[] original = [.. "perch"u8, 0xE9, .. " caff"u8, 0xE8, (byte)'\r', (byte)'\n'];
            await File.WriteAllBytesAsync(path, original);
            var store = new DocumentStore();
            var loaded = await store.LoadAsync(path);
            Assert.Equal("perché caffè\n", loaded.Text);

            await store.SaveAsync(path, loaded.Text + "!", loaded.Profile);

            byte[] expected = [.. original, (byte)'!'];
            Assert.Equal(expected, await File.ReadAllBytesAsync(path));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task ChangesWithAnOlderOrNearbyWriteTimeAreDetected()
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "note.md");
            var store = new DocumentStore();
            await store.SaveAsync(path, "today");
            var loaded = await store.LoadAsync(path);
            Assert.False(DocumentStore.IsNewerOnDisk(path, loaded.LastWriteTimeUtc));

            // A version restored from history or copied over the file keeps its older stamp.
            File.SetLastWriteTimeUtc(path, loaded.LastWriteTimeUtc.UtcDateTime.AddDays(-1));
            Assert.True(DocumentStore.IsNewerOnDisk(path, loaded.LastWriteTimeUtc));

            // A formatter that rewrites the file right after a save.
            File.SetLastWriteTimeUtc(path, loaded.LastWriteTimeUtc.UtcDateTime.AddMilliseconds(300));
            Assert.True(DocumentStore.IsNewerOnDisk(path, loaded.LastWriteTimeUtc));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task FilesHeldOpenByAWriterStillLoad()
    {
        await WithDirectory(async dir =>
        {
            var path = Path.Combine(dir, "log.txt");
            await File.WriteAllTextAsync(path, "line");
            await using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            var loaded = await new DocumentStore().LoadAsync(path);
            Assert.Equal("line", loaded.Text);
        });
    }

    [Fact]
    public async Task LongFileNamesCanBeSaved()
    {
        await WithDirectory(async dir =>
        {
            var path = Path.Combine(dir, new string('a', 226) + ".md");
            var store = new DocumentStore();
            await store.SaveAsync(path, "one");
            await store.SaveAsync(path, "two");
            Assert.Equal("two", (await store.LoadAsync(path)).Text);
            Assert.Single(Directory.GetFiles(dir));
        });
    }

    [Fact]
    public async Task OversizedFilesAreRefusedBeforeReading()
    {
        await WithDirectory(async dir =>
        {
            var path = Path.Combine(dir, "huge.txt");
            await using (var stream = File.Create(path))
            {
                stream.SetLength(DocumentStore.MaxFileBytes + 1);
            }

            var error = await Assert.ThrowsAsync<DocumentTooLargeException>(() => new DocumentStore().LoadAsync(path));
            Assert.Equal(DocumentStore.MaxFileBytes + 1, error.Length);
        });
    }

    [Fact]
    public async Task SavingKeepsAttributesAndAlternateStreams()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        await WithDirectory(async dir =>
        {
            var path = Path.Combine(dir, "note.md");
            await File.WriteAllTextAsync(path, "old");
            await File.WriteAllTextAsync(path + ":meta", "kept");
            File.SetAttributes(path, FileAttributes.Hidden);

            await new DocumentStore().SaveAsync(path, "new", TextFileProfile.Utf8Lf);

            Assert.Equal("new", await File.ReadAllTextAsync(path));
            Assert.Equal("kept", await File.ReadAllTextAsync(path + ":meta"));
            Assert.True(File.GetAttributes(path).HasFlag(FileAttributes.Hidden));
            File.SetAttributes(path, FileAttributes.Normal);
        });
    }

    [Fact]
    public async Task SavingThroughASymbolicLinkUpdatesItsTarget()
    {
        await WithDirectory(async dir =>
        {
            var target = Path.Combine(dir, "target.md");
            var link = Path.Combine(dir, "link.md");
            await File.WriteAllTextAsync(target, "old");
            if (!TryCreateSymbolicLink(link, target))
            {
                return;
            }

            var store = new DocumentStore();
            var loaded = await store.LoadAsync(link);
            var saved = await store.SaveAsync(link, "new", loaded.Profile);

            Assert.NotNull(new FileInfo(link).LinkTarget);
            Assert.Equal("new", await File.ReadAllTextAsync(target));
            Assert.False(DocumentStore.IsNewerOnDisk(link, saved.LastWriteTimeUtc));
        });
    }

    [Fact]
    public async Task ChangesToTheFileASymbolicLinkPointsToAreDetected()
    {
        await WithDirectory(async dir =>
        {
            var target = Path.Combine(dir, "target.md");
            var link = Path.Combine(dir, "link.md");
            await File.WriteAllTextAsync(target, "old");
            if (!TryCreateSymbolicLink(link, target))
            {
                return;
            }

            var store = new DocumentStore();
            var loaded = await store.LoadAsync(link);
            Assert.Equal(File.GetLastWriteTimeUtc(target), loaded.LastWriteTimeUtc.UtcDateTime);

            // Another program (a git pull) rewrites the linked file; the link's own write time does not change.
            await File.WriteAllTextAsync(target, "pulled");
            File.SetLastWriteTimeUtc(target, loaded.LastWriteTimeUtc.UtcDateTime.AddMinutes(1));
            Assert.True(DocumentStore.IsNewerOnDisk(link, loaded.LastWriteTimeUtc));

            var saved = await store.SaveAsync(link, "mine", loaded.Profile);
            Assert.Equal(File.GetLastWriteTimeUtc(target), saved.LastWriteTimeUtc.UtcDateTime);
            Assert.False(DocumentStore.IsNewerOnDisk(link, saved.LastWriteTimeUtc));

            File.SetLastWriteTimeUtc(target, saved.LastWriteTimeUtc.UtcDateTime.AddMinutes(1));
            Assert.True(DocumentStore.IsNewerOnDisk(link, saved.LastWriteTimeUtc));
            Assert.Equal(File.GetLastWriteTimeUtc(target), DocumentStore.GetLastWriteTimeUtc(link));
        });
    }

    [Fact]
    public async Task SaveReportsTheStoredProfileAndWriteTime()
    {
        await WithDirectory(async dir =>
        {
            var path = Path.Combine(dir, "ansi.txt");
            await File.WriteAllBytesAsync(path, [0x63, 0x61, 0x66, 0x66, 0xE8]);
            var store = new DocumentStore();
            var loaded = await store.LoadAsync(path);
            Assert.False(DocumentStore.IsNewerOnDisk(path, loaded.LastWriteTimeUtc));

            var saved = await store.SaveAsync(path, "caffè →", loaded.Profile);

            Assert.Equal(TextEncodingKind.Utf8Bom, saved.Profile.Encoding);
            Assert.Equal(File.GetLastWriteTimeUtc(path), saved.LastWriteTimeUtc.UtcDateTime);
            Assert.False(DocumentStore.IsNewerOnDisk(path, saved.LastWriteTimeUtc));
        });
    }

    [Fact]
    public async Task SavingWithoutAProfileKeepsTheExistingOne()
    {
        await WithDirectory(async dir =>
        {
            var path = Path.Combine(dir, "note.md");
            byte[] original = [0xEF, 0xBB, 0xBF, .. "a\r\nb"u8];
            await File.WriteAllBytesAsync(path, original);

            await new DocumentStore().SaveAsync(path, "a\nb");

            Assert.Equal(original, await File.ReadAllBytesAsync(path));
        });
    }

    [Fact]
    public async Task AFailedReplaceLeavesNoTemporaryFile()
    {
        await WithDirectory(async dir =>
        {
            var path = Path.Combine(dir, "locked.md");
            await File.WriteAllTextAsync(path, "old");
            await using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                try
                {
                    await new DocumentStore().SaveAsync(path, "new", TextFileProfile.Utf8Lf);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // Expected on Windows, where the open handle blocks the replacement.
                }
            }

            Assert.Single(Directory.GetFiles(dir));
        });
    }

    [Fact]
    public void MarkdownExtensionsCannotBeChanged()
        => Assert.IsNotType<HashSet<string>>(DocumentStore.MarkdownExtensions);

    private static bool TryCreateSymbolicLink(string link, string target)
    {
        try
        {
            File.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false; // Creating links needs Developer Mode on Windows.
        }
    }

    private static async Task WithDirectory(Func<string, Task> body)
    {
        var dir = Path.Combine(Path.GetTempPath(), "mkii-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            await body(dir);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
