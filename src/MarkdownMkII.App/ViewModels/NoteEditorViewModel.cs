using CommunityToolkit.Mvvm.ComponentModel;
using MarkdownMkII.Core;
using MarkdownMkII.Core.Editor;
using MarkdownMkII.Core.Models;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;

namespace MarkdownMkII.ViewModels;

public partial class NoteEditorViewModel : ObservableObject
{
    private NotePreviewContext? noteResources;
    public NotePreviewContext? NoteResources
    {
        get => noteResources;
        set
        {
            noteResources = value;
            // Dropped on lock: nothing parsed with the previous context may be reused.
            if (value is null) ForgetParseInputs();
        }
    }
    public string? NoteId { get; private set; }
    public long Version { get; private set; }
    public MarkdownMkII.Storage.NoteSummary? Metadata { get; private set; }
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Header))]
    [NotifyPropertyChangedFor(nameof(FileName))]
    public partial string Title { get; set; } = Strings.T("Untitled");

    /// <summary>A Markdown file edited in place, outside the archive.</summary>
    public string? FilePath { get; private set; }
    public TextFileProfile FileProfile { get; private set; } = TextFileProfile.Utf8Lf;
    public DateTimeOffset FileWriteTimeUtc { get; private set; }
    public bool IsLocalFile => FilePath is not null;

    internal void ClearSensitiveState()
    {
        metrics = null;
        Text = ""; Parsed = null; DiffAgainstText = null; NoteResources = null;
        savedSnapshot = null; undoHistory.Clear(); historyInitialized = false;
        FindQuery = null; IssueStatus = null; FoldedHeadings.Clear(); Metadata = null; Title = ""; NoteId = null;
        FilePath = null; FileWriteTimeUtc = default;
        IsDirty = false;
    }
    public void LoadLocalFile(DocumentSnapshot file)
    {
        FilePath = Path.GetFullPath(file.Path);
        FileProfile = file.Profile;
        FileWriteTimeUtc = file.LastWriteTimeUtc;
        Title = Path.GetFileNameWithoutExtension(FilePath);
        Text = file.Text;
        IsDirty = false;
        ResetUndoHistory();
        Reparse();
    }
    /// <summary>Accepts the disk version after a reload, once the editor already shows its text.</summary>
    internal void MarkLocalFileLoaded(DocumentSnapshot file)
        => CompleteLocalSave(new EditorSaveSnapshot(file.Text), file.LastWriteTimeUtc, file.Profile);
    /// <summary>The text last loaded or saved, which discarding the changes returns to.</summary>
    internal string? SavedText => savedSnapshot?.Text;

    /// <summary>Continues editing the copy just written at <paramref name="path"/>, after the original could not be saved.</summary>
    internal void MoveLocalFile(string path, DateTimeOffset writeTimeUtc, EditorSaveSnapshot snapshot, TextFileProfile? profile = null)
    {
        FilePath = Path.GetFullPath(path);
        Title = Path.GetFileNameWithoutExtension(FilePath);
        CompleteLocalSave(snapshot, writeTimeUtc, profile);
        // Relative links and images now resolve against the new folder.
        ForgetParseInputs();
        Reparse();
    }

    /// <param name="profile">The encoding the file was written with, which differs from the requested one when the text needed UTF-8.</param>
    internal void CompleteLocalSave(EditorSaveSnapshot snapshot, DateTimeOffset writeTimeUtc, TextFileProfile? profile = null)
    {
        if (profile is not null) FileProfile = profile;
        FileWriteTimeUtc = writeTimeUtc;
        savedSnapshot = snapshot;
        UpdateDirtyState();
    }
    public void LoadArchiveNote(MarkdownMkII.Storage.NoteDocument note)
    {
        NoteId = note.Summary.Id;
        NoteResources = new(NoteId, new Dictionary<string, EmbeddedNote>());
        Version = note.Version;
        UpdateArchiveMetadata(note.Summary);
        // Older Windows builds stored templated notes with CRLF; the editor works with LF, like files and paste.
        Text = DocumentStore.NormalizeNewlines(note.Markdown);
        IsDirty = false;
        ResetUndoHistory();
        Reparse();
    }
    public void UpdateArchiveMetadata(MarkdownMkII.Storage.NoteSummary summary)
    {
        Metadata = summary;
        Title = summary.Title;
        OnPropertyChanged(nameof(Metadata));
    }
    internal void CompleteArchiveSave(EditorSaveSnapshot snapshot, long version)
    {
        Version = version;
        savedSnapshot = snapshot;
        UpdateDirtyState();
    }
    private readonly TextUndoHistory undoHistory = new();
    private EditorSaveSnapshot? savedSnapshot;
    private bool historyInitialized;
    private bool restoringHistory;
    private bool typing;
    private (int Start, int Length)? pendingSelection;
    private int caretSelectionLength;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Header))]
    public partial bool IsDirty { get; set; }

    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview))]
    [NotifyPropertyChangedFor(nameof(Outline))]
    public partial ParsedDocument? Parsed { get; set; }

    [ObservableProperty]
    public partial DocumentStats Stats { get; set; } = WordStats.Compute(string.Empty);

    [ObservableProperty]
    public partial EditorViewMode ViewMode { get; set; } = SettingsService.Instance.Editor.DefaultViewMode;

    [ObservableProperty]
    public partial bool IsLargeFile { get; set; }

    private EditorTextMetrics? metrics;
    public EditorTextMetrics Metrics => metrics is not null && ReferenceEquals(metrics.Text, Text) ? metrics : metrics = new(Text);
    public int CaretStart { get; set; }

    [ObservableProperty]
    public partial string? FindQuery { get; set; }

    /// <summary>The issue the last jump went to, worded for the status bar; any edit clears it.</summary>
    [ObservableProperty]
    public partial string? IssueStatus { get; set; }

    [ObservableProperty]
    public partial bool FindBarOpen { get; set; }

    public HashSet<int> FoldedHeadings { get; } = [];

    [ObservableProperty]
    public partial int SlideIndex { get; set; } = -1;

    [ObservableProperty]
    public partial bool KanbanMode { get; set; }

    [ObservableProperty]
    public partial bool DiffMode { get; set; }

    [ObservableProperty]
    public partial bool FocusMode { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiffMode))]
    public partial string? DiffAgainstText { get; set; }

    partial void OnKanbanModeChanged(bool value)
    {
        if (!value) return;
        DiffMode = false;
        SlideIndex = -1;
    }

    partial void OnSlideIndexChanged(int value)
    {
        if (value < 0) return;
        KanbanMode = false;
        DiffMode = false;
    }

    partial void OnDiffModeChanged(bool value)
    {
        if (value)
        {
            KanbanMode = false;
            SlideIndex = -1;
        }
        else
            DiffAgainstText = null;
    }

    /// <summary>Steps to the next or previous slide; outside slide mode either direction opens the first one.</summary>
    public void ShiftSlide(int delta)
    {
        // Slides are cut from the preview blocks, which an Editor-mode parse leaves out.
        EnsurePreview();
        var count = Preview is null ? 0 : ScrollMapper.Slides(Preview.Blocks).Count;
        if (count == 0) return;
        SlideIndex = SlideIndex < 0 ? 0 : ((SlideIndex + delta) % count + count) % count;
    }

    public string FileName => Title;

    /// <summary>A file name whose stem is the title, for snippets that strip the extension: a title like "Release 1.2" has none.</summary>
    internal string SnippetFileName => FilePath is { } path ? Path.GetFileName(path) : Title + ".md";

    public override string ToString() => Title;

    public string Header
    {
        get
        {
            var name = Title;
            return IsDirty ? name + " •" : name;
        }
    }

    public PreviewDocument? Preview => Parsed?.Preview;

    public IReadOnlyList<OutlineNode> Outline => Parsed?.Outline ?? [];

    internal EditorSaveSnapshot CaptureSaveSnapshot() => new(Text);

    public bool CanUndo => undoHistory.CanUndo;
    public bool CanRedo => undoHistory.CanRedo;

    public void UpdateSelection(int start, int length)
    {
        CaretStart = Math.Clamp(start, 0, Text.Length);
        caretSelectionLength = Math.Clamp(length, 0, Text.Length - CaretStart);
    }

    public void SetTextFromEditor(string text, int selectionStart, int selectionLength)
    {
        EnsureUndoHistory();
        pendingSelection = (selectionStart, selectionLength);
        typing = true;
        try { Text = text; }
        finally { pendingSelection = null; typing = false; }
        UpdateSelection(selectionStart, selectionLength);
    }

    public void ResetUndoHistory()
    {
        undoHistory.Clear();
        savedSnapshot = IsDirty ? null : CaptureSaveSnapshot();
        historyInitialized = true;
        NotifyUndoHistory();
    }

    internal EditResult? Undo() => RestoreHistory(undo: true);
    internal EditResult? Redo() => RestoreHistory(undo: false);

    private EditResult? RestoreHistory(bool undo)
    {
        var edit = undo ? undoHistory.Undo(Text) : undoHistory.Redo(Text);
        if (edit is { } restored)
        {
            restoringHistory = true;
            try
            {
                Text = restored.Text;
                UpdateSelection(restored.SelectionStart, restored.SelectionLength);
                UpdateDirtyState();
                ParseAhead(restored.SelectionStart, restored.SelectionLength);
            }
            finally { restoringHistory = false; }
        }

        NotifyUndoHistory();
        return edit;
    }

    private void EnsureUndoHistory()
    {
        if (!historyInitialized) ResetUndoHistory();
    }

    partial void OnTextChanged(string oldValue, string newValue)
    {
        // Folds are stored by line: typing, commands, undo and redo all move them with their lines.
        HeadingFold.Remap(FoldedHeadings, oldValue, newValue);
        IssueStatus = null;
        if (!historyInitialized || restoringHistory) return;
        var selection = pendingSelection ?? (Math.Clamp(CaretStart + newValue.Length - oldValue.Length, 0, newValue.Length), 0);
        undoHistory.Record(oldValue, newValue, CaretStart, caretSelectionLength, selection.Item1, selection.Item2, coalesce: typing);
        UpdateSelection(selection.Item1, selection.Item2);
        UpdateDirtyState();
        NotifyUndoHistory();
    }

    private void UpdateDirtyState()
        => IsDirty = savedSnapshot is null || Text != savedSnapshot.Text;

    private void NotifyUndoHistory()
    {
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    internal EditResult ApplyEdit(EditResult edit)
    {
        EnsureUndoHistory();
        var start = Math.Clamp(edit.SelectionStart, 0, edit.Text.Length);
        var length = Math.Clamp(edit.SelectionLength, 0, edit.Text.Length - start);
        if (!string.Equals(Text, edit.Text, StringComparison.Ordinal))
        {
            pendingSelection = (start, length);
            try { Text = edit.Text; }
            finally { pendingSelection = null; }
            ParseAhead(start, length);
        }
        UpdateSelection(start, length);

        return new EditResult(edit.Text, start, length);
    }

    private NotePreviewContext? parsedResources;
    private (int Start, int Length) parsedSelection;
    private bool parseAhead;
    private bool parsedWithPreview;

    /// <summary>False when the last parse skipped the preview IR (Editor mode): <see cref="Preview"/> then has no blocks.</summary>
    public bool HasPreview => Parsed is not null && parsedWithPreview;

    /// <summary>
    /// Parses the text for the preview. A parse made by an edit is reused once by the preview refresh that follows
    /// it; any later refresh parses again, so linked files or embedded notes that changed meanwhile are picked up.
    /// </summary>
    /// <param name="includePreview">False skips the preview IR (embeds, formulas, diagrams), for Editor mode.</param>
    public void Reparse(int selectionStart = 0, int selectionLength = 0, bool includePreview = true)
    {
        EnsureUndoHistory();
        var resources = CurrentResources();
        if (parseAhead && Parsed is { } parsed && (parsedWithPreview || !includePreview) &&
            string.Equals(parsed.Text, Text, StringComparison.Ordinal) && SameResources(parsedResources, resources))
        {
            parseAhead = false;
            parsedResources = resources;
            if (parsedSelection != (selectionStart, selectionLength))
            {
                parsedSelection = (selectionStart, selectionLength);
                Stats = WordStats.Compute(Text, selectionStart, selectionLength);
            }
            return;
        }

        Parse(selectionStart, selectionLength, resources, includePreview);
    }

    private void ParseAhead(int selectionStart = 0, int selectionLength = 0)
    {
        EnsureUndoHistory();
        Parse(selectionStart, selectionLength, CurrentResources());
        parseAhead = true;
    }

    private void Parse(int selectionStart, int selectionLength, NotePreviewContext? resources, bool includePreview = true)
    {
        IsLargeFile = DocumentParser.IsLarge(Text);
        var parsed = DocumentParser.Parse(
            Text,
            FilePath,
            selectionStart,
            selectionLength,
            notes: resources,
            includePreview: includePreview);
        // Set before Parsed, whose change notification can make the view read HasPreview.
        parsedWithPreview = includePreview;
        Parsed = parsed;
        parseAhead = false;
        parsedResources = resources;
        parsedSelection = (selectionStart, selectionLength);
        Stats = Parsed.Stats;
        HeadingFold.Prune(FoldedHeadings, Outline, Text);
    }

    partial void OnParsedChanged(ParsedDocument? value)
    {
        if (value is null) ForgetParseInputs();
    }

    private void ForgetParseInputs()
    {
        parsedResources = null;
        parseAhead = false;
    }

    // The note's own entry always carries its live text, so a context built before an edit parses like one built after it.
    private NotePreviewContext? CurrentResources()
    {
        if (noteResources is not { } resources) return null;
        Dictionary<string, EmbeddedNote>? embedded = null;
        foreach (var (key, note) in resources.Embedded)
        {
            if (note.Id != resources.CurrentId || ReferenceEquals(note.Markdown, Text)) continue;
            embedded ??= new Dictionary<string, EmbeddedNote>(resources.Embedded,
                resources.Embedded is Dictionary<string, EmbeddedNote> source ? source.Comparer : StringComparer.Ordinal);
            embedded[key] = note with { Markdown = Text };
        }

        return embedded is null ? resources : noteResources = resources with { Embedded = embedded };
    }

    private static bool SameResources(NotePreviewContext? a, NotePreviewContext? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null || a.CurrentId != b.CurrentId || a.Embedded.Count != b.Embedded.Count) return false;
        foreach (var (key, note) in a.Embedded)
            if (!b.Embedded.TryGetValue(key, out var other) || note != other) return false;
        return true;
    }

    public void NotifyOutline() => OnPropertyChanged(nameof(Outline));

    /// <summary>
    /// Folds or unfolds the heading that starts on <paramref name="line"/>, else the innermost code fence or list item
    /// around it, else the section around it; false when there is nothing to fold.
    /// </summary>
    public bool ToggleFold(int line)
    {
        EnsureParsed();
        if (!HeadingFold.ToggleAt(FoldedHeadings, Outline, Text, line)) return false;
        NotifyOutline();
        return true;
    }

    /// <summary>Parses first when typing made the parse stale, so commands that read the outline or diagnostics see the current text.</summary>
    public void EnsureParsed()
    {
        if (Parsed is null || !string.Equals(Parsed.Text, Text, StringComparison.Ordinal)) ParseAhead();
    }

    /// <summary>Like <see cref="EnsureParsed"/>, and also parses again when the last parse skipped the preview.</summary>
    public void EnsurePreview()
    {
        if (!HasPreview || !string.Equals(Parsed!.Text, Text, StringComparison.Ordinal)) ParseAhead();
    }

    /// <summary>Maps a line of the parsed text, which the preview and the outline show, to the current text; null when that line is gone.</summary>
    public int? CurrentLine(int parsedLine)
        => Parsed is { } parsed ? EditorRules.RelocateLine(parsed.Text, Text, parsedLine) : parsedLine;
}

internal sealed record EditorSaveSnapshot(string Text);
