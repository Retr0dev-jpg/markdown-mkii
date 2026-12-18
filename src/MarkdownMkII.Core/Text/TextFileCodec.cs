using System.Text;

namespace MarkdownMkII.Core.Text;

public enum TextEncodingKind
{
    Utf8,
    Utf8Bom,
    Utf16Le,
    Utf16Be,
    /// <summary>Legacy "ANSI" text: a file that is not valid UTF-8 is read and written as Windows-1252.</summary>
    Windows1252,
    Utf32Le,
    Utf32Be
}

public enum NewlineKind
{
    Lf,
    Crlf,
    /// <summary>Classic Mac OS line endings.</summary>
    Cr
}

public sealed record TextFileProfile(TextEncodingKind Encoding, NewlineKind Newline)
{
    public static TextFileProfile Utf8Lf { get; } = new(TextEncodingKind.Utf8, NewlineKind.Lf);
}

public static class TextFileCodec
{
    // Encoding.UTF8 turns invalid bytes into U+FFFD without a signal, and saving would destroy the original bytes.
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    // Windows-1252 maps all 256 bytes, so any file that is not UTF-8 decodes and encodes back byte for byte.
    private static readonly Encoding Windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(
        1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!;

    private static readonly UTF32Encoding Utf32BigEndian = new(bigEndian: true, byteOrderMark: true);

    public static (string Text, TextFileProfile Profile) Decode(ReadOnlySpan<byte> bytes)
    {
        var encoding = DetectEncoding(bytes, out var preamble);
        var payload = preamble > 0 && preamble <= bytes.Length ? bytes[preamble..] : bytes;
        string text;
        switch (encoding)
        {
            case TextEncodingKind.Utf16Le:
                text = Encoding.Unicode.GetString(payload);
                break;
            case TextEncodingKind.Utf16Be:
                text = Encoding.BigEndianUnicode.GetString(payload);
                break;
            case TextEncodingKind.Utf32Le:
                text = Encoding.UTF32.GetString(payload);
                break;
            case TextEncodingKind.Utf32Be:
                text = Utf32BigEndian.GetString(payload);
                break;
            default:
                try
                {
                    text = StrictUtf8.GetString(payload);
                }
                catch (DecoderFallbackException)
                {
                    encoding = TextEncodingKind.Windows1252;
                    text = Windows1252.GetString(bytes);
                }

                break;
        }

        var newline = DetectNewline(text);
        text = NormalizeNewlines(text);
        return (text, new TextFileProfile(encoding, newline));
    }

    public static byte[] Encode(string text, TextFileProfile? profile = null) => Encode(text, profile, out _);

    /// <summary>
    /// Encodes with <paramref name="profile"/>. Text that Windows-1252 cannot represent is written as UTF-8 with a BOM
    /// instead, so no character is lost; <paramref name="written"/> is the profile actually used.
    /// </summary>
    public static byte[] Encode(string? text, TextFileProfile? profile, out TextFileProfile written)
    {
        profile ??= TextFileProfile.Utf8Lf;
        text = NormalizeNewlines(text ?? string.Empty);
        if (profile.Newline != NewlineKind.Lf)
        {
            text = text.Replace("\n", profile.Newline == NewlineKind.Crlf ? "\r\n" : "\r", StringComparison.Ordinal);
        }

        written = profile;
        if (profile.Encoding == TextEncodingKind.Windows1252)
        {
            try
            {
                return Windows1252.GetBytes(text);
            }
            catch (EncoderFallbackException)
            {
                written = profile with { Encoding = TextEncodingKind.Utf8Bom };
            }
        }

        var body = written.Encoding switch
        {
            TextEncodingKind.Utf16Le => Encoding.Unicode.GetBytes(text),
            TextEncodingKind.Utf16Be => Encoding.BigEndianUnicode.GetBytes(text),
            TextEncodingKind.Utf32Le => Encoding.UTF32.GetBytes(text),
            TextEncodingKind.Utf32Be => Utf32BigEndian.GetBytes(text),
            _ => Encoding.UTF8.GetBytes(text)
        };

        var preamble = written.Encoding switch
        {
            TextEncodingKind.Utf8Bom => Encoding.UTF8.GetPreamble(),
            TextEncodingKind.Utf16Le => Encoding.Unicode.GetPreamble(),
            TextEncodingKind.Utf16Be => Encoding.BigEndianUnicode.GetPreamble(),
            TextEncodingKind.Utf32Le => Encoding.UTF32.GetPreamble(),
            TextEncodingKind.Utf32Be => Utf32BigEndian.GetPreamble(),
            _ => []
        };

        if (preamble.Length == 0)
        {
            return body;
        }

        var result = new byte[preamble.Length + body.Length];
        preamble.CopyTo(result, 0);
        body.CopyTo(result, preamble.Length);
        return result;
    }

    private static TextEncodingKind DetectEncoding(ReadOnlySpan<byte> bytes, out int preamble)
    {
        preamble = 0;
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            preamble = 3;
            return TextEncodingKind.Utf8Bom;
        }

        // FF FE 00 00 also starts a UTF-16 LE file, so the UTF-32 marks come first.
        if (bytes.Length >= 4 && bytes.Length % 4 == 0 && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0 && bytes[3] == 0)
        {
            preamble = 4;
            return TextEncodingKind.Utf32Le;
        }

        if (bytes.Length >= 4 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 0xFE && bytes[3] == 0xFF)
        {
            preamble = 4;
            return TextEncodingKind.Utf32Be;
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            preamble = 2;
            return TextEncodingKind.Utf16Le;
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            preamble = 2;
            return TextEncodingKind.Utf16Be;
        }

        if (LooksLikeUtf16(bytes, highByte: 1))
        {
            return TextEncodingKind.Utf16Le;
        }

        if (LooksLikeUtf16(bytes, highByte: 0))
        {
            return TextEncodingKind.Utf16Be;
        }

        return TextEncodingKind.Utf8;
    }

    /// <summary>Text without a BOM whose high bytes (odd offsets in LE, even in BE) are mostly zero, as in Latin text.</summary>
    private static bool LooksLikeUtf16(ReadOnlySpan<byte> bytes, int highByte)
    {
        if (bytes.Length < 4 || bytes.Length % 2 != 0)
        {
            return false;
        }

        var nuls = 0;
        var limit = Math.Min(bytes.Length, 64);
        for (var i = highByte; i < limit; i += 2)
        {
            if (bytes[i] == 0)
            {
                nuls++;
            }
        }

        return nuls >= limit / 4;
    }

    /// <summary>The most common line ending, LF on a tie: a file with mixed endings is saved with this one only.</summary>
    private static NewlineKind DetectNewline(string text)
    {
        var crlf = 0;
        var lf = 0;
        var cr = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n')
            {
                lf++;
            }
            else if (text[i] == '\r')
            {
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    crlf++;
                    i++;
                }
                else
                {
                    cr++;
                }
            }
        }

        if (crlf > lf && crlf >= cr)
        {
            return NewlineKind.Crlf;
        }

        return cr > lf && cr > crlf ? NewlineKind.Cr : NewlineKind.Lf;
    }

    /// <summary>Turns CRLF and lone CR into LF, the only line ending the editor and the archive use.</summary>
    public static string NormalizeNewlines(string text)
        => text.Contains('\r') ? text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n') : text;
}
