using MarkdownMkII.Core.Editor;
using MarkdownMkII.Core.Models;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace MarkdownMkII.Views;

public sealed partial class EditorPage
{
    private void ApplyViewMode(EditorViewMode mode)
    {
        if (!isApplyingText) AnchorEditorTopLine();
        var editor = SettingsService.Instance.Editor;
        var split = mode is EditorViewMode.Split or EditorViewMode.SplitVertical;
        EditorColumn.Width = mode == EditorViewMode.Preview
            ? new GridLength(0)
            : new GridLength(editor.EditorPaneStar, GridUnitType.Star);
        PreviewColumn.Width = mode == EditorViewMode.Editor
            ? new GridLength(0)
            : new GridLength(editor.PreviewPaneStar, GridUnitType.Star);
        EditorPane.Visibility = mode == EditorViewMode.Preview ? Visibility.Collapsed : Visibility.Visible;
        EditorBox.Visibility = mode == EditorViewMode.Preview ? Visibility.Collapsed : Visibility.Visible;
        LineNumberScroller.Visibility = mode == EditorViewMode.Preview || !editor.ShowLineNumbers
            ? Visibility.Collapsed
            : Visibility.Visible;
        PreviewScroller.Visibility = mode == EditorViewMode.Editor ? Visibility.Collapsed : Visibility.Visible;
        EditorSplitter.Visibility = split ? Visibility.Visible : Visibility.Collapsed;
        LineNumberColumn.Width = editor.ShowLineNumbers ? GridLength.Auto : new GridLength(0);
        LayoutEditorPreview(mode);
        var focus = ViewModel.CurrentNote?.FocusMode == true;
        var showOutline = SettingsService.Instance.Editor.ShowOutline && !focus;
        HeadingRailColumn.Width = new GridLength(showOutline ? 14 : 0);
        HeadingRailCanvas.Visibility = showOutline ? Visibility.Visible : Visibility.Collapsed;
        OutlineSplitColumn.Width = new GridLength(showOutline ? 6 : 0);
        OutlineColumn.Width = showOutline
            ? new GridLength(editor.OutlinePaneWidth)
            : new GridLength(0);
        PreviewSplitter.Visibility = showOutline ? Visibility.Visible : Visibility.Collapsed;
        var outlineShown = OutlinePanel.Visibility == Visibility.Visible;
        OutlinePanel.Visibility = showOutline ? Visibility.Visible : Visibility.Collapsed;
        // A note load refreshes the link panels itself once its view is set.
        if (showOutline && !outlineShown && !isApplyingText) RefreshLinkPanels();
        MinimapColumn.Width = editor.ShowMinimap && !focus ? new GridLength(76) : new GridLength(0);
        MinimapPanel.Visibility = editor.ShowMinimap && !focus ? Visibility.Visible : Visibility.Collapsed;
        DispatcherQueue.TryEnqueue(RebuildMinimap);
        RebuildLineNumbers();
    }

    private void LayoutEditorPreview(EditorViewMode mode)
    {
        var vertical = mode == EditorViewMode.SplitVertical;
        var editor = SettingsService.Instance.Editor;
        if (vertical)
        {
            Grid.SetColumn(EditorPane, 0);
            Grid.SetColumnSpan(EditorPane, 3);
            Grid.SetRow(EditorPane, 0);
            Grid.SetRowSpan(EditorPane, 1);
            Grid.SetColumn(EditorSplitter, 0);
            Grid.SetColumnSpan(EditorSplitter, 3);
            Grid.SetRow(EditorSplitter, 1);
            Grid.SetRowSpan(EditorSplitter, 1);
            Grid.SetColumn(PreviewScroller, 0);
            Grid.SetColumnSpan(PreviewScroller, 3);
            Grid.SetRow(PreviewScroller, 2);
            Grid.SetRowSpan(PreviewScroller, 1);
            EditorSplitCol.Width = new GridLength(0);
            EditorSplitRow.Height = new GridLength(6);
            EditorRow.Height = new GridLength(editor.EditorPaneStar, GridUnitType.Star);
            PreviewRow.Height = new GridLength(editor.PreviewPaneStar, GridUnitType.Star);
        }
        else
        {
            Grid.SetColumn(EditorPane, 0);
            Grid.SetColumnSpan(EditorPane, 1);
            Grid.SetRow(EditorPane, 0);
            Grid.SetRowSpan(EditorPane, 3);
            Grid.SetColumn(EditorSplitter, 1);
            Grid.SetColumnSpan(EditorSplitter, 1);
            Grid.SetRow(EditorSplitter, 0);
            Grid.SetRowSpan(EditorSplitter, 3);
            Grid.SetColumn(PreviewScroller, 2);
            Grid.SetColumnSpan(PreviewScroller, 1);
            Grid.SetRow(PreviewScroller, 0);
            Grid.SetRowSpan(PreviewScroller, 3);
            EditorSplitCol.Width = new GridLength(mode == EditorViewMode.Split ? 6 : 0);
            EditorSplitRow.Height = new GridLength(0);
            EditorRow.Height = new GridLength(1, GridUnitType.Star);
            PreviewRow.Height = new GridLength(1, GridUnitType.Star);
        }

        var bar = EditorSplitterBar;
        if (vertical)
        {
            bar.Width = double.NaN;
            bar.Height = 1;
            bar.HorizontalAlignment = HorizontalAlignment.Stretch;
            bar.VerticalAlignment = VerticalAlignment.Center;
        }
        else
        {
            bar.Width = 1;
            bar.Height = double.NaN;
            bar.HorizontalAlignment = HorizontalAlignment.Center;
            bar.VerticalAlignment = VerticalAlignment.Stretch;
        }
    }

    private void ApplyEditorSettings()
    {
        var editor = SettingsService.Instance.Editor;
        // Setting the font, wrapping or line spacing reflows the whole document even when the value is the same.
        var wrapping = editor.WordWrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
        if (EditorBox.TextWrapping != wrapping) EditorBox.TextWrapping = wrapping;
        if (EditorBox.FontFamily?.Source != editor.FontFamily) EditorBox.FontFamily = new FontFamily(editor.FontFamily);
        if (EditorBox.FontSize != editor.FontSize) EditorBox.FontSize = editor.FontSize;
        try
        {
            var spacing = (float)Math.Clamp(editor.LineHeight <= 0 ? 1.35 : editor.LineHeight, 1.0, 2.5);
            var format = EditorBox.Document.GetDefaultParagraphFormat();
            if (format.LineSpacingRule != Microsoft.UI.Text.LineSpacingRule.Multiple || format.LineSpacing != spacing)
                format.SetLineSpacing(Microsoft.UI.Text.LineSpacingRule.Multiple, spacing);
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Editor", "Line spacing could not be applied", ex);
        }
        EditorBox.IsSpellCheckEnabled = editor.SpellCheck;
        EditorBox.DisabledFormattingAccelerators = DisabledFormattingAccelerators.All;
        // History lives in TextUndoHistory; a native stack would keep extra copies of deleted text.
        EditorBox.Document.UndoLimit = 0;
        highlightTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(50, editor.HighlightDebounceMs));
        parseTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(50, SettingsService.Instance.Preview.LivePreviewDelayMs));
        gutterFont = default;
        // Line numbers, outline and minimap also depend on the view and focus modes: ApplyViewMode owns them.
        ApplyViewMode(ViewModel.CurrentNote?.ViewMode ?? EditorViewMode.Editor);
        UpdateCurrentLineHighlight();
    }

    /// <summary>The settings a rendered preview depends on; the editor font and the panes do not matter.</summary>
    private static (double Zoom, bool RemoteImages, bool LivePreview) PreviewSettings()
    {
        var preview = SettingsService.Instance.Preview;
        return (preview.Zoom, preview.LoadRemoteImages, preview.LivePreview);
    }

    private void RebuildMinimap()
    {
        if (MinimapCanvas is null || MinimapViewport is null) return;
        var tab = ViewModel.CurrentNote;
        var height = MinimapCanvas.ActualHeight;
        var width = MinimapCanvas.ActualWidth;
        // A rebuild queued before a lock or Unloaded must not draw the text again.
        if (tab is null || !IsLoaded || NoteSecurity.Blocking || height <= 1 || width <= 1 || !SettingsService.Instance.Editor.ShowMinimap)
        {
            MinimapCanvas.Children.Clear();
            MinimapViewport.Visibility = Visibility.Collapsed;
            minimapText = null;
            return;
        }
        // Cache the miniature: scrolling only moves the viewport, even in very large files.
        if (!ReferenceEquals(minimapText, tab.Text) || minimapHeight != height || minimapWidth != width)
        {
            minimapText = tab.Text;
            minimapHeight = height;
            minimapWidth = width;
            var map = tab.Metrics.Lines;
            miniatureExtent = Math.Min(height, Math.Max(4, map.LineCount * 4.0));
            var step = Math.Max(1, (int)Math.Ceiling(map.LineCount / 400.0));
            var glyphHeight = Math.Max(1, Math.Min(4, miniatureExtent * step / map.LineCount));
            minimapFont ??= new FontFamily("Cascadia Code");
            var shown = 0;
            for (var line = 0; line < map.LineCount; line += step)
            {
                var text = map.LineText(line);
                if (string.IsNullOrWhiteSpace(text)) continue;
                var heading = text.TrimStart().StartsWith('#');
                TextBlock glyph;
                if (shown < MinimapCanvas.Children.Count) glyph = (TextBlock)MinimapCanvas.Children[shown];
                else
                {
                    glyph = new TextBlock { FontFamily = minimapFont, FontSize = 3, LineHeight = 4, TextWrapping = TextWrapping.NoWrap, IsHitTestVisible = false };
                    Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(glyph, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
                    MinimapCanvas.Children.Add(glyph);
                }
                glyph.Text = text[..Math.Min(text.Length, 90)].Replace("\t", "  ");
                glyph.MaxWidth = width;
                glyph.MaxHeight = glyphHeight;
                glyph.Foreground = EditorBox.Foreground;
                glyph.FontWeight = heading ? FontWeights.Bold : FontWeights.Normal;
                glyph.Opacity = heading ? 0.9 : 0.6;
                Canvas.SetTop(glyph, line / (double)map.LineCount * miniatureExtent);
                shown++;
            }
            while (MinimapCanvas.Children.Count > shown) MinimapCanvas.Children.RemoveAt(MinimapCanvas.Children.Count - 1);
        }
        UpdateMinimapViewport();
    }

    // Typing changes the text on every key: rebuild the miniature once the text settles.
    private void ScheduleMinimap()
    {
        if (minimapTimer is null)
        {
            minimapTimer = DispatcherQueue.CreateTimer();
            minimapTimer.IsRepeating = false;
            minimapTimer.Interval = TimeSpan.FromMilliseconds(400);
            minimapTimer.Tick += (_, _) => RebuildMinimap();
        }
        minimapTimer.Stop();
        minimapTimer.Start();
    }

    private void UpdateMinimapViewport()
    {
        if (MinimapViewport is null || miniatureExtent <= 0) return;
        var scroller = ViewModel.CurrentNote?.ViewMode == EditorViewMode.Preview ? PreviewScroller : editorScroller;
        if (scroller is null) return;
        var extent = Math.Max(1, scroller.ExtentHeight);
        var viewport = Math.Clamp(scroller.ViewportHeight / extent * miniatureExtent, Math.Min(10, miniatureExtent), miniatureExtent);
        MinimapViewport.Height = viewport;
        MinimapViewport.Margin = new Thickness(0, Math.Clamp(scroller.VerticalOffset / extent * miniatureExtent, 0, miniatureExtent - viewport), 0, 0);
        MinimapViewport.Visibility = Visibility.Visible;
    }

    private void OnMinimapSizeChanged(object sender, SizeChangedEventArgs e) => RebuildMinimap();

    private double? minimapTarget;

    // Like a scrollbar: only the view moves, never the caret or the focus, and at most once per frame.
    private void NavigateMinimap(PointerRoutedEventArgs e)
    {
        if (ViewModel.CurrentNote is null || miniatureExtent <= 0) return;
        minimapTarget = Math.Clamp(e.GetCurrentPoint(MinimapCanvas).Position.Y / miniatureExtent, 0, 1);
        anchorHeld = false;
        QueueFrame(FrameWork.Minimap);
        e.Handled = true;
    }

    private void ApplyMinimapTarget()
    {
        if (minimapTarget is not { } ratio || ViewModel.CurrentNote is not { } tab) return;
        minimapTarget = null;
        var scroller = tab.ViewMode == EditorViewMode.Preview ? PreviewScroller : editorScroller;
        scroller?.ChangeView(null, ratio * scroller.ScrollableHeight, null, true);
    }

    private void OnMinimapPressed(object sender, PointerRoutedEventArgs e)
    {
        draggingMinimap = MinimapCanvas.CapturePointer(e.Pointer);
        NavigateMinimap(e);
    }

    private void OnMinimapMoved(object sender, PointerRoutedEventArgs e)
    {
        // A release outside the window (Alt+Tab, a dialog) can leave the drag flag set: hovering must not scroll.
        if (draggingMinimap && e.GetCurrentPoint(MinimapCanvas).IsInContact) NavigateMinimap(e);
    }

    private void OnMinimapReleased(object sender, PointerRoutedEventArgs e)
    {
        draggingMinimap = false;
        MinimapCanvas.ReleasePointerCapture(e.Pointer);
    }

    private void InitializeStatusActions()
    {
        var goToLine = Strings.T("GoToLine");
        ToolTipService.SetToolTip(StatusLineButton, goToLine);
        AutomationProperties.SetHelpText(StatusLineButton, goToLine);
    }

    private void OnStatusPathClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CurrentNote?.FilePath is { } path) LocalFileLauncher.RevealInExplorer(path);
        else _ = SafeTask.RunAsync("Editor", ViewModel.RenameAsync);
    }
    private void OnStatusLineClick(object sender, RoutedEventArgs e)
        => _ = SafeTask.RunAsync("Editor", () => ViewModel.GoToLineCommand.ExecuteAsync(null));
    private void OnRetrySave(object sender, RoutedEventArgs e)
        => _ = SafeTask.RunAsync("Editor", () => ViewModel.FlushAsync());

    private void OnEditorWheel(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(EditorBox);
        if (!point.Properties.IsHorizontalMouseWheel &&
            Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down))
        {
            AdjustEditorFont(point.Properties.MouseWheelDelta > 0 ? 1 : -1);
            e.Handled = true;
        }
    }

    private void AdjustEditorFont(int delta)
    {
        var size = Math.Clamp(SettingsService.Instance.Editor.FontSize + delta, 10, 32);
        _ = SettingsService.Instance.UpdateAsync(SettingsArea.Editor, s => s.Editor.FontSize = size);
    }

    private void OnEditorSplitterPressed(object sender, PointerRoutedEventArgs e)
        => BeginSplit(
            Splitter.EditorPreview,
            EditorPreviewHost,
            e,
            (UIElement)sender,
            ViewModel.CurrentNote?.ViewMode == EditorViewMode.SplitVertical);

    private void OnPreviewSplitterPressed(object sender, PointerRoutedEventArgs e)
        => BeginSplit(Splitter.Outline, WorkGrid, e, (UIElement)sender, false);

    private void BeginSplit(Splitter kind, Grid host, PointerRoutedEventArgs e, UIElement source, bool rows)
    {
        isSplitting = true;
        splitKind = kind;
        splitGrid = host;
        splitUsesRows = rows;
        lastSplitX = splitStartX = rows
            ? e.GetCurrentPoint(host).Position.Y
            : e.GetCurrentPoint(host).Position.X;
        splitStartWidth = OutlineWidth();
        source.CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void OnSplitterMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!isSplitting || splitGrid is null)
        {
            return;
        }

        var position = splitUsesRows
            ? e.GetCurrentPoint(splitGrid).Position.Y
            : e.GetCurrentPoint(splitGrid).Position.X;
        if (splitKind == Splitter.Outline)
        {
            // Only the outline column moves: the work area keeps its star width and follows the window.
            OutlineColumn.Width = new GridLength(PaneSplit.DragOutline(splitStartWidth, position - splitStartX));
            e.Handled = true;
            return;
        }

        var delta = position - lastSplitX;
        lastSplitX = position;
        var (editorSize, previewSize) = MovedEditorSplit(splitUsesRows, delta);
        if (splitUsesRows)
        {
            EditorRow.Height = new GridLength(editorSize);
            PreviewRow.Height = new GridLength(previewSize);
        }
        else
        {
            EditorColumn.Width = new GridLength(editorSize);
            PreviewColumn.Width = new GridLength(previewSize);
        }

        e.Handled = true;
    }

    /// <summary>Editor and preview sizes once their splitter moves <paramref name="delta"/> pixels; stacked panes keep 80 px.</summary>
    private (double Editor, double Preview) MovedEditorSplit(bool rows, double delta) => rows
        ? (Math.Max(80, EditorRow.ActualHeight + delta), Math.Max(80, PreviewRow.ActualHeight - delta))
        : (Math.Max(EditorColumn.MinWidth, EditorColumn.ActualWidth + delta), Math.Max(PreviewColumn.MinWidth, PreviewColumn.ActualWidth - delta));

    private const double SplitterKeyStep = 16;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? splitSaveTimer;
    private SplitLayout pendingSplitSave;

    // The arrow keys move a focused splitter like a short drag: left and right, or up and down while the panes are stacked.
    private void OnSplitterKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var outline = ReferenceEquals(sender, PreviewSplitter);
        var rows = !outline && ViewModel.CurrentNote?.ViewMode == EditorViewMode.SplitVertical;
        var direction = e.Key switch
        {
            VirtualKey.Left when !rows => -1,
            VirtualKey.Right when !rows => 1,
            VirtualKey.Up when rows => -1,
            VirtualKey.Down when rows => 1,
            _ => 0
        };
        if (direction == 0 || isSplitting) return;
        e.Handled = true;
        var delta = direction * SplitterKeyStep;
        var (editorSize, previewSize) = outline ? (0d, 0d) : MovedEditorSplit(rows, delta);
        var layout = ApplySplit(
            outline ? Splitter.Outline : Splitter.EditorPreview,
            editorSize,
            previewSize,
            outline ? PaneSplit.DragOutline(OutlineWidth(), delta) : OutlineWidth());

        // A held key repeats many times a second: save once the keys rest, as a drag saves once released.
        pendingSplitSave = new(
            layout.EditorStar ?? pendingSplitSave.EditorStar,
            layout.PreviewStar ?? pendingSplitSave.PreviewStar,
            layout.OutlineWidth ?? pendingSplitSave.OutlineWidth);
        if (splitSaveTimer is null)
        {
            splitSaveTimer = DispatcherQueue.CreateTimer();
            splitSaveTimer.IsRepeating = false;
            splitSaveTimer.Interval = TimeSpan.FromMilliseconds(400);
            splitSaveTimer.Tick += (_, _) =>
            {
                SaveSplit(pendingSplitSave);
                pendingSplitSave = default;
            };
        }

        splitSaveTimer.Stop();
        splitSaveTimer.Start();
    }

    private void OnSplitterReleased(object sender, PointerRoutedEventArgs e)
    {
        EndSplit();
        if (sender is UIElement element)
        {
            element.ReleasePointerCaptures();
        }

        e.Handled = true;
    }

    private void OnSplitterCaptureLost(object sender, PointerRoutedEventArgs e) => EndSplit();

    private void EndSplit()
    {
        if (!isSplitting)
        {
            return;
        }

        isSplitting = false;
        splitGrid = null;
        var vertical = ViewModel.CurrentNote?.ViewMode == EditorViewMode.SplitVertical;
        SaveSplit(ApplySplit(
            splitKind,
            vertical ? EditorRow.ActualHeight : EditorColumn.ActualWidth,
            vertical ? PreviewRow.ActualHeight : PreviewColumn.ActualWidth,
            OutlineWidth()));
    }

    /// <summary>Sets the panes to what a moved splitter leaves: the editor/preview ratio in stars, or the outline width.</summary>
    private SplitLayout ApplySplit(Splitter kind, double editorSize, double previewSize, double outlineWidth)
    {
        var mode = ViewModel.CurrentNote?.ViewMode ?? EditorViewMode.Editor;
        var layout = PaneSplit.End(kind, mode, OutlinePanel.Visibility == Visibility.Visible, editorSize, previewSize, outlineWidth);
        if (layout is { EditorStar: { } editorStar, PreviewStar: { } previewStar })
        {
            if (mode == EditorViewMode.SplitVertical)
            {
                EditorRow.Height = new GridLength(editorStar, GridUnitType.Star);
                PreviewRow.Height = new GridLength(previewStar, GridUnitType.Star);
            }
            else
            {
                EditorColumn.Width = new GridLength(editorStar, GridUnitType.Star);
                PreviewColumn.Width = new GridLength(previewStar, GridUnitType.Star);
            }
        }

        if (layout.OutlineWidth is { } outline) OutlineColumn.Width = new GridLength(outline);
        return layout;
    }

    private static void SaveSplit(SplitLayout layout)
    {
        if (layout is { EditorStar: { } editorStar, PreviewStar: { } previewStar })
        {
            _ = SettingsService.Instance.UpdateStateAsync(s =>
            {
                s.Editor.EditorPaneStar = editorStar;
                s.Editor.PreviewPaneStar = previewStar;
            });
        }

        if (layout.OutlineWidth is { } outline)
            _ = SettingsService.Instance.UpdateStateAsync(s => s.Editor.OutlinePaneWidth = outline);
    }

    // The width set during a drag, which layout may not have measured yet.
    private double OutlineWidth() => OutlineColumn.Width.IsAbsolute ? OutlineColumn.Width.Value : OutlineColumn.ActualWidth;
}
