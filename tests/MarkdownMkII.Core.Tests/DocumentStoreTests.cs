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
}
