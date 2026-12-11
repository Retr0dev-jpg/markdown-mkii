using System.Security.Cryptography;

namespace MarkdownMkII.Services;

/// <summary>Copies of attachments outside the archive: never partial, and reused only while intact.</summary>
public static class AttachmentFiles
{
    /// <summary>Public attachments are named by the SHA-256 of their content, so a cached copy can be verified.</summary>
    public static bool IsIntactCopy(string path, string id)
    {
        try
        {
            using var file = File.OpenRead(path);
            return string.Equals(Convert.ToHexString(SHA256.HashData(file)), id, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Writes through a temporary file next to <paramref name="destination"/> and moves it into place only when the copy
    /// succeeds. On failure the temporary file goes, and so does an empty destination, as a save picker leaves.
    /// </summary>
    public static async Task WriteAsync(string destination, Func<Stream, Task> copy)
    {
        var temporary = destination + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
        try
        {
            await using (var output = File.Create(temporary))
            {
                await copy(output);
            }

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
