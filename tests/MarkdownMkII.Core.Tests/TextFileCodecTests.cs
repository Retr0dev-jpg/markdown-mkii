using System.Text;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class TextFileCodecTests
{
    [Fact]
    public void Roundtrips_Utf8Bom_And_Crlf()
    {
        var bytes = TextFileCodec.Encode("uno\ndue", new TextFileProfile(TextEncodingKind.Utf8Bom, NewlineKind.Crlf));
        Assert.Equal(0xEF, bytes[0]);
        Assert.Contains(bytes, b => b == (byte)'\r');
        var (text, profile) = TextFileCodec.Decode(bytes);
        Assert.Equal("uno\ndue", text);
        Assert.Equal(TextEncodingKind.Utf8Bom, profile.Encoding);
        Assert.Equal(NewlineKind.Crlf, profile.Newline);
    }

    [Theory]
    [InlineData(TextEncodingKind.Utf8Bom)]
    [InlineData(TextEncodingKind.Utf16Le)]
    [InlineData(TextEncodingKind.Utf16Be)]
    public void Roundtrips_Encoding_With_Crlf_Newlines(TextEncodingKind encoding)
    {
        var profile = new TextFileProfile(encoding, NewlineKind.Crlf);
        var decoded = TextFileCodec.Decode(TextFileCodec.Encode("old\nsecond\n", profile));
        Assert.Equal(profile, decoded.Profile);
        Assert.Equal("old\nsecond\n", decoded.Text);
    }

    [Fact]
    public void Detects_Utf16Le_Bom()
    {
        var bytes = TextFileCodec.Encode("# Titolo", new TextFileProfile(TextEncodingKind.Utf16Le, NewlineKind.Lf));
        Assert.Equal(0xFF, bytes[0]);
        var (text, profile) = TextFileCodec.Decode(bytes);
        Assert.Equal("# Titolo", text);
        Assert.Equal(TextEncodingKind.Utf16Le, profile.Encoding);
    }

    [Fact]
    public void Legacy_Ansi_Text_Decodes_And_Saves_Back_Byte_For_Byte()
    {
        byte[] original = [.. "perch"u8, 0xE9, .. " citt"u8, 0xE0, (byte)' ', 0x80, (byte)'\r', (byte)'\n', .. "caff"u8, 0xE8];
        var (text, profile) = TextFileCodec.Decode(original);
        Assert.Equal("perché città €\ncaffè", text);
        Assert.DoesNotContain('\uFFFD', text);
        Assert.Equal(new TextFileProfile(TextEncodingKind.Windows1252, NewlineKind.Crlf), profile);
        Assert.Equal(original, TextFileCodec.Encode(text, profile));
    }

    [Fact]
    public void Characters_Outside_Windows1252_Switch_The_File_To_Utf8_With_Bom()
    {
        var profile = new TextFileProfile(TextEncodingKind.Windows1252, NewlineKind.Lf);
        var bytes = TextFileCodec.Encode("caffè → tè", profile, out var written);
        Assert.Equal(TextEncodingKind.Utf8Bom, written.Encoding);
        Assert.Equal(NewlineKind.Lf, written.Newline);
        var decoded = TextFileCodec.Decode(bytes);
        Assert.Equal("caffè → tè", decoded.Text);
        Assert.Equal(written, decoded.Profile);
        Assert.Equal([0x63, 0x61, 0x66, 0x66, 0xE8], TextFileCodec.Encode("caffè", profile, out var unchanged));
        Assert.Equal(profile, unchanged);
    }

    [Fact]
    public void Utf8_Bom_Followed_By_Invalid_Bytes_Keeps_Every_Byte()
    {
        byte[] original = [0xEF, 0xBB, 0xBF, .. "ok "u8, 0xE9];
        var (text, profile) = TextFileCodec.Decode(original);
        Assert.Equal(TextEncodingKind.Windows1252, profile.Encoding);
        Assert.Equal(original, TextFileCodec.Encode(text, profile));
    }

    [Fact]
    public void Every_Byte_That_Is_Not_Utf8_Survives_A_Round_Trip()
    {
        byte[] original = [.. Enumerable.Range(0, 256).Where(b => b is not ('\r' or '\n')).Select(b => (byte)b)];
        var (text, profile) = TextFileCodec.Decode(original);
        Assert.Equal(original, TextFileCodec.Encode(text, profile));
    }

    [Fact]
    public void Utf32_Byte_Order_Marks_Are_Not_Read_As_Utf16()
    {
        byte[] little = [.. Encoding.UTF32.GetPreamble(), .. Encoding.UTF32.GetBytes("città\r\n")];
        var (text, profile) = TextFileCodec.Decode(little);
        Assert.Equal("città\n", text);
        Assert.Equal(TextEncodingKind.Utf32Le, profile.Encoding);
        Assert.Equal(little, TextFileCodec.Encode(text, profile));

        var bigEndian = new UTF32Encoding(bigEndian: true, byteOrderMark: true);
        byte[] big = [.. bigEndian.GetPreamble(), .. bigEndian.GetBytes("città")];
        (text, profile) = TextFileCodec.Decode(big);
        Assert.Equal("città", text);
        Assert.Equal(TextEncodingKind.Utf32Be, profile.Encoding);
        Assert.Equal(big, TextFileCodec.Encode(text, profile));
    }

    [Fact]
    public void Utf16_Big_Endian_Without_Bom_Is_Detected()
    {
        var (text, profile) = TextFileCodec.Decode(Encoding.BigEndianUnicode.GetBytes("# Titolo\nTesto"));
        Assert.Equal("# Titolo\nTesto", text);
        Assert.Equal(TextEncodingKind.Utf16Be, profile.Encoding);
    }
}
