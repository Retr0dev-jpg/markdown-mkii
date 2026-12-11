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
}
