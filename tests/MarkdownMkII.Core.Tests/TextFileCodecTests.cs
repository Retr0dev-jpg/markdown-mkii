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
}
