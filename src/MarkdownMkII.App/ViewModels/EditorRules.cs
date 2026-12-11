using System.Globalization;
using System.Text;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.ViewModels;

/// <summary>Pure rules behind editor commands, kept free of WinUI so App.Logic.Tests can cover them.</summary>
internal static class EditorRules
{
    /// <summary>Links the selection to a note, or inserts the note title as the visible label when nothing is selected.</summary>
    public static EditResult InsertNoteLink(string text, int start, int length, string noteId, string title)
    {
        text ??= string.Empty;
        start = Math.Clamp(start, 0, text.Length);
        length = Math.Clamp(length, 0, text.Length - start);
        // A selection is already Markdown; a title is plain text and must not close the label early.
        var label = length > 0 ? text.Substring(start, length) : EscapeLinkText(title);
        var link = NoteLink(label, noteId);
        return new EditResult(text[..start] + link + text[(start + length)..], start + 1, label.Length);
    }

    /// <summary>True when <paramref name="value"/> still sits at <paramref name="start"/>; never throws for a stale range.</summary>
    public static bool Holds(string text, int start, string value)
        => start >= 0 && start <= text.Length - value.Length && string.CompareOrdinal(text, start, value, 0, value.Length) == 0;

    /// <summary>A Markdown link to a note whose label is already valid link text.</summary>
    public static string NoteLink(string label, string noteId) => "[" + label + "](note://" + noteId + ")";

    /// <summary>The title of the daily, weekly, monthly, quarterly or yearly note that contains <paramref name="day"/>.</summary>
    public static string PeriodicTitle(string template, DateTime day) => template switch
    {
        MarkdownTemplates.WeeklyId => MarkdownTemplates.WeeklyStem(day),
        MarkdownTemplates.MonthlyId => day.ToString("yyyy-MM", CultureInfo.InvariantCulture),
        MarkdownTemplates.QuarterlyId => MarkdownTemplates.QuarterlyStem(day),
        MarkdownTemplates.YearlyId => day.ToString("yyyy", CultureInfo.InvariantCulture),
        _ => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    };

    public static string EscapeLinkText(string text)
    {
        var escaped = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is '\\' or '[' or ']') escaped.Append('\\');
            escaped.Append(c);
        }
        return escaped.ToString();
    }
}
