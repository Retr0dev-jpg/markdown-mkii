using MarkdownMkII.Services.Localization;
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
        UnauthorizedAccessException => "ErrorAccessDenied",
        FileNotFoundException or DirectoryNotFoundException => "ErrorNotFound",
        InvalidDataException => "ErrorInvalidFile",
        IOException => "ErrorFileAccess",
        _ => "ErrorUnexpected"
    };

    public static string Text(Exception exception) => Strings.T(Key(exception));

    /// <summary>Whether a label change failed because another label of that kind already has the name.</summary>
    public static bool IsNameConflict(Exception exception) => exception is SqliteException { SqliteExtendedErrorCode: 2067 };
}
