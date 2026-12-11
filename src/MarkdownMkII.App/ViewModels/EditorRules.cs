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

    /// <summary>A Markdown link to a note whose label is already valid link text.</summary>
    public static string NoteLink(string label, string noteId) => "[" + label + "](note://" + noteId + ")";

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
