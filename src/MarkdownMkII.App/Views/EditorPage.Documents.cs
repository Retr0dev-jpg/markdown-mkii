using MarkdownMkII.Core.Editor;
using MarkdownMkII.Core.Models;
using MarkdownMkII.Services;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;

namespace MarkdownMkII.Views;

public sealed partial class EditorPage
{
    private object? outlineParse;

    public void ApplyText(string text, int selectionStart, int selectionLength)
    {
        // An unloaded page was cleared; Loaded reloads the model, which already holds the edit.
        if (!IsLoaded || App.MainWindow is not MainWindow { IsClosed: false }) return;
        if (NoteSecurity.Blocking) { skippedEdit = true; return; }
        isApplyingText = true;
        try
        {
            EditorBox.Document.GetText(TextGetOptions.None, out var raw);
            var current = ReadEditorText(raw);
            if (current != text)
                ReplaceChangedRange(current, text);
            selectionStart = Math.Clamp(selectionStart, 0, text.Length);
            selectionLength = Math.Clamp(selectionLength, 0, text.Length - selectionStart);
            SetSelection(selectionStart, selectionLength);
            ApplyHighlight();
            if (SettingsService.Instance.Preview.LivePreview) { parseTimer.Stop(); parseTimer.Start(); }
            else RefreshPreview(force: true);
            RebuildLineNumbers();
            ScheduleMinimap();
            UpdateStatus();
        }
        finally
        {
            isApplyingText = false;
        }
    }

    // Replacing only the changed span keeps the viewport, IME state and RichEdit layout intact.
    private void ReplaceChangedRange(string current, string text)
    {
        var (start, length, replacement) = EditorTextSync.ChangedRange(current, text);
        EditorBox.Document.GetRange(start, start + length).SetText(TextSetOptions.None, replacement);
        EditorBox.Document.GetText(TextGetOptions.None, out var raw);
        if (ReadEditorText(raw) != text)
            EditorBox.Document.SetText(TextSetOptions.None, text);
    }

    private void LoadCurrentNote()
    {
        if (NoteSecurity.Blocking || App.MainWindow is not MainWindow { IsClosed: false }) return;
        isApplyingText = true;
        try { LoadCurrentNoteCore(); }
        finally { isApplyingText = false; }
    }

    private void LoadCurrentNoteCore()
    {
        skippedEdit = false;
        ClearSelectionWork();
        parseTimer.Stop();
        highlightTimer.Stop();
        findRangeStart = 0;
        findRangeLength = -1;
        FindInSelectionBox.IsChecked = false;
        if (boundTab is not null)
        {
            boundTab.PropertyChanged -= OnTabPropertyChanged;
        }

        boundTab = ViewModel.CurrentNote;
        outlineParse = boundTab?.Parsed;
        if (boundTab is not null)
        {
            boundTab.PropertyChanged += OnTabPropertyChanged;
        }

        var tab = boundTab;
        FindBox.Text = tab?.FindQuery ?? string.Empty;
        if (tab is null)
        {
            graphRefreshVersion++;
            EditorBox.Document.SetText(TextSetOptions.None, string.Empty);
            PreviewHost.Content = null;
            previewShownFor = null;
            OutlineList.ItemsSource = null;
            BacklinksList.ItemsSource = null;
            OutgoingList.ItemsSource = null;
            GraphList.ItemsSource = null;
            GraphHost.Content = null;
            TagsLine.Text = string.Empty;
            FindCount.Text = string.Empty;
            LineNumbers.Children.Clear();
            UpdateStatus();
            ApplyViewMode(EditorViewMode.Editor);
            CurrentLineHighlight.Visibility = Visibility.Collapsed;
            return;
        }

        EditorBox.Document.SetText(TextSetOptions.None, tab.Text);
        var caret = Math.Clamp(tab.CaretStart, 0, tab.Text.Length);
        EditorBox.Document.Selection.SetRange(caret, caret);

        // Before the highlight pass, which counts and marks the matches only while the find bar is shown.
        FindBar.Visibility = tab.FindBarOpen ? Visibility.Visible : Visibility.Collapsed;
        foldsCheckedText = tab.Text;
        ApplyHighlight();
        // The previous note's preview must not stay beside this one while it is drawn, or if drawing fails.
        if (!ReferenceEquals(previewShownFor, tab))
        {
            PreviewHost.Content = null;
            previewShownFor = null;
        }

        RefreshPreview(force: true);
        RebuildLineNumbers();
        UpdateStatus();
        ApplyViewMode(tab.ViewMode);
        UpdateCurrentLineHighlight();
        RefreshLinkPanels();
    }

    private void OnTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (boundTab is null || NoteSecurity.Blocking || App.MainWindow is not MainWindow { IsClosed: false })
        {
            return;
        }

        if (e.PropertyName is nameof(NoteEditorViewModel.ViewMode))
        {
            ApplyViewMode(boundTab.ViewMode);
            RefreshPreview(force: true);
        }
        else if (e.PropertyName is nameof(NoteEditorViewModel.FindBarOpen))
        {
            FindBar.Visibility = boundTab.FindBarOpen ? Visibility.Visible : Visibility.Collapsed;
        }
        else if (e.PropertyName is nameof(NoteEditorViewModel.Header) or nameof(NoteEditorViewModel.Metadata) or nameof(NoteEditorViewModel.IssueStatus))
        {
            UpdateStatus();
        }
        else if (e.PropertyName is nameof(NoteEditorViewModel.Outline))
        {
            BindOutline();
            // A command highlights right after its reparse (ApplyText) and typing after its pause; a fold shows at once.
            var reparsed = !ReferenceEquals(outlineParse, boundTab.Parsed);
            outlineParse = boundTab.Parsed;
            if (reparsed) ScheduleHighlight();
            else
            {
                // Folds just set by a command: one hiding the caret stays until the next edit.
                foldsCheckedText = boundTab.Text;
                ApplyHighlight();
            }
        }
        else if (e.PropertyName is nameof(NoteEditorViewModel.SlideIndex) or nameof(NoteEditorViewModel.KanbanMode) or nameof(NoteEditorViewModel.DiffMode) or nameof(NoteEditorViewModel.DiffAgainstText) or nameof(NoteEditorViewModel.FocusMode))
        {
            BindOutline();
            ApplyHighlight();
            RefreshPreview(force: true);
            if (e.PropertyName is nameof(NoteEditorViewModel.FocusMode))
            {
                ApplyViewMode(boundTab.ViewMode);
            }
        }
    }

    private void OnEditorTextChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || !ReferenceEquals(boundTab, ViewModel.CurrentNote) || NoteSecurity.Blocking || isApplyingText || highlighter.IsApplying || composing || ViewModel.CurrentNote is null)
        {
            return;
        }

        EditorBox.Document.GetText(TextGetOptions.None, out var text);
        text = ReadEditorText(text);
        if (text == ViewModel.CurrentNote.Text) return;
        var selection = GetSelection();
        ViewModel.CurrentNote.SetTextFromEditor(text, selection.Start, selection.Length);
        parseTimer.Stop();
        if (SettingsService.Instance.Preview.LivePreview)
        {
            parseTimer.Start();
        }

        ScheduleHighlight();
        RebuildLineNumbers();
        ScheduleMinimap();
        UpdateStatus();
    }

    private static string ReadEditorText(string text) => EditorTextSync.FromStory(text);

    private void OnEditorSelectionChanged(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || !ReferenceEquals(boundTab, ViewModel.CurrentNote) || NoteSecurity.Blocking || isApplyingText || highlighter.IsApplying) return;
        if (ViewModel.CurrentNote is not null && !isApplyingText)
        {
            var selection = GetSelection();
            ViewModel.CurrentNote.UpdateSelection(selection.Start, selection.Length);
        }

        QueueSelectionChrome();
    }

}
