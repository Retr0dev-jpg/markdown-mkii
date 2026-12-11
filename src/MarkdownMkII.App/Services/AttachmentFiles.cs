using System.Security.Cryptography;

namespace MarkdownMkII.Services;

/// <summary>Copies of attachments outside the archive: never partial, and reused only while intact or held open elsewhere.</summary>
public static class AttachmentFiles
{
    private const int SharingViolation = unchecked((int)0x80070020), LockViolation = unchecked((int)0x80070021);

    /// <summary>Public attachments are named by the SHA-256 of their content, so a cached copy can be verified.</summary>
    public static bool IsIntactCopy(string path, string id)
    {
        try
        {
            // Word and Excel keep an open document under a write handle, which a read-only share mode would refuse.
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return string.Equals(Convert.ToHexString(SHA256.HashData(file)), id, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Makes <paramref name="path"/> the copy of the public attachment <paramref name="id"/> to launch: an intact copy is
    /// kept and any other rewritten, except one that another program holds open and will not let go (Word, Excel). That
    /// program shows it already, so it stays as it is.
    /// </summary>
    public static async Task EnsureCachedCopyAsync(string path, string id, Func<Stream, Task> copy)
    {
        // Attachments reach 256 MB: reading and hashing one must not hold up the UI thread.
        if (await Task.Run(() => !IsIntactCopy(path, id) && TryRemoveCopy(path)))
        {
            await WriteAsync(path, copy);
        }
    }

    private static bool TryRemoveCopy(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (IOException ex) when (ex.HResult is SharingViolation or LockViolation)
        {
            return false;
        }
    }

    /// <summary>
    /// Writes through a temporary file next to <paramref name="destination"/> and moves it into place only when the copy
    /// succeeds. On failure or cancellation the temporary file goes, and so does an empty destination, as a save picker
    /// leaves: also when <paramref name="token"/> was cancelled while the picker was open.
    /// </summary>
    public static async Task WriteAsync(string destination, Func<Stream, Task> copy, CancellationToken token = default)
    {
        var temporary = destination + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            token.ThrowIfCancellationRequested();
            await using (var output = File.Create(temporary))
            {
                await copy(output);
            }

            token.ThrowIfCancellationRequested();
            File.Move(temporary, destination, overwrite: true);
        }
        catch
        {
            TryDelete(temporary, onlyIfEmpty: false);
            TryDelete(destination, onlyIfEmpty: true);
            throw;
        }
    }

    private static void TryDelete(string path, bool onlyIfEmpty)
    {
        try
        {
            if (new FileInfo(path) is { Exists: true } file && (!onlyIfEmpty || file.Length == 0))
            {
                file.Delete();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
