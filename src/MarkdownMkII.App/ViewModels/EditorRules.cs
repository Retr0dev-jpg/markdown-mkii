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

    /// <summary>
    /// The diagrams the insert picker offers: every Mermaid type MkMermaid draws, plus the PlantUML families that
    /// convert to a flowchart or a sequence diagram and the Graphviz engines, whose DOT graph draws as a flowchart.
    /// Other PlantUML dialects would draw as unrelated flowcharts.
    /// </summary>
    public static IReadOnlyList<string> DiagramKinds { get; } =
    [
        "flowchart", "sequence", "class", "state", "er", "gantt", "pie", "journey", "gitgraph", "quadrant", "requirement", "c4",
        "mindmap", "timeline", "sankey", "xychart", "block", "packet", "kanban", "architecture", "radar", "treemap", "zenuml",
        "plantuml", "usecase", "object", "deployment",
        "dotpuml", "neato", "circo", "fdp", "twopi", "osage", "patchwork", "sfdp"
    ];

    /// <summary>The title of the daily, weekly, monthly, quarterly or yearly note that contains <paramref name="day"/>.</summary>
    public static string PeriodicTitle(string template, DateTime day) => template switch
    {
        MarkdownTemplates.WeeklyId => MarkdownTemplates.WeeklyStem(day),
        MarkdownTemplates.MonthlyId => day.ToString("yyyy-MM", CultureInfo.InvariantCulture),
        MarkdownTemplates.QuarterlyId => MarkdownTemplates.QuarterlyStem(day),
        MarkdownTemplates.YearlyId => day.ToString("yyyy", CultureInfo.InvariantCulture),
        _ => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    };

    /// <summary>
    /// Maps a line of <paramref name="snapshot"/> to <paramref name="current"/>: the same occurrence of the same content,
    /// so lines inserted or removed elsewhere do not shift it. Null when that line was edited or removed.
    /// </summary>
    public static int? RelocateLine(string snapshot, string current, int line)
    {
        if (string.Equals(snapshot, current, StringComparison.Ordinal)) return line;
        var before = new LineMap(snapshot);
        if (line < 0 || line >= before.LineCount) return null;
        var target = before.LineText(line);
        var occurrence = 0;
        for (var i = 0; i < line; i++)
            if (before.LineText(i) == target) occurrence++;
        var after = new LineMap(current);
        for (var i = 0; i < after.LineCount; i++)
            if (after.LineText(i) == target && occurrence-- == 0) return i;
        return null;
    }

    /// <summary>The resource key that words an issue code from <c>MarkdownDiagnostics</c>; null for a code it does not know.</summary>
    public static string? IssueKey(string code) => code switch
    {
        "fence" => "DiagFence",
        "link" => "DiagLink",
        "code" => "DiagCode",
        "whitespace" => "DiagWhitespace",
        "wiki" => "DiagWiki",
        "wiki-heading" => "DiagWikiHeading",
        "image" => "DiagImage",
        "alt" => "DiagAlt",
        "heading" => "DiagHeading",
        "heading-skip" => "DiagHeadingSkip",
        _ => null
    };

    /// <summary>An issue's subject (a heading, link target or image URL), short enough for the status bar.</summary>
    public static string IssueSubject(string? subject)
    {
        const int MaxLength = 60;
        if (subject is null || subject.Length <= MaxLength) return subject ?? "";
        var cut = char.IsHighSurrogate(subject[MaxLength - 1]) ? MaxLength - 1 : MaxLength;
        return subject[..cut] + "…";
    }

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

/// <summary>Spaces out the retries of a failing save and logs each kind of failure once, until a save succeeds.</summary>
internal sealed class SaveRetryPolicy
{
    public static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongestDelay = TimeSpan.FromMinutes(5);
    private int failures;
    private Type? lastFailure;

    public TimeSpan Delay => failures <= 1
        ? FirstDelay
        : TimeSpan.FromTicks(Math.Min(LongestDelay.Ticks, FirstDelay.Ticks << Math.Min(failures - 1, 16)));

    /// <summary>Counts a failure; true when it should be logged (the first one, or one of a different kind).</summary>
    public bool Fail(Exception error)
    {
        failures++;
        if (error.GetType() == lastFailure) return false;
        lastFailure = error.GetType();
        return true;
    }

    public void Succeed()
    {
        failures = 0;
        lastFailure = null;
    }
}

/// <summary>The choice to overwrite a file changed on disk: valid only while the disk still holds the version the user saw.</summary>
internal sealed record LocalOverwriteConsent(string Path, DateTime DiskWriteTimeUtc)
{
    public bool Allows(string path, DateTime diskWriteTimeUtc)
        => string.Equals(Path, path, StringComparison.OrdinalIgnoreCase) && DiskWriteTimeUtc == diskWriteTimeUtc;
}

/// <summary>
/// The note a copy reads from, taken before the copy is confirmed: a lock that finishes while the confirmation is
/// open clears the tab, its metadata included, so the note's protection can no longer be read from it.
/// </summary>
internal readonly record struct CopySource(NoteEditorViewModel? Tab, bool IsProtected)
{
    public static CopySource Of(NoteEditorViewModel? tab) => new(tab, tab?.Metadata?.IsProtected == true);

    /// <summary>False once a protected note was closed or the notes locked: its text must not reach the clipboard.</summary>
    public bool CanCopy(NoteEditorViewModel? current, bool locked) => !IsProtected || (!locked && ReferenceEquals(Tab, current));
}
