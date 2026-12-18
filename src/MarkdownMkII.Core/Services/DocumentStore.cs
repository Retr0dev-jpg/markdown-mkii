using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Services;

public sealed class DocumentSnapshot
{
    public required string Path { get; init; }

    public required string Text { get; init; }

    public TextFileProfile Profile { get; init; } = TextFileProfile.Utf8Lf;

    public DateTimeOffset LastWriteTimeUtc { get; init; }
}

/// <summary>The file is larger than <see cref="DocumentStore.MaxFileBytes"/>.</summary>
public sealed class DocumentTooLargeException(string filePath, long length) : IOException(FormattableString.Invariant(
    $"The file is too large to open ({length / (1024 * 1024)} MB; the limit is {DocumentStore.MaxFileBytes / (1024 * 1024)} MB)."))
{
    public string FilePath { get; } = filePath;

    public long Length { get; } = length;
}

/// <summary>
/// Atomic reads and writes of Markdown files. No WinRT dependency: testable on Linux.
/// </summary>
public sealed class DocumentStore
{
    /// <summary>Larger files are refused: decoding and editing them would exhaust memory and freeze the editor.</summary>
    public const long MaxFileBytes = 50L * 1024 * 1024;

    // Leaves room for " 999.md" within the 255-character limit of a file name.
    private const int MaxStemLength = 200;

    private readonly SemaphoreSlim gate = new(1, 1);

    public static IReadOnlySet<string> MarkdownExtensions { get; } =
        new[] { ".md", ".markdown", ".mdown", ".mkd", ".txt" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    public async Task<DocumentSnapshot> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                // The stamp comes first, so a write during or after the read shows up as a change before saving.
                var stamp = GetLastWriteTimeUtc(path);
                var bytes = await ReadAsync(path, cancellationToken).ConfigureAwait(false);
                if (attempt < 3 && GetLastWriteTimeUtc(path) != stamp)
                {
                    continue;
                }

                var (text, profile) = TextFileCodec.Decode(bytes);
                return new DocumentSnapshot
                {
                    Path = path,
                    Text = text,
                    Profile = profile,
                    LastWriteTimeUtc = stamp
                };
            }
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Writes the file atomically. Without a profile an existing file keeps its encoding and line endings (UTF-8 LF
    /// for a new one). Returns what was stored: text Windows-1252 cannot represent is saved as UTF-8 with a BOM.
    /// </summary>
    public async Task<DocumentSnapshot> SaveAsync(string path, string text, TextFileProfile? profile = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        text ??= string.Empty;
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var (written, stamp) = await Task.Run(() => Write(path, text, profile), cancellationToken).ConfigureAwait(false);
            return new DocumentSnapshot
            {
                Path = path,
                Text = text,
                Profile = written,
                LastWriteTimeUtc = stamp
            };
        }
        finally
        {
            gate.Release();
        }
    }

    public static string UniqueMarkdownPath(string directory, string stem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        stem = string.IsNullOrWhiteSpace(stem) ? "note" : stem.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            stem = stem.Replace(invalid, '-');
        }

        // Both separators, so a name exported on Linux is still valid on Windows; the stem stays in the directory.
        stem = stem.Replace('\\', '-').Replace('/', '-');
        if (stem.Length > MaxStemLength)
        {
            // A hash of the whole title keeps long titles that differ only at the end apart.
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stem)))[..8];
            var cut = MaxStemLength - hash.Length - 1;
            cut -= char.IsHighSurrogate(stem[cut - 1]) ? 1 : 0;
            stem = stem[..cut] + "-" + hash;
        }

        if (string.IsNullOrWhiteSpace(stem) || stem is "." or "..")
        {
            stem = "note";
        }

        if (IsDeviceName(stem))
        {
            stem = "_" + stem;
        }

        var path = Path.Combine(directory, stem + ".md");
        var index = 2;
        while (File.Exists(path) || Directory.Exists(path))
        {
            path = Path.Combine(directory, stem + " " + index + ".md");
            index++;
        }

        return path;
    }

    public static bool IsMarkdown(string path)
        => MarkdownExtensions.Contains(Path.GetExtension(path));

    /// <summary>Writes atomically; without a profile an existing file keeps its encoding and line endings.</summary>
    public static void WriteAtomic(string path, string text, TextFileProfile? profile = null) => Write(path, text, profile);

    /// <summary>
    /// True when the file on disk is no longer the version last read or written: its write time differs from
    /// <paramref name="knownUtc"/>, which must come from <see cref="LoadAsync"/>, <see cref="SaveAsync"/> or
    /// <see cref="GetLastWriteTimeUtc"/>. A restored or copied version keeps an older stamp, so any difference
    /// counts, not only a later one.
    /// </summary>
    public static bool IsNewerOnDisk(string path, DateTimeOffset knownUtc)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        try
        {
            var file = FinalTarget(path);
            return File.Exists(file) && File.GetLastWriteTimeUtc(file) != knownUtc.UtcDateTime;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Write time of the file, through a symbolic link of the file it points to: saving replaces that file, and
    /// Windows reports the link's own time, which does not change when the linked file does.
    /// </summary>
    public static DateTime GetLastWriteTimeUtc(string path) => File.GetLastWriteTimeUtc(FinalTarget(path));

    public static string NormalizeNewlines(string text) => TextFileCodec.NormalizeNewlines(text);

    /// <summary>Reads a whole file, refusing one larger than <see cref="MaxFileBytes"/>.</summary>
    internal static byte[] ReadAllShared(string path)
    {
        using var stream = OpenShared(path, FileOptions.SequentialScan);
        var bytes = new byte[CheckedLength(path, stream)];
        var read = 0;
        while (read < bytes.Length && stream.Read(bytes, read, bytes.Length - read) is var count and > 0)
        {
            read += count;
        }

        return read == bytes.Length ? bytes : bytes[..read];
    }

    private static async Task<byte[]> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = OpenShared(path, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var bytes = new byte[CheckedLength(path, stream)];
        var read = 0;
        while (read < bytes.Length && await stream.ReadAsync(bytes.AsMemory(read), cancellationToken).ConfigureAwait(false) is var count and > 0)
        {
            read += count;
        }

        return read == bytes.Length ? bytes : bytes[..read];
    }

    // Programs that keep the file open for writing (sync clients, logs) must not make the read fail.
    private static FileStream OpenShared(string path, FileOptions options)
        => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, options);

    private static int CheckedLength(string path, FileStream stream)
        => stream.Length > MaxFileBytes ? throw new DocumentTooLargeException(path, stream.Length) : (int)stream.Length;

    private static (TextFileProfile Profile, DateTime WriteTimeUtc) Write(string path, string text, TextFileProfile? profile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var target = FinalTarget(path);
        var existed = File.Exists(target);
        if (profile is null && existed)
        {
            profile = TextFileCodec.Decode(ReadAllShared(target)).Profile;
        }

        var bytes = TextFileCodec.Encode(text, profile, out var written);
        var directory = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporary = TemporaryPath(target);
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                // Without a flush, a power loss right after the rename can leave the name on empty or zeroed data.
                stream.Flush(flushToDisk: true);
            }

            if (existed)
            {
                Replace(temporary, target);
            }
            else
            {
                File.Move(temporary, target);
            }

            // Not the temporary file's stamp: File.Replace copies the original's alternate streams (a download's
            // Zone.Identifier) into the new file, which changes its write time.
            return (written, File.GetLastWriteTimeUtc(target));
        }
        catch
        {
            // ReplaceFile can fail after removing the original; the temporary file is then the only copy.
            if (!existed || File.Exists(target))
            {
                TryDelete(temporary);
            }

            throw;
        }
    }

    /// <summary>The file a symbolic link points to, so saving updates it instead of replacing the link.</summary>
    private static string FinalTarget(string path)
    {
        try
        {
            var info = new FileInfo(path);
            if (info.LinkTarget is not null && info.ResolveLinkTarget(returnFinalTarget: true) is { } target)
            {
                return target.FullName;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return path;
    }

    private static void Replace(string temporary, string target)
    {
        try
        {
            // Unlike a rename, ReplaceFile keeps the original's ACL, attributes, alternate streams and creation time.
            File.Replace(temporary, target, destinationBackupFileName: null, ignoreMetadataErrors: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            File.Move(temporary, target, overwrite: true);
        }
    }

    private static string TemporaryPath(string target)
    {
        // A short prefix of the name: the full name plus a suffix could exceed the 255-character limit.
        var name = Path.GetFileName(target);
        var keep = Math.Min(name.Length, 64);
        if (keep < name.Length && char.IsHighSurrogate(name[keep - 1]))
        {
            keep--;
        }

        return Path.Combine(Path.GetDirectoryName(target) ?? string.Empty, name[..keep] + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp");
    }

    private static bool IsDeviceName(string stem)
    {
        // Windows maps these names to devices even with an extension: "CON.md" or "nul.txt.md".
        var dot = stem.IndexOf('.');
        var name = (dot < 0 ? stem : stem[..dot]).TrimEnd(' ');
        return name.ToUpperInvariant() switch
        {
            "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" => true,
            var other => other.Length == 4 && (other.StartsWith("COM", StringComparison.Ordinal) || other.StartsWith("LPT", StringComparison.Ordinal)) &&
                         (char.IsAsciiDigit(other[3]) || other[3] is '\u00B9' or '\u00B2' or '\u00B3')
        };
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: an orphaned temporary file must not fail the caller.
        }
    }
}
