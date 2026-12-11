using MarkdownMkII.Storage;
using MarkdownMkII.Services.Localization;

namespace MarkdownMkII.Services;

/// <summary>
/// The recovery file holds only the archive id, the creation time, the code and instructions: it is
/// stored apart from the archive, so it must not reveal note titles or identifiers.
/// </summary>
internal static class RecoveryDocument
{
    /// <summary>Writes through a temporary file, so a failed or cancelled write never leaves a partial code at the destination.</summary>
    public static async Task WriteAsync(string path, PreparedCredentials credentials, CancellationToken token = default)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, Format(credentials), new System.Text.UTF8Encoding(true), token);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally { Discard([temporary]); }
    }

    /// <summary>Deletes files holding a code that was never activated; returns those that could not be deleted.</summary>
    public static List<string> Discard(IEnumerable<string> paths)
    {
        var failed = new List<string>();
        foreach (var path in paths)
        {
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                DiagnosticsService.LogError("Security", "Unused recovery file not deleted", ex);
                failed.Add(path);
            }
        }
        return failed;
    }

    public static string FileName(PreparedCredentials credentials)
        => $"MarkdownMkII-Recupero-{credentials.ArchiveId[..8]}-{credentials.Created:yyyyMMdd-HHmmss}.txt";

    public static string Format(PreparedCredentials credentials)
    {
        var lines = new List<string>
        {
            "Markdown MkII — " + Strings.T("SecurityRecoveryCode"), "", Strings.T("RecoveryArchive") + ": " + credentials.ArchiveId,
            Strings.T("RecoveryCreated") + ": " + credentials.Created.ToString("O"),
            "", Strings.T("SecurityRecoveryCode"), credentials.RecoveryCode, "", Strings.T("RecoveryInstructions")
        };
        return string.Join("\r\n", lines) + "\r\n";
    }
}
