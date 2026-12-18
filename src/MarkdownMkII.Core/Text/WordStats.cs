using System.Globalization;
using System.Text.RegularExpressions;

namespace MarkdownMkII.Core.Text;

public readonly record struct DocumentStats(
    int Characters,
    int CharactersNoSpaces,
    int Words,
    int Lines,
    int SelectedCharacters,
    int SelectedWords,
    TimeSpan ReadingTime);

public static class WordStats
{
    // \p{M} keeps a letter and its combining accent (decomposed text, as macOS writes it) in one word.
    private static readonly Regex WordPattern = new(@"[\p{L}\p{M}\p{N}]+(?:['’\-][\p{L}\p{M}\p{N}]+)*", RegexOptions.Compiled);

    /// <summary>Words per minute for the reading time (an average for Italian and English).</summary>
    public const int WordsPerMinute = 220;

    public static DocumentStats Compute(string text, int selectionStart = 0, int selectionLength = 0)
    {
        text ??= string.Empty;
        var (characters, charactersNoSpaces) = CountCharacters(text);
        var words = CountWords(text);
        var lines = text.Length == 0 ? 0 : CountLines(text);

        var selected = Slice(text, selectionStart, selectionLength);
        var selectedCharacters = CountCharacters(selected).All;
        var selectedWords = selected.Length == 0 ? 0 : CountWords(selected);

        var minutes = words == 0 ? 0 : Math.Max(1, (int)Math.Ceiling(words / (double)WordsPerMinute));
        return new DocumentStats(
            characters,
            charactersNoSpaces,
            words,
            lines,
            selectedCharacters,
            selectedWords,
            TimeSpan.FromMinutes(minutes));
    }

    public static int CountWords(ReadOnlySpan<char> text) => WordPattern.Count(text);

    public static int CountWords(string text) => WordPattern.Count(text ?? string.Empty);

    /// <summary>Characters as the reader sees them: an emoji or a letter with a combining accent counts once.</summary>
    public static (int All, int NonWhitespace) CountCharacters(ReadOnlySpan<char> text)
    {
        var all = 0;
        var nonWhitespace = 0;
        while (!text.IsEmpty)
        {
            var length = StringInfo.GetNextTextElementLength(text);
            all++;
            if (!char.IsWhiteSpace(text[0]))
            {
                nonWhitespace++;
            }

            text = text[length..];
        }

        return (all, nonWhitespace);
    }

    private static int CountLines(string text)
    {
        var lines = 1;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\r')
            {
                lines++;
                if (i + 1 < text.Length && text[i + 1] == '\n')
                {
                    i++;
                }
            }
            else if (text[i] == '\n')
            {
                lines++;
            }
        }

        return lines;
    }

    private static string Slice(string text, int start, int length)
    {
        if (length <= 0 || text.Length == 0)
        {
            return string.Empty;
        }

        start = Math.Clamp(start, 0, text.Length);
        var end = start + Math.Clamp(length, 0, text.Length - start);
        return start >= end ? string.Empty : text[start..end];
    }
}
