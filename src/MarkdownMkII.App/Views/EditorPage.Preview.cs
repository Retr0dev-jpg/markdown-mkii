using MarkdownMkII.Core.Editor;
using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace MarkdownMkII.Views;

public sealed partial class EditorPage
{
    // The text whose selection was last checked against the folds: only an edit since then unfolds around the caret.
    private string? foldsCheckedText;

    private void ApplyHighlight()
    {
        if (ViewModel.CurrentNote is null)
        {
            return;
        }

        if (composing)
        {
            ScheduleHighlight();
            return;
        }

        try
        {
            // A command updates the model before the control; painting now would use ranges of the old story.
            EditorBox.Document.GetText(Microsoft.UI.Text.TextGetOptions.None, out var shown);
            if (ReadEditorText(shown) != ViewModel.CurrentNote.Text)
            {
                return;
            }

            // Folded ranges come from the outline: one parsed before the latest keystrokes hides the wrong lines.
            if (ViewModel.CurrentNote.FoldedHeadings.Count > 0 && ViewModel.CurrentNote.Parsed?.Text != ViewModel.CurrentNote.Text)
            {
                ViewModel.CurrentNote.Reparse();
            }

            // Text typed or inserted inside a fold would be hidden as it appears: an edit unfolds the folds around the caret.
            if (!ReferenceEquals(foldsCheckedText, ViewModel.CurrentNote.Text))
            {
                foldsCheckedText = ViewModel.CurrentNote.Text;
                var (start, length) = GetSelection();
                if (EditorPageRules.RevealSelection(ViewModel.CurrentNote, start, length)) BindOutline();
            }

            // This pass also covers any highlight scheduled until now.
            highlightTimer.Stop();
            var hidden = HeadingFold.HiddenRanges(
                ViewModel.CurrentNote.Text,
                ViewModel.CurrentNote.Outline,
                ViewModel.CurrentNote.FoldedHeadings);
            // One search serves both the match count and the match highlighting.
            var matches = FindBar.Visibility == Visibility.Visible && !string.IsNullOrEmpty(FindBox.Text)
                ? FindReplace.FindAll(ViewModel.CurrentNote.Text, FindBox.Text, CurrentFindOptions())
                : null;
            FindCount.Text = matches is null ? string.Empty : Strings.Format(Strings.DefaultMap, "FindCount", matches.Count);
            highlighter.Apply(
                EditorBox,
                ViewModel.CurrentNote.Text,
                MarkdownMkII.Core.DocumentParser.IsLarge(ViewModel.CurrentNote.Text),
                ViewModel.CurrentNote.Parsed?.Text == ViewModel.CurrentNote.Text ? ViewModel.CurrentNote.Parsed.Syntax : null,
                matches,
                hidden);
            gutterHidden = GutterLayout.HiddenOffsets(hidden);
            // Batched formatting (BatchDisplayUpdates) can move rows; place the numbers on the final layout.
            RebuildLineNumbers();
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Editor", "Highlighting could not be applied", ex);
        }
    }

    private void ScheduleHighlight()
    {
        highlightTimer.Stop();
        highlightTimer.Start();
    }

    private bool previewRefreshPending;
    private bool previewRefreshForce;
    // The note the preview on screen was drawn for: no other note, possibly a protected one, may stay beside the editor.
    private NoteEditorViewModel? previewShownFor;

    // Callers start a refresh and move on; the refresh catches and logs its own failures.
    private void RefreshPreview(bool force = false) => _ = Services.SafeTask.RunAsync("Preview", () => RefreshPreviewAsync(force));

    private async Task RefreshPreviewAsync(bool force = false)
    {
        if (isRefreshingPreview)
        {
            // Re-run once the current refresh ends instead of dropping this request.
            previewRefreshPending = true;
            previewRefreshForce |= force;
            return;
        }

        if (NoteSecurity.Blocking || !IsLoaded)
        {
            return;
        }

        var tab = ViewModel.CurrentNote;
        if (tab is null)
        {
            PreviewHost.Content = null;
            previewShownFor = null;
            return;
        }

        if (!force && !SettingsService.Instance.Preview.LivePreview)
        {
            return;
        }

        if (tab.ViewMode == MarkdownMkII.Core.Models.EditorViewMode.Editor)
        {
            // Keep the outline current without building the preview IR or a hidden native visual
            // tree (especially expensive for multi-megabyte paragraphs). A reparse rebinds it through Outline.
            if (tab.Parsed?.Text != tab.Text) tab.Reparse(includePreview: false);
            else BindOutline();
            TagsLine.Text = tab.Metadata?.Tags.Count > 0
                ? string.Join("  ", tab.Metadata.Tags.Select(tag => "#" + tag)) : string.Empty;
            UpdateStatus();
            return;
        }

        isRefreshingPreview = true;
        try
        {
            var session = NoteArchive.Database.SessionVersion;
            var text = tab.Text;
            var previous = tab.NoteResources;
            if (tab.NoteId is { } noteId) tab.NoteResources = await ArchiveAssets.PreviewContextAsync(noteId, text);
            if (!IsLoaded) return;
            if (NoteSecurity.Blocking || session != NoteArchive.Database.SessionVersion || !ReferenceEquals(ViewModel.CurrentNote, tab) || tab.Text != text || tab.ViewMode == MarkdownMkII.Core.Models.EditorViewMode.Editor)
            {
                parseTimer.Stop(); parseTimer.Start(); return;
            }
            var parsed = tab.Parsed;
            if (EditorPageRules.NeedsReparse(tab, previous)) tab.Reparse();
            var offset = PreviewScroller.VerticalOffset;
            if (tab.DiffMode)
            {
                try
                {
                    var other = tab.DiffAgainstText;

                    PreviewHost.Content = other is null
                        ? new TextBlock { Text = Strings.T("CompareFailed"), Opacity = 0.7 }
                        : RenderDiff(DiffPreview.Rows(previous: other, current: tab.Text));
                }
                catch (IOException)
                {
                    PreviewHost.Content = new TextBlock { Text = Strings.T("CompareFailed"), Opacity = 0.7 };
                }
            }
            else if (tab.KanbanMode)
            {
                // The parse above matches the text: its outline saves a second full parse.
                PreviewHost.Content = RenderKanban(MarkdownKanban.Extract(tab.Text, tab.Outline));
            }
            else if (tab.Preview is not null)
            {
                // One pass over the text for all blocks, instead of fence and list ranges rebuilt for each one.
                var hiddenLines = tab.FoldedHeadings.Count > 0 ? HeadingFold.HiddenLines(tab.Text, tab.Outline, tab.FoldedHeadings) : [];
                var blocks = tab.Preview.Blocks
                    .Where(block => block.SourceLine < 0 || block.SourceLine >= hiddenLines.Length || !hiddenLines[block.SourceLine])
                    .ToList();
                var preview = new PreviewDocument(blocks, tab.Preview.FrontMatter, tab.Preview.FrontMatterRaw);
                if (tab.SlideIndex >= 0)
                {
                    var slides = ScrollMapper.Slides(preview.Blocks);
                    if (slides.Count == 0)
                    {
                        PreviewHost.Content = previewRenderer.Render(preview, ViewModel, SettingsService.Instance.Preview.Zoom);
                    }
                    else
                    {
                        var index = Math.Clamp(tab.SlideIndex, 0, slides.Count - 1);
                        var page = new PreviewDocument(slides[index], preview.FrontMatter, preview.FrontMatterRaw);
                        var stack = new StackPanel { Spacing = 12 };
                        stack.Children.Add(new TextBlock
                        {
                            Text = Strings.Format(Strings.DefaultMap, "SlideIndex", index + 1, slides.Count),
                            Opacity = 0.7
                        });
                        stack.Children.Add(previewRenderer.Render(page, ViewModel, SettingsService.Instance.Preview.Zoom));
                        PreviewHost.Content = stack;
                    }
                }
                else
                {
                    PreviewHost.Content = previewRenderer.Render(preview, ViewModel, SettingsService.Instance.Preview.Zoom);
                }
            }

            previewShownFor = tab;
            // A new parse rebinds the outline through Outline; a reused one raises nothing.
            if (ReferenceEquals(parsed, tab.Parsed)) BindOutline();
            TagsLine.Text = tab.Metadata?.Tags.Count > 0
                ? string.Join("  ", tab.Metadata.Tags.Select(tag => "#" + tag))
                : string.Empty;
            UpdateStatus();
            if (OutlinePanel.Visibility == Visibility.Visible) _ = SafeTask.RunAsync("Editor", RefreshOutgoingAsync);
            // The new blocks have no layout yet: without it the sync reads every block at the top and scrolls there.
            PreviewScroller.UpdateLayout();
            if (SettingsService.Instance.Preview.SyncScroll)
            {
                SyncPreviewToEditor();
            }
            else
            {
                PreviewScroller.ChangeView(null, offset, null, true);
            }
        }
        catch (OperationCanceledException)
        {
            // Lock or session change: the next unlock or edit schedules a fresh render.
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Preview", "Preview could not be refreshed", ex);
            if (!ReferenceEquals(previewShownFor, ViewModel.CurrentNote))
            {
                PreviewHost.Content = ViewModel.CurrentNote is null ? null : new TextBlock { Text = Strings.T("PreviewFailed"), Opacity = 0.7 };
                previewShownFor = null;
            }
        }
        finally
        {
            isRefreshingPreview = false;
            if (previewRefreshPending)
            {
                var pendingForce = previewRefreshForce;
                previewRefreshPending = previewRefreshForce = false;
                DispatcherQueue.TryEnqueue(() => RefreshPreview(pendingForce));
            }
        }
    }

    private Func<int, bool> gutterHidden = static _ => false;
    private int gutterHint;
    private (string Family, double Size, int Digits) gutterFont;
    private double gutterWidth, gutterClipHeight = -1;
    private double rowBaseline = double.NaN, labelBaseline = double.NaN;

    private void RebuildLineNumbers() => QueueFrame(FrameWork.Gutter);

    private void RenderLineNumbers()
    {
        if (!IsLoaded || !SettingsService.Instance.Editor.ShowLineNumbers || ViewModel.CurrentNote is not { } note
            || editorScroller is null || LineNumberScroller.Visibility != Visibility.Visible)
        {
            LineNumbers.Children.Clear();
            return;
        }
        var map = note.Metrics.Lines;
        var fontSize = SettingsService.Instance.Editor.FontSize;
        var font = (EditorBox.FontFamily.Source, fontSize, map.LineCount.ToString().Length);
        if (font != gutterFont)
        {
            gutterFont = font;
            gutterWidth = Math.Max(32, font.Item3 * fontSize * 0.65 + 16);
            rowBaseline = labelBaseline = double.NaN;
            LineNumbers.Width = gutterWidth;
            gutterClipHeight = -1;
            foreach (var label in LineNumbers.Children.OfType<TextBlock>()) StyleGutterLabel(label);
        }
        var height = Math.Max(0, EditorBox.ActualHeight);
        if (height != gutterClipHeight)
        {
            gutterClipHeight = height;
            LineNumbers.Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, gutterWidth, height) };
        }
        var shown = 0;
        try
        {
            var labels = GutterLayout.Labels(map.LineCount, EditorLineTop, line => gutterHidden(map.OffsetOfLine(line)),
                editorScroller.VerticalOffset, height, EditorBox.FontSize * 1.35, gutterHint);
            if (labels.Count == 0) return;
            gutterHint = labels[0].Line;
            if (double.IsNaN(rowBaseline)) rowBaseline = RowBaseline();
            foreach (var item in labels)
            {
                TextBlock label;
                if (shown < LineNumbers.Children.Count) label = (TextBlock)LineNumbers.Children[shown];
                else
                {
                    label = new TextBlock();
                    StyleGutterLabel(label);
                    LineNumbers.Children.Add(label);
                }
                var text = (item.Line + 1).ToString();
                if (label.Text != text) label.Text = text;
                if (double.IsNaN(labelBaseline))
                {
                    label.Measure(new Windows.Foundation.Size(gutterWidth, double.PositiveInfinity));
                    labelBaseline = label.BaselineOffset;
                }
                Canvas.SetTop(label, item.Top + rowBaseline - labelBaseline);
                shown++;
            }
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // A detached RichEdit document has no layout; the next load/resize redraws the gutter.
        }
        finally
        {
            while (LineNumbers.Children.Count > shown) LineNumbers.Children.RemoveAt(LineNumbers.Children.Count - 1);
        }
    }

    private void StyleGutterLabel(TextBlock label)
    {
        label.FontSize = gutterFont.Size;
        label.FontFamily = EditorBox.FontFamily;
        label.Width = gutterWidth - 8;
        label.TextAlignment = TextAlignment.Right;
    }

    /// <summary>Distance from the top of a row to its baseline; the same for every row in one font.</summary>
    private double RowBaseline()
    {
        var range = EditorBox.Document.GetRange(0, 0);
        // GetPoint uses host coordinates; only the distance between the two points is meaningful here.
        range.GetPoint(Microsoft.UI.Text.HorizontalCharacterAlignment.Left, Microsoft.UI.Text.VerticalCharacterAlignment.Baseline,
            Microsoft.UI.Text.PointOptions.Transform | Microsoft.UI.Text.PointOptions.ClientCoordinates, out var baseline);
        range.GetPoint(Microsoft.UI.Text.HorizontalCharacterAlignment.Left, Microsoft.UI.Text.VerticalCharacterAlignment.Top,
            Microsoft.UI.Text.PointOptions.Transform | Microsoft.UI.Text.PointOptions.ClientCoordinates, out var top);
        return baseline.Y - top.Y;
    }

    private void UpdateStatus()
    {
        var tab = ViewModel.CurrentNote;
        if (tab is null)
        {
            ClearStatus();
            return;
        }

        var selection = GetSelection();
        QueueSelectionStatistics(tab, selection);
        StatusPath.Text = tab.FilePath is { } filePath ? filePath + " · " + Strings.T("LocalFileBadge") : tab.Title;
        ToolTipService.SetToolTip(StatusPath, tab.FilePath);
        // A local file's path shows the file in File Explorer; a note's title renames the note.
        var pathAction = Strings.T(tab.FilePath is null ? "CmdRename.Label" : "StatusShowInExplorer");
        ToolTipService.SetToolTip(StatusPathButton, pathAction);
        AutomationProperties.SetHelpText(StatusPathButton, pathAction);
        StatusPathButton.IsEnabled = StatusLineButton.IsEnabled = true;
        UpdateCaretStatus(tab, selection.Start);
        // The debounced selection statistics own the counts once a note shows them; reading Metrics.Statistics
        // here would start a full count on every keystroke.
        if (!ReferenceEquals(statisticsShownFor, tab)) ShowStatistics(tab, tab.Stats, selected: false);
        StatusEncoding.Text = ViewModel.SaveStatus;
        RetrySaveButton.Visibility = ViewModel.SaveError is null ? Visibility.Collapsed : Visibility.Visible;
        var issues = tab.Parsed?.Diagnostics.Count ?? 0;
        if (issues > 0)
        {
            StatusEncoding.Text += " · " + Strings.Format(Strings.DefaultMap, "IssueCount", issues);
        }

        if (tab.IssueStatus is { } issue)
        {
            StatusEncoding.Text += " · " + issue;
        }
    }

    private void ShowStatistics(NoteEditorViewModel tab, DocumentStats stats, bool selected)
    {
        statisticsShownFor = tab;
        StatusWords.Text = Strings.Format(Strings.DefaultMap, "StatusWordCount", (selected ? stats.SelectedWords + "/" : "") + stats.Words);
        StatusRead.Text = Strings.Format(Strings.DefaultMap, "ReadingTime", Math.Max(1, (int)Math.Ceiling(stats.ReadingTime.TotalMinutes)))
            + (tab.IsLargeFile ? " · " + Strings.T("LargeFile") : "");
    }

    private void ClearStatus()
    {
        StatusPath.Text = string.Empty;
        ToolTipService.SetToolTip(StatusPath, null);
        ToolTipService.SetToolTip(StatusPathButton, null);
        AutomationProperties.SetHelpText(StatusPathButton, string.Empty);
        // Empty buttons would still take the focus.
        StatusPathButton.IsEnabled = StatusLineButton.IsEnabled = false;
        StatusWords.Text = string.Empty;
        StatusRead.Text = string.Empty;
        StatusLine.Text = string.Empty;
        StatusEncoding.Text = string.Empty;
        shownCaret = (-1, -1); statisticsShownFor = null;
    }

    private UIElement RenderKanban(IReadOnlyList<KanbanColumn> columns)
    {
        if (columns.Count == 0)
        {
            return new TextBlock { Text = Strings.T("KanbanEmpty"), Opacity = 0.7 };
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        foreach (var column in columns)
        {
            var stack = new StackPanel { Spacing = 8, Width = 220 };
            stack.Children.Add(new TextBlock
            {
                Text = Strings.Format(Strings.DefaultMap, "KanbanColumnTitle", column.Name, column.Cards.Count),
                FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
            });
            foreach (var card in column.Cards)
            {
                var line = card.Line;
                var body = new StackPanel { Spacing = 4 };
                // A check box makes the done state reachable from the keyboard and by screen readers.
                var done = new CheckBox { Content = new TextBlock { Text = card.Title, TextWrapping = TextWrapping.Wrap }, IsChecked = card.Done };
                AutomationProperties.SetName(done, card.Title);
                done.Click += (_, _) => ViewModel.CycleKanbanCard(line);
                body.Children.Add(done);
                var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                actions.Children.Add(KanbanMoveButton("←", Strings.Format(Strings.DefaultMap, "KanbanMoveLeft", card.Title), () => ViewModel.MoveKanbanCard(line, -1)));
                actions.Children.Add(KanbanMoveButton("→", Strings.Format(Strings.DefaultMap, "KanbanMoveRight", card.Title), () => ViewModel.MoveKanbanCard(line, 1)));
                body.Children.Add(actions);
                var border = new Border { Style = (Style)Resources["KanbanCardStyle"], Child = body };
                // Tapping the card outside its controls still toggles it; the controls handle their own taps.
                border.Tapped += (_, args) =>
                {
                    if (!WithinButton(args.OriginalSource as DependencyObject, border)) ViewModel.CycleKanbanCard(line);
                };
                stack.Children.Add(border);
            }

            row.Children.Add(stack);
        }

        return new ScrollViewer
        {
            Content = row,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
    }

    private static Button KanbanMoveButton(string arrow, string name, Action move)
    {
        var button = new Button { Content = arrow };
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, name);
        button.Click += (_, _) => move();
        return button;
    }

    private static bool WithinButton(DependencyObject? source, DependencyObject container)
    {
        for (var node = source; node is not null && !ReferenceEquals(node, container); node = VisualTreeHelper.GetParent(node))
        {
            if (node is Microsoft.UI.Xaml.Controls.Primitives.ButtonBase) return true;
        }

        return false;
    }

    private static UIElement RenderDiff(IReadOnlyList<DiffLine> lines)
    {
        if (lines.Count == 0)
        {
            return new TextBlock { Text = Strings.T("DiffNoChanges"), Opacity = 0.7 };
        }

        var stack = new StackPanel { Spacing = 2 };
        var limit = Math.Min(lines.Count, 400);
        for (var i = 0; i < limit; i++)
        {
            var line = lines[i];
            if (line.Kind == DiffPreview.Gap)
            {
                stack.Children.Add(new TextBlock { Text = "…", Opacity = 0.7, Padding = new Thickness(8, 2, 8, 2) });
                continue;
            }

            var color = line.Kind switch
            {
                '+' => Windows.UI.Color.FromArgb(40, 16, 124, 16),
                '-' => Windows.UI.Color.FromArgb(40, 196, 43, 28),
                _ => Windows.UI.Color.FromArgb(0, 0, 0, 0)
            };
            stack.Children.Add(new Border
            {
                Background = new SolidColorBrush(color),
                Padding = new Thickness(8, 2, 8, 2),
                Child = new TextBlock
                {
                    Text = line.Kind + " " + line.Text,
                    FontFamily = new FontFamily("Cascadia Code"),
                    TextWrapping = TextWrapping.Wrap
                }
            });
        }

        if (lines.Count > limit)
        {
            stack.Children.Add(new TextBlock { Text = "…", Opacity = 0.7 });
        }

        return stack;
    }
}
