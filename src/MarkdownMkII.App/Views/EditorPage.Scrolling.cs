using MarkdownMkII.Core.Editor;
using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Editor;
using MarkdownMkII.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace MarkdownMkII.Views;

public sealed partial class EditorPage
{
    [Flags]
    private enum FrameWork { None = 0, ScrollSync = 1, Selection = 2, Gutter = 4, CurrentLine = 8, Minimap = 16 }

    private readonly ScrollSyncGate scrollSync = new();
    private FrameWork frameWork;
    private PointerEventHandler? editorPointerInput;
    private KeyEventHandler? editorKeyInput;
    private double lastExtentHeight = -1, lastViewportWidth = -1;

    private void OnEditorLoaded(object sender, RoutedEventArgs e)
    {
        WireEditorScroller();
        ApplyEditorSettings();
    }

    private void WireEditorScroller()
    {
        if (editorScroller is not null)
        {
            return;
        }

        editorScroller = VisualTree.FindDescendant<ScrollViewer>(EditorBox);
        if (editorScroller is null)
        {
            return;
        }

        editorScroller.ViewChanged += OnEditorScrollChanged;
        editorPointerInput ??= (_, _) => OnUserScrollInput(ScrollPane.Editor);
        editorKeyInput ??= (_, _) => OnUserScrollInput(ScrollPane.Editor);
        editorScroller.RemoveHandler(PointerWheelChangedEvent, editorPointerInput);
        editorScroller.RemoveHandler(PointerPressedEvent, editorPointerInput);
        EditorBox.RemoveHandler(KeyDownEvent, editorKeyInput);
        editorScroller.AddHandler(PointerWheelChangedEvent, editorPointerInput, true);
        editorScroller.AddHandler(PointerPressedEvent, editorPointerInput, true);
        EditorBox.AddHandler(KeyDownEvent, editorKeyInput, true);
    }

    private void WirePreviewInput()
    {
        PointerEventHandler pointer = (_, _) => OnUserScrollInput(ScrollPane.Preview);
        PreviewScroller.AddHandler(PointerWheelChangedEvent, pointer, true);
        PreviewScroller.AddHandler(PointerPressedEvent, pointer, true);
        PreviewScroller.AddHandler(KeyDownEvent, new KeyEventHandler((_, _) => OnUserScrollInput(ScrollPane.Preview)), true);
    }

    /// <summary>Coalesces scroll sync, selection chrome, line numbers and the current line into one pass per frame.</summary>
    private void QueueFrame(FrameWork work)
    {
        if (NoteSecurity.Blocking || !IsLoaded)
        {
            // No frame will take this sync, and a pending one keeps every later scroll from queuing another.
            if (work.HasFlag(FrameWork.ScrollSync)) scrollSync.Take();
            return;
        }
        if (frameWork == FrameWork.None) CompositionTarget.Rendering += OnEditorFrame;
        frameWork |= work;
    }

    private void OnEditorFrame(object? sender, object e)
    {
        CompositionTarget.Rendering -= OnEditorFrame;
        var work = frameWork;
        frameWork = FrameWork.None;
        if (NoteSecurity.Blocking || !IsLoaded || ViewModel.CurrentNote is null)
        {
            scrollSync.Take();
            return;
        }
        if (work.HasFlag(FrameWork.Minimap)) ApplyMinimapTarget();
        if (work.HasFlag(FrameWork.ScrollSync)) RunScrollSync();
        if (work.HasFlag(FrameWork.Selection)) UpdateSelectionChrome();
        if (work.HasFlag(FrameWork.Gutter)) RenderLineNumbers();
        if ((work & (FrameWork.Selection | FrameWork.Gutter | FrameWork.CurrentLine)) != 0) UpdateCurrentLineHighlight(work.HasFlag(FrameWork.Selection));
    }

    private void ClearFrameWork()
    {
        CompositionTarget.Rendering -= OnEditorFrame;
        frameWork = FrameWork.None;
        minimapTarget = null;
        editorAnchorOffset = -1;
        anchorHeld = false;
        rewrapTimer?.Stop();
        minimapTimer?.Stop();
        findTimer?.Stop();
        scrollSync.Reset();
    }

    private void OnEditorScrollChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        UpdateMinimapViewport();
        if (!e.IsIntermediate) AnchorEditorTopLine();
        var work = FrameWork.Gutter;
        if (SettingsService.Instance.Preview.SyncScroll && scrollSync.Changed(ScrollPane.Editor, e.IsIntermediate))
            work |= FrameWork.ScrollSync;
        QueueFrame(work);
    }

    private void OnPreviewScrollChanged(object sender, ScrollViewerViewChangedEventArgs e)
    {
        UpdateMinimapViewport();
        if (SettingsService.Instance.Preview.SyncScroll && scrollSync.Changed(ScrollPane.Preview, e.IsIntermediate))
            QueueFrame(FrameWork.ScrollSync);
    }

    private int editorAnchorOffset = -1;
    private bool anchorHeld;

    private void AnchorEditorTopLine()
    {
        if (!anchorHeld && editorScroller is { ViewportWidth: > 0 } && EditorBox.Visibility == Visibility.Visible)
            editorAnchorOffset = EditorTopOffset();
    }

    private void OnUserScrollInput(ScrollPane pane)
    {
        scrollSync.UserInput(pane);
        anchorHeld = false;
    }

    // Wrapping changes (resize, view switch, font) move every line without a ViewChanged event.
    private void OnEditorLayoutUpdated(object? sender, object e)
    {
        if (editorScroller is null) return;
        if (editorScroller.ExtentHeight == lastExtentHeight && editorScroller.ViewportWidth == lastViewportWidth) return;
        var rewrapped = editorScroller.ViewportWidth != lastViewportWidth;
        lastExtentHeight = editorScroller.ExtentHeight;
        lastViewportWidth = editorScroller.ViewportWidth;
        if (rewrapped)
        {
            anchorHeld = editorAnchorOffset >= 0;
            RestoreEditorAnchor();
            WatchRewrap();
        }
        QueueFrame(FrameWork.Gutter);
    }

    private DispatcherQueueTimer? rewrapTimer;
    private int rewrapTicks;

    // RichEdit reflows after a width change on its own schedule and raises no event when done,
    // so line positions read right after the change can be stale: re-read them for a short while.
    private void WatchRewrap()
    {
        rewrapTicks = 6;
        if (rewrapTimer is null)
        {
            rewrapTimer = DispatcherQueue.CreateTimer();
            rewrapTimer.Interval = TimeSpan.FromMilliseconds(250);
            rewrapTimer.Tick += (_, _) =>
            {
                RestoreEditorAnchor();
                QueueFrame(FrameWork.Gutter);
                if (--rewrapTicks > 0) return;
                rewrapTimer.Stop();
                anchorHeld = false;
            };
        }
        rewrapTimer.Stop();
        rewrapTimer.Start();
    }

    // The scroller keeps its pixel offset across a rewrap; keep the text at the top edge instead.
    private void RestoreEditorAnchor()
    {
        if (!anchorHeld || editorAnchorOffset < 0 || editorScroller is not { ViewportWidth: > 0 } scroller
            || ViewModel.CurrentNote is not { } tab || editorAnchorOffset > tab.Text.Length) return;
        try
        {
            var target = Math.Clamp(EditorOffsetTop(editorAnchorOffset) - EditorBox.Padding.Top, 0, scroller.ScrollableHeight);
            if (Math.Abs(scroller.VerticalOffset - target) >= 0.5) scroller.ChangeView(null, target, null, true);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // A detached RichEdit document has no layout; the next rewrap tick or scroll anchors again.
        }
    }

    private void RunScrollSync()
    {
        switch (scrollSync.Take())
        {
            case ScrollPane.Editor: SyncPreviewToEditor(); break;
            case ScrollPane.Preview: SyncEditorToPreview(); break;
        }
    }

    /// <summary>Top of the line's first row in the scroller's content coordinates.</summary>
    private double EditorLineTop(int line) => EditorOffsetTop(ViewModel.CurrentNote!.Metrics.Lines.OffsetOfLine(line));

    /// <summary>Top of the row that holds <paramref name="offset"/> in the scroller's content coordinates.</summary>
    private double EditorOffsetTop(int offset)
    {
        // RichEdit reports story coordinates: they ignore the scroll offset and exclude the padding.
        EditorBox.Document.GetRange(offset, offset).GetRect(PointOptions.Transform, out var rect, out _);
        return EditorBox.Padding.Top + rect.Y;
    }

    /// <summary>The first character of the row at the top edge: a long wrapped line can start screens above it.</summary>
    private int EditorTopOffset()
    {
        if (ViewModel.CurrentNote is not { } tab || editorScroller is null) return 0;
        var map = tab.Metrics.Lines;
        var line = EditorTopLine();
        var start = map.OffsetOfLine(line);
        try
        {
            double Top(int index) => EditorOffsetTop(start + index);
            var length = Math.Max(1, map.OffsetOfLine(line + 1) - start);
            var rowTop = Top(GutterLayout.LineAt(length, Top, editorScroller.VerticalOffset + EditorBox.Padding.Top + 1));
            if (Top(0) >= rowTop - 0.5) return start;
            return start + GutterLayout.LineAt(length, Top, rowTop - 0.5) + 1;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return start;
        }
    }

    private int editorTopLineHint;

    /// <summary>The logical line at the top edge of the editor viewport.</summary>
    private int EditorTopLine()
    {
        if (ViewModel.CurrentNote is not { } tab || editorScroller is null) return 0;
        try
        {
            return editorTopLineHint = GutterLayout.LineAt(tab.Metrics.Lines.LineCount, EditorLineTop,
                editorScroller.VerticalOffset + EditorBox.Padding.Top + 1, editorTopLineHint);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return tab.Metrics.Lines.LineOfOffset(GetSelection().Start);
        }
    }

    private void SyncEditorToPreview()
    {
        var tab = ViewModel.CurrentNote;
        if (tab is null || editorScroller is null || PreviewHost.Content is not Panel panel)
        {
            return;
        }

        // Blocks are stacked top to bottom: search for the last one starting at or above the top edge.
        var blocks = panel.Children.OfType<FrameworkElement>().Where(child => child.Visibility == Visibility.Visible).ToList();
        var low = 0;
        var high = blocks.Count - 1;
        var found = -1;
        while (low <= high)
        {
            var middle = low + (high - low) / 2;
            if (TopOf(blocks[middle]) is { } y && y <= 8)
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }
        while (found >= 0 && blocks[found].Tag is not int) found--;
        var top = found >= 0 ? blocks[found] : null;

        // Lists, quotes and tables are one top-level element; refine to the nested block at the top edge.
        while (top is not null && TaggedDescendants(top)
                   .Select(child => (Element: child, Y: TopOf(child)))
                   .Where(item => item.Y is <= 8)
                   .OrderByDescending(item => item.Y)
                   .Select(item => item.Element)
                   .FirstOrDefault() is { } deeper)
        {
            top = deeper;
        }

        if (top?.Tag is not int line)
        {
            return;
        }

        try
        {
            var offset = tab.Parsed?.Lines.OffsetOfLine(line) ?? 0;
            var editorLine = tab.Metrics.Lines.LineOfOffset(Math.Clamp(offset, 0, tab.Text.Length));
            var target = Math.Clamp(EditorLineTop(editorLine) - EditorBox.Padding.Top, 0, editorScroller.ScrollableHeight);
            ScrollPaneTo(ScrollPane.Editor, editorScroller, target);
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Editor", "Sincronizzazione inversa non riuscita", ex);
        }
    }

    private void SyncPreviewToEditor()
    {
        var tab = ViewModel.CurrentNote;
        if (tab?.Preview is null || tab.ViewMode == MarkdownMkII.Core.Models.EditorViewMode.Editor || PreviewScroller.Visibility != Visibility.Visible || PreviewHost.Content is not Panel panel)
        {
            return;
        }

        var line = EditorTopLine();
        var sourceLine = ScrollMapper.MapEditorLineToSourceLine(tab.Preview.Blocks, line);
        FrameworkElement? target = null;
        var best = int.MinValue;
        foreach (var child in panel.Children.OfType<FrameworkElement>())
        {
            if (child.Tag is int source && source <= sourceLine && source >= best)
            {
                best = source;
                target = child;
            }
        }

        while (target is not null && TaggedDescendants(target)
                   .Where(child => child.Tag is int source && source <= sourceLine && source >= best)
                   .OrderByDescending(child => (int)child.Tag)
                   .FirstOrDefault() is { } deeper)
        {
            best = (int)deeper.Tag;
            target = deeper;
        }

        if (target is null || PreviewScroller.Content is not UIElement content)
        {
            return;
        }

        try
        {
            var point = target.TransformToVisual(content).TransformPoint(new Point(0, 0));
            ScrollPaneTo(ScrollPane.Preview, PreviewScroller, Math.Clamp(point.Y, 0, PreviewScroller.ScrollableHeight));
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Editor", "Sincronizzazione scorrimento non riuscita", ex);
        }
    }

    /// <summary>Scrolls a pane to follow the other one; its own ViewChanged events are then echoes.</summary>
    private void ScrollPaneTo(ScrollPane pane, ScrollViewer scroller, double offset)
    {
        if (Math.Abs(scroller.VerticalOffset - offset) < 0.5) return;
        scrollSync.Driving(pane);
        if (!scroller.ChangeView(null, offset, null, true)) scrollSync.Settled(pane);
    }

    private double currentLineTop = double.NaN, currentLineHeight = double.NaN;

    private void UpdateCurrentLineHighlight(bool caretMoved = false)
    {
        if (ViewModel.CurrentNote is not { } tab)
        {
            CurrentLineHighlight.Visibility = Visibility.Collapsed;
            return;
        }

        var showHighlight = SettingsService.Instance.Editor.HighlightCurrentLine;
        var typewriter = SettingsService.Instance.Editor.TypewriterMode;
        if (!showHighlight && !typewriter || editorScroller is null)
        {
            CurrentLineHighlight.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            var map = tab.Metrics.Lines;
            var line = map.LineOfOffset(GetSelection().Start);
            var offset = map.OffsetOfLine(line);
            EditorBox.Document.GetRange(offset, offset).GetRect(PointOptions.Transform, out var rect, out _);
            var top = EditorBox.Padding.Top + rect.Y - editorScroller.VerticalOffset;
            var height = rect.Height > 1 ? rect.Height : EditorBox.FontSize * 1.35;
            if (height != currentLineHeight) CurrentLineHighlight.Height = currentLineHeight = height;
            if (top != currentLineTop) CurrentLineOffset.Y = currentLineTop = top;
            // A render transform is not clipped by the grid: show the band only where it fits.
            var visible = showHighlight && top >= -0.5 && top + height <= EditorBox.ActualHeight + 0.5;
            CurrentLineHighlight.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (typewriter && caretMoved && editorScroller.ViewportHeight > 0)
            {
                // Center the caret's own row: the first row of a long wrapped line can be screens above it.
                var selection = EditorBox.Document.Selection;
                var caret = selection.Options.HasFlag(SelectionOptions.StartActive) ? selection.StartPosition : selection.EndPosition;
                EditorBox.Document.GetRange(caret, caret).GetRect(PointOptions.Transform, out var caretRect, out _);
                var delta = EditorBox.Padding.Top + caretRect.Y - editorScroller.VerticalOffset - editorScroller.ViewportHeight * 0.42;
                if (Math.Abs(delta) > 8)
                {
                    anchorHeld = false;
                    editorScroller.ChangeView(null, Math.Clamp(editorScroller.VerticalOffset + delta, 0, editorScroller.ScrollableHeight), null, true);
                }
            }
        }
        catch
        {
            CurrentLineHighlight.Visibility = Visibility.Collapsed;
        }
    }

    private void OnGoToLineAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        _ = ViewModel.GoToLineCommand.ExecuteAsync(null);
        args.Handled = true;
    }

    /// <summary>The nearest descendants that carry a source line, without descending past them.</summary>
    private static IEnumerable<FrameworkElement> TaggedDescendants(DependencyObject root)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement { Tag: int } tagged)
            {
                yield return tagged;
                continue;
            }

            foreach (var nested in TaggedDescendants(child))
                yield return nested;
        }
    }

    private double? TopOf(FrameworkElement element)
    {
        try { return element.TransformToVisual(PreviewScroller).TransformPoint(new Point(0, 0)).Y; }
        catch { return null; }
    }
}
