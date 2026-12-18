using MarkdownMkII.Services.Localization;
using MarkdownMkII.Storage;
using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Services;

/// <summary>
/// What a failed operation tells the user. Exception messages are not shown: they are English, technical, and can
/// contain paths or note text. The diagnostic log keeps the details.
/// </summary>
internal static class ErrorMessages
{
    public static string Key(Exception exception) => exception switch
    {
        ExportIncompleteException { Result.NotExecuted: > 0 } => "ArchiveExportStopped",
        ExportIncompleteException => "ArchiveExportPartial",
        UnauthorizedAccessException => "ErrorAccessDenied",
        FileNotFoundException or DirectoryNotFoundException => "ErrorNotFound",
        InvalidDataException => "ErrorInvalidFile",
        IOException => "ErrorFileAccess",
        _ => "ErrorUnexpected"
    };

    /// <summary>The explanation; for an incomplete export, with the number of notes exported and not exported.</summary>
    public static string Text(Exception exception) => exception is ExportIncompleteException { Result: var result }
        ? Strings.Format(Strings.DefaultMap, Key(exception), result.ChangedIds.Count, result.FailedIds.Count + result.NotExecuted)
        : Strings.T(Key(exception));

    /// <summary>Whether a label change failed because another label of that kind already has the name.</summary>
    public static bool IsNameConflict(Exception exception) => exception is SqliteException { SqliteExtendedErrorCode: 2067 };
}
