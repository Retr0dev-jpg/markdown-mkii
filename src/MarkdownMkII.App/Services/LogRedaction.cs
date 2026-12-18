using System.Text.RegularExpressions;

namespace MarkdownMkII.Services;

/// <summary>
/// Keeps local paths, file names and the Windows user name out of the diagnostic log and report, which users
/// paste into public GitHub issues.
/// </summary>
internal static partial class LogRedaction
{
    // A drive, UNC or device root, or a file URI, up to the end of the line or the quote that .NET puts after a path.
    // Names hold spaces and apostrophes (dell'anno, po' di), so a quote ends the path only if it ends a word and the
    // next quote, past those inside words, does not end one too; one that starts a word opens the next quoted text.
    [GeneratedRegex(@"(?:\b[A-Za-z]:[\\/]|\\\\|file:/{2,})(?:[^'""\r\n]|['""](?![\s.,;:)\]]|$)|['""](?=(?:[^'""\r\n]|(?<=\S)['""](?![\s.,;:)\]]|$))*(?<=\S)['""](?:[\s.,;:)\]]|$)))*",
        RegexOptions.IgnoreCase)]
    private static partial Regex AbsolutePath();

    [GeneratedRegex(@"^\.[A-Za-z0-9]{1,8}$")]
    private static partial Regex Extension();

    /// <summary>Replaces each absolute path with <c>&lt;path&gt;</c> plus its extension, so the kind of file stays visible.</summary>
    public static string RedactPaths(string text) => AbsolutePath().Replace(text, match =>
    {
        var name = match.Value[(match.Value.LastIndexOfAny(['\\', '/']) + 1)..];
        var extension = Path.GetExtension(name);
        return "<path>" + (Extension().IsMatch(extension) ? extension : "");
    });

    /// <summary>The exception as logged: with protection configured only its type and HRESULT, since messages can quote note-derived text.</summary>
    public static string Describe(Exception exception, bool privateArchive) =>
        exception.GetType().Name + ": " + (privateArchive ? exception.HResult.ToString("X8") : RedactPaths(exception.Message));

    /// <summary>
    /// Paths inside the profile reveal the Windows user name; they stay recognizable but anonymous. The name itself is
    /// replaced however short it is, but only as a whole word or path segment, so "al" goes from D:\al\ but not from "also".
    /// </summary>
    public static string Anonymize(string value, string profile, string user)
    {
        if (profile.Length > 0) value = value.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        return user.Length == 0 ? value : Regex.Replace(value, @"(?<![\p{L}\p{N}_])" + Regex.Escape(user) + @"(?![\p{L}\p{N}_])", "<user>",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
