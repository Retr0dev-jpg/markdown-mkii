namespace MarkdownMkII.Preview;

/// <summary>Colors written by MkTeX and MkMermaid scenes: #RGB, #RRGGBB or #RRGGBBAA.</summary>
public static class SceneColor
{
    public static bool TryParse(string? text, out (byte A, byte R, byte G, byte B) color)
    {
        color = default;
        if (text is null)
        {
            return false;
        }

        var hex = text.AsSpan().TrimStart('#');
        if (hex.Length == 3)
        {
            Span<char> wide = [hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]];
            return TryParse("#" + new string(wide), out color);
        }

        if ((hex.Length != 6 && hex.Length != 8) || !uint.TryParse(hex, System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        if (hex.Length == 6)
        {
            value = (value << 8) | 0xFF;
        }

        color = ((byte)value, (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8));
        return true;
    }
}
