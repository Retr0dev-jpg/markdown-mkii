using System.Security.Cryptography;
using MarkdownMkII.Services;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class AttachmentFilesTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "mkii-attachments-" + Guid.NewGuid().ToString("N"));

    public AttachmentFilesTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public async Task AFailedCopyLeavesNoFile()
    {
        var destination = Path.Combine(folder, "contract.pdf");

        await Assert.ThrowsAsync<OperationCanceledException>(() => AttachmentFiles.WriteAsync(destination, async output =>
        {
            await output.WriteAsync(new byte[] { 1, 2, 3 });
            throw new OperationCanceledException();
        }));

        Assert.Empty(Directory.EnumerateFiles(folder));
    }

    [Fact]
    public async Task AFailedCopyRemovesAnEmptyDestinationButKeepsAnExistingFile()
    {
        var picked = Path.Combine(folder, "picked.pdf");
        var existing = Path.Combine(folder, "existing.pdf");
        await File.WriteAllBytesAsync(picked, []);
        await File.WriteAllBytesAsync(existing, [9, 9]);

        static Task Fail(Stream output) => throw new IOException("disk full");
        await Assert.ThrowsAsync<IOException>(() => AttachmentFiles.WriteAsync(picked, Fail));
        await Assert.ThrowsAsync<IOException>(() => AttachmentFiles.WriteAsync(existing, Fail));

        Assert.False(File.Exists(picked));
        Assert.Equal([9, 9], await File.ReadAllBytesAsync(existing));
        Assert.Single(Directory.EnumerateFiles(folder));
    }

    [Fact]
    public async Task ALockWhileTheSavePickerWasOpenLeavesNoFile()
    {
        // The picker creates the empty file as the user confirms; notes were locked while it was open.
        var picked = Path.Combine(folder, "contract.pdf");
        await File.WriteAllBytesAsync(picked, []);
        using var locked = new CancellationTokenSource();
        await locked.CancelAsync();
        var copied = false;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AttachmentFiles.WriteAsync(picked, output =>
        {
            copied = true;
            return output.WriteAsync(new byte[] { 1, 2, 3 }).AsTask();
        }, locked.Token));

        Assert.False(copied);
        Assert.Empty(Directory.EnumerateFiles(folder));
    }

    [Fact]
    public async Task ALockAfterTheCopyStillLeavesNoFile()
    {
        var picked = Path.Combine(folder, "contract.pdf");
        await File.WriteAllBytesAsync(picked, []);
        using var locked = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AttachmentFiles.WriteAsync(picked, async output =>
        {
            await output.WriteAsync(new byte[] { 1, 2, 3 });
            await locked.CancelAsync();
        }, locked.Token));

        Assert.Empty(Directory.EnumerateFiles(folder));
    }

    [Fact]
    public async Task ACompletedCopyReplacesTheDestination()
    {
        var destination = Path.Combine(folder, "photo.png");
        await File.WriteAllBytesAsync(destination, [0]);

        await AttachmentFiles.WriteAsync(destination, output => output.WriteAsync(new byte[] { 1, 2, 3 }).AsTask());

        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(destination));
        Assert.Single(Directory.EnumerateFiles(folder));
    }

    [Fact]
    public async Task OnlyACopyWithTheAttachmentContentIsReused()
    {
        byte[] content = [1, 2, 3, 4];
        var id = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
        var path = Path.Combine(folder, id + ".pdf");

        Assert.False(AttachmentFiles.IsIntactCopy(path, id));
        await File.WriteAllBytesAsync(path, content);
        Assert.True(AttachmentFiles.IsIntactCopy(path, id));
        await File.WriteAllBytesAsync(path, content[..2]);
        Assert.False(AttachmentFiles.IsIntactCopy(path, id));
        await File.WriteAllBytesAsync(path, []);
        Assert.False(AttachmentFiles.IsIntactCopy(path, id));
    }

    [Fact]
    public async Task ACopyOpenInWordIsStillChecked()
    {
        byte[] content = [1, 2, 3, 4];
        var id = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
        var path = Path.Combine(folder, id + ".docx");
        await File.WriteAllBytesAsync(path, content);

        using var word = HoldLikeOffice(path);

        Assert.True(AttachmentFiles.IsIntactCopy(path, id));
    }

    [Fact]
    public async Task ACachedCopyIsRewrittenUnlessAnotherProgramHoldsItOpen()
    {
        // Only Windows refuses to delete a file that another program holds open without FileShare.Delete.
        if (!OperatingSystem.IsWindows()) return;
        byte[] content = [1, 2, 3, 4];
        var id = Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant();
        var path = Path.Combine(folder, id + ".docx");
        var copies = 0;
        Task Copy(Stream output)
        {
            copies++;
            return output.WriteAsync(content).AsTask();
        }

        await AttachmentFiles.EnsureCachedCopyAsync(path, id, Copy);
        await AttachmentFiles.EnsureCachedCopyAsync(path, id, Copy);
        Assert.Equal(1, copies);

        using (var word = HoldLikeOffice(path))
        {
            await AttachmentFiles.EnsureCachedCopyAsync(path, id, Copy);
            // Edited and saved in Word, which still holds it: it cannot be replaced, and Word shows it already.
            word.SetLength(2);
            await AttachmentFiles.EnsureCachedCopyAsync(path, id, Copy);
            Assert.Equal(1, copies);
        }

        await AttachmentFiles.EnsureCachedCopyAsync(path, id, Copy);
        Assert.Equal(2, copies);
        Assert.Equal(content, await File.ReadAllBytesAsync(path));
        Assert.Single(Directory.EnumerateFiles(folder));
    }

    /// <summary>Word and Excel keep an open document under a write handle that lets others only read it.</summary>
    private static FileStream HoldLikeOffice(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
}
