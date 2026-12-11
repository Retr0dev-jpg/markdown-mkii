using System.Text;

namespace MarkdownMkII.Core.Text;

internal static class DelimitedText
{
    private static readonly char[] Candidates = ['\t', ';', ','];

    public static List<List<string>> Parse(string source, bool trimCells = false)
        => Parse(source, Separator(Normalize(source)), trimCells);

    /// <remarks>A quote opens a field only when the cell so far is whitespace; elsewhere it is a literal, such as an inch mark.</remarks>
    public static List<List<string>> Parse(string source, char separator, bool trimCells = false)
    {
        source = Normalize(source);
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;

        void EndCell()
        {
            row.Add(trimCells ? cell.ToString().Trim() : cell.ToString());
            cell.Clear();
        }

        void EndRow()
        {
            EndCell();
            if (row.Any(value => !string.IsNullOrWhiteSpace(value)))
            {
                rows.Add(row);
            }

            row = [];
        }

        for (var i = 0; i < source.Length; i++)
        {
            var ch = source[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < source.Length && source[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (ch == '"')
                {
                    quoted = false;
                }
                else
                {
                    cell.Append(ch);
                }
            }
            else if (ch == '"' && IsWhiteSpace(cell))
            {
                cell.Clear();
                quoted = true;
            }
            else if (ch == separator)
            {
                EndCell();
            }
            else if (ch == '\n')
            {
                EndRow();
            }
            else
            {
                cell.Append(ch);
            }
        }

        EndRow();
        return rows;
    }

    /// <summary>The most frequent of tab, semicolon and comma outside quoted fields on the first line; ties go to that order.</summary>
    public static char Separator(string source)
    {
        var counts = new int[Candidates.Length];
        var quoted = false;
        var cellStart = true;
        for (var i = 0; i < source.Length; i++)
        {
            var ch = source[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < source.Length && source[i + 1] == '"')
                {
                    i++;
                }
                else if (ch == '"')
                {
                    quoted = false;
                    cellStart = false;
                }

                continue;
            }

            if (ch is '\n' or '\r')
            {
                break;
            }

            var candidate = Array.IndexOf(Candidates, ch);
            if (candidate >= 0)
            {
                counts[candidate]++;
                cellStart = true;
            }
            else if (ch == '"' && cellStart)
            {
                quoted = true;
            }
            else if (!char.IsWhiteSpace(ch))
            {
                cellStart = false;
            }
        }

        var best = 0;
        for (var i = 1; i < counts.Length; i++)
        {
            if (counts[i] > counts[best])
            {
                best = i;
            }
        }

        return counts[best] == 0 ? ',' : Candidates[best];
    }

    private static string Normalize(string source)
        => (source ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static bool IsWhiteSpace(StringBuilder cell)
    {
        for (var i = 0; i < cell.Length; i++)
        {
            if (!char.IsWhiteSpace(cell[i]))
            {
                return false;
            }
        }

        return true;
    }
}
