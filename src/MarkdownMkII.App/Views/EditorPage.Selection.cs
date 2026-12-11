using MarkdownMkII.Core.Text;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MarkdownMkII.Views;

public sealed partial class EditorPage
{
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? selectionStatsTimer;
    private CancellationTokenSource? selectionStatsRequest;
    private (string Text, int Start, int Length)? statisticsSelection;
    private int currentHeadingLine = -1;
    private (int Line, int Column) shownCaret = (-1, -1);
    private (int Line, IReadOnlyList<OutlineNode>? Outline) shownCrumb = (-1, null);

    private void QueueSelectionChrome() => QueueFrame(FrameWork.Selection);

    /// <summary>Selection-only status: everything else in the status bar follows text and save changes.</summary>
    private void UpdateSelectionChrome()
    {
        if (ViewModel.CurrentNote is not { } tab) return;
        var selection = GetSelection();
        var line = UpdateCaretStatus(tab, selection.Start);
        UpdateHeadingIndicator(tab, line);
        QueueSelectionStatistics(tab, selection);
    }

    private int UpdateCaretStatus(NoteEditorViewModel tab, int start)
    {
        var map = tab.Metrics.Lines;
        var line = map.LineOfOffset(start);
        (int Line, int Column) caret = (line, start - map.OffsetOfLine(line));
        if (caret != shownCaret)
        {
            shownCaret = caret;
            StatusLine.Text = $"{caret.Line + 1}:{caret.Column + 1}";
        }
        if (line != shownCrumb.Line || !ReferenceEquals(tab.Outline, shownCrumb.Outline))
        {
            shownCrumb = (line, tab.Outline);
            var crumb = TocExtractor.Breadcrumb(tab.Outline, line);
            StatusHeading.Text = crumb.Count == 0 ? string.Empty : string.Join(" › ", crumb);
        }
        return line;
    }

    private void UpdateHeadingIndicator(NoteEditorViewModel tab, int line)
    {
        var heading = tab.Outline.LastOrDefault(h => h.SourceLine <= line)?.SourceLine ?? -1;
        if (heading == currentHeadingLine) return;
        currentHeadingLine = heading;
        foreach (var item in HeadingRailCanvas.Children.OfType<Border>())
        {
            var active = item.Tag is int source && source == heading;
            item.Background = (Brush)Application.Current.Resources[active ? "AccentFillColorDefaultBrush" : "DividerStrokeColorDefaultBrush"];
            item.Opacity = active ? 0.95 : 0.4;
        }
    }

    private void QueueSelectionStatistics(NoteEditorViewModel tab, (int Start, int Length) selection)
    {
        if (NoteSecurity.Blocking) return;
        var current = (tab.Text, selection.Start, selection.Length);
        if (statisticsSelection is { } previous && ReferenceEquals(previous.Text, tab.Text) && previous.Start == selection.Start && previous.Length == selection.Length) return;
        statisticsSelection = current;
        selectionStatsRequest?.Cancel();
        selectionStatsTimer ??= DispatcherQueue.CreateTimer();
        selectionStatsTimer.IsRepeating = false;
        selectionStatsTimer.Interval = TimeSpan.FromMilliseconds(100);
        selectionStatsTimer.Tick -= OnSelectionStatistics;
        selectionStatsTimer.Tick += OnSelectionStatistics;
        selectionStatsTimer.Stop(); selectionStatsTimer.Start();
    }

    private async void OnSelectionStatistics(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
    {
        if (ViewModel.CurrentNote is not { } tab || statisticsSelection is not { } selected || NoteSecurity.Blocking) return;
        selectionStatsRequest?.Dispose();
        var request = selectionStatsRequest = CancellationTokenSource.CreateLinkedTokenSource(NoteSecurity.OperationsToken);
        try
        {
            var stats = await tab.Metrics.SelectionAsync(selected.Start, selected.Length, request.Token);
            if (request.IsCancellationRequested || !IsLoaded || NoteSecurity.Blocking || !ReferenceEquals(tab, ViewModel.CurrentNote) || !ReferenceEquals(tab.Text, selected.Text) || GetSelection() != (selected.Start, selected.Length)) return;
            StatusWords.Text = (selected.Length > 0 ? stats.SelectedWords + "/" : "") + stats.Words + " " + Strings.T("Words");
            StatusChars.Text = (selected.Length > 0 ? stats.SelectedCharacters + "/" : "") + stats.Characters + " " + Strings.T("Characters");
            StatusRead.Text = "~" + Math.Max(1, (int)Math.Ceiling(stats.ReadingTime.TotalMinutes)) + " min" + (tab.IsLargeFile ? " · " + Strings.T("LargeFile") : "");
        }
        catch (OperationCanceledException) { }
    }

    private void ClearSelectionWork()
    {
        ClearFrameWork();
        selectionStatsTimer?.Stop(); selectionStatsRequest?.Cancel();
        statisticsSelection = null; currentHeadingLine = -1;
        shownCaret = (-1, -1); shownCrumb = (-1, null);
    }
}
