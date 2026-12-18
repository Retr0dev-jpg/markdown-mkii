namespace MarkdownMkII.Core.Text;

public static partial class MarkdownEditing
{
    public static EditResult TitleCase(string text, int start, int length)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        if (length == 0)
        {
            var (wordStart, wordLength) = CurrentWord(text, start);
            start = wordStart;
            length = wordLength;
        }

        if (length == 0)
        {
            return new EditResult(text, start, 0);
        }

        var selected = text.Substring(start, length);
        var updated = CaseOutsideCode(selected, ToTitleCase);
        return Replace(text, start, length, updated, start, updated.Length);
    }

    public static EditResult SentenceCase(string text, int start, int length)
    {
        text ??= string.Empty;
        (start, length) = Clamp(text, start, length);
        if (length == 0)
        {
            var (wordStart, wordLength) = CurrentWord(text, start);
            start = wordStart;
            length = wordLength;
        }

        if (length == 0)
        {
            return new EditResult(text, start, 0);
        }

        var selected = text.Substring(start, length);
        var updated = CaseOutsideCode(selected, ToSentenceCase);
        return Replace(text, start, length, updated, start, updated.Length);
    }

    /// <summary>
    /// Applies a length-preserving case transform everywhere except inline code, URLs, autolinks and
    /// link destinations, which are masked with inert characters and restored afterwards.
    /// </summary>
    internal static string CaseOutsideCode(string value, Func<string, string> transform)
    {
        System.Text.RegularExpressions.MatchCollection matches;
        try
        {
            matches = System.Text.RegularExpressions.Regex.Matches(value, @"(`+).*?\1|https?://\S+|<[^<>\s]+>|\]\([^)\s]*\)",
                System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromMilliseconds(100));
            _ = matches.Count;
        }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            return transform(value);
        }

        var masked = value.ToCharArray();
        foreach (System.Text.RegularExpressions.Match match in matches)
            Array.Fill(masked, '\u0001', match.Index, match.Length);
        var result = transform(new string(masked)).ToCharArray();
        if (result.Length != value.Length)
            return transform(value);
        foreach (System.Text.RegularExpressions.Match match in matches)
            value.CopyTo(match.Index, result, match.Index, match.Length);
        return new string(result);
    }

    private static string ToSentenceCase(string value)
    {
        var chars = value.ToCharArray();
        var capitalize = true;
        for (var i = 0; i < chars.Length; i++)
        {
            if (char.IsLetter(chars[i]))
            {
                chars[i] = capitalize ? char.ToUpperInvariant(chars[i]) : char.ToLowerInvariant(chars[i]);
                capitalize = false;
            }
            else if (chars[i] is '.' or '!' or '?')
            {
                capitalize = true;
            }
        }

        return new string(chars);
    }

    private static string ToTitleCase(string value)
    {
        var chars = value.ToCharArray();
        var newWord = true;
        for (var i = 0; i < chars.Length; i++)
        {
            if (char.IsLetter(chars[i]))
            {
                chars[i] = newWord ? char.ToUpperInvariant(chars[i]) : char.ToLowerInvariant(chars[i]);
                newWord = false;
            }
            else if (char.IsWhiteSpace(chars[i]) || chars[i] is '-' or '_' or '/')
            {
                newWord = true;
            }
        }

        return new string(chars);
    }

    private static (int Start, int Length) CurrentWord(string text, int caret)
    {
        caret = Math.Clamp(caret, 0, text.Length);
        var start = caret;
        while (start > 0 && IsWordChar(text[start - 1]))
        {
            start--;
        }

        var end = caret;
        while (end < text.Length && IsWordChar(text[end]))
        {
            end++;
        }

        return (start, end - start);
    }

    private static bool IsWordChar(char ch) => char.IsLetterOrDigit(ch) || ch is '_' or '\'';
}
