using MarkdownMkII.Core.Text;
using MarkdownMkII.Preview;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace MarkdownMkII.Views;

public sealed partial class EditorPage
{
    private void OnOutlineClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not OutlineRow row || ViewModel.CurrentNote is not { } tab || CurrentHeadingLine(tab, row) is not { } line)
        {
            return;
        }

        var control = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (control)
        {
            ViewModel.ToggleFoldHeadingAt(line);
            return;
        }

        SetSelection(tab.Metrics.Lines.OffsetOfLine(line), 0);
        FocusEditor();
    }

    /// <summary>
    /// The row's heading line in the current text. The list comes from the last parse, which can predate the
    /// latest keystrokes (always so without Live preview): then the same heading is looked up in a fresh parse.
    /// </summary>
    private static int? CurrentHeadingLine(NoteEditorViewModel tab, OutlineRow row)
    {
        if (tab.Parsed?.Text == tab.Text) return row.Line;
        tab.Reparse();
        return tab.Outline.Where(node => node.Id == row.Id).MinBy(node => Math.Abs(node.SourceLine - row.Line))?.SourceLine;
    }

    private async void OnOutgoingClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not BacklinkRow row)
        {
            return;
        }

        await OpenLinkedNoteAsync(() => ViewModel.OpenTargetAsync(row.Path), row.Line);
    }

    private async void OnBacklinkClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not BacklinkRow row)
        {
            return;
        }

        await OpenLinkedNoteAsync(() => ViewModel.OpenTargetAsync(row.Path), row.Line);
    }

    private async Task OpenLinkedNoteAsync(Func<Task> open, int line)
    {
        try
        {
            var before = ViewModel.CurrentNote;
            await open();
            // Move the caret only when another note was actually opened.
            if (!ReferenceEquals(before, ViewModel.CurrentNote) && ViewModel.CurrentNote is not null)
                ViewModel.GoToSourceLine(Math.Max(0, line - 1));
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Editor", "Linked note could not be opened", ex);
        }
    }

    private async void OnGraphClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is not BacklinkRow row)
        {
            return;
        }

        await SafeTask.RunAsync("Editor", () => ViewModel.OpenTargetAsync(row.Path));
    }

    private void BindOutline()
    {
        var tab = ViewModel.CurrentNote;
        if (tab is null)
        {
            OutlineList.ItemsSource = null;
            HeadingRailCanvas?.Children.Clear();
            MinimapCanvas?.Children.Clear();
            return;
        }

        HeadingFold.Prune(tab.FoldedHeadings, tab.Outline, tab.Text);
        var visible = HeadingFold.Visible(tab.Outline, tab.FoldedHeadings);
        var filter = OutlineFilterBox?.Text?.Trim() ?? string.Empty;
        if (filter.Length > 0)
        {
            visible = visible
                .Where(node => node.Title.Contains(filter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        OutlineList.ItemsSource = visible
            .Select(node => new OutlineRow(
                node.Level,
                node.Title,
                node.Id,
                node.SourceLine,
                tab.FoldedHeadings.Contains(node.SourceLine),
                HeadingFold.HasBody(node)))
            .ToList();
        RebuildHeadingRail();
        ScheduleMinimap();
    }

    private void RebuildHeadingRail()
    {
        if (HeadingRailCanvas is null || isRebuildingChrome)
        {
            return;
        }

        isRebuildingChrome = true;
        try
        {
            HeadingRailCanvas.Children.Clear();
            currentHeadingLine = -1;
            var tab = ViewModel.CurrentNote;
            if (tab is null || HeadingRailCanvas.ActualHeight <= 1)
            {
                return;
            }

            var map = tab.Metrics.Lines;
            var current = map.LineOfOffset(Math.Clamp(GetSelection().Start, 0, tab.Text.Length));
            var marks = HeadingRail.Plan(tab.Outline, map.LineCount, HeadingRailCanvas.ActualHeight, current);
            foreach (var mark in marks)
            {
                var bar = new Border
                {
                    Width = mark.Level <= 1 ? 10 : 6,
                    Height = Math.Max(3, mark.Height),
                    Style = HeadingRailMarkStyle(mark.Current),
                    Tag = mark.Line
                };
                ToolTipService.SetToolTip(bar, mark.Title);
                Canvas.SetTop(bar, mark.Top);
                Canvas.SetLeft(bar, mark.Level <= 1 ? 2 : 6);
                HeadingRailCanvas.Children.Add(bar);
            }
        }
        finally
        {
            isRebuildingChrome = false;
        }
    }

    private Style HeadingRailMarkStyle(bool current) => (Style)Resources[current ? "HeadingRailCurrentMarkStyle" : "HeadingRailMarkStyle"];

    private void OnHeadingRailSizeChanged(object sender, SizeChangedEventArgs e) => RebuildHeadingRail();

    private void OnOutlineFilterChanged(object sender, TextChangedEventArgs e) => BindOutline();

    private void OnHeadingRailPressed(object sender, PointerRoutedEventArgs e)
    {
        if (ViewModel.CurrentNote is null)
        {
            return;
        }

        if (e.OriginalSource is FrameworkElement { Tag: int line })
        {
            ViewModel.GoToSourceLine(line);
            return;
        }

        var height = HeadingRailCanvas.ActualHeight;
        if (height <= 0)
        {
            return;
        }

        var y = e.GetCurrentPoint(HeadingRailCanvas).Position.Y;
        var count = Math.Max(1, new LineMap(ViewModel.CurrentNote.Text).LineCount);
        var mapped = (int)Math.Clamp(y / height * count, 0, count - 1);
        ViewModel.GoToSourceLine(mapped);
    }

    // Raised by a right click, a long press, Shift+F10 and the Menu key alike.
    private void OnOutlineContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement source)
        {
            return;
        }

        OutlineRow? row = null;
        if (OutlineList.SelectedItem is OutlineRow selected)
        {
            row = selected;
        }

        var current = e.OriginalSource as DependencyObject;
        while (current is not null)
        {
            if (current is ListViewItem { Content: OutlineRow found })
            {
                row = found;
                break;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        if (row is null || ViewModel.CurrentNote is not { } tab || CurrentHeadingLine(tab, row) is not { } line)
        {
            return;
        }

        e.Handled = true;
        void AtHeading(Action action)
        {
            if (!ReferenceEquals(tab, ViewModel.CurrentNote)) return;
            SetSelection(tab.Metrics.Lines.OffsetOfLine(line), 0);
            action();
        }

        var flyout = new MenuFlyout();
        var fold = new MenuFlyoutItem { Text = Strings.T("CmdFoldHeading.Label") };
        fold.Click += (_, _) => ViewModel.ToggleFoldHeadingAt(line);
        flyout.Items.Add(fold);
        var up = new MenuFlyoutItem { Text = Strings.T("CmdMoveHeadingUp.Label") };
        up.Click += (_, _) => AtHeading(ViewModel.MoveHeadingUp);
        flyout.Items.Add(up);
        var down = new MenuFlyoutItem { Text = Strings.T("CmdMoveHeadingDown.Label") };
        down.Click += (_, _) => AtHeading(ViewModel.MoveHeadingDown);
        flyout.Items.Add(down);
        var copy = new MenuFlyoutItem { Text = Strings.T("CmdCopyHeading.Label") };
        copy.Click += (_, _) => AtHeading(ViewModel.CopyHeadingLink);
        flyout.Items.Add(copy);
        // A keyboard request has no pointer position: the menu opens at the row.
        if (e.TryGetPosition(source, out var point)) flyout.ShowAt(source, point);
        else flyout.ShowAt(source);
    }

    // Link target -> the one note it resolves to, or null; emptied whenever another note changes and on lock.
    private readonly Dictionary<string, (string Id, string Title)?> resolvedLinks = new(StringComparer.Ordinal);

    private async Task<(string Id, string Title)?> ResolveLinkAsync(string target)
    {
        if (resolvedLinks.TryGetValue(target, out var known)) return known;
        var matches = await NoteArchive.Database.ResolveAsync(target);
        (string Id, string Title)? note = matches.Count == 1 ? (matches[0].Id, matches[0].Title) : null;
        resolvedLinks[target] = note;
        return note;
    }

    // The panels live in the outline column: they are refreshed only while it is shown.
    private void RefreshLinkPanels()
    {
        if (OutlinePanel.Visibility == Visibility.Visible)
        {
            _ = SafeTask.RunAsync("Editor", RefreshBacklinksAsync);
            _ = SafeTask.RunAsync("Editor", RefreshOutgoingAsync);
            _ = SafeTask.RunAsync("Editor", RefreshGraphAsync);
            return;
        }

        graphRefreshVersion++; outgoingRefreshVersion++; backlinksRefreshVersion++;
        BacklinksList.ItemsSource = null; OutgoingList.ItemsSource = null;
        GraphList.ItemsSource = null; GraphHost.Content = null;
    }

    private async Task RefreshGraphAsync()
    {
        var version = ++graphRefreshVersion;
        var tab = ViewModel.CurrentNote;
        if (tab?.NoteId is not { } id) { GraphHost.Content = null; GraphList.ItemsSource = null; return; }
        var incoming = await NoteArchive.Database.BacklinksAsync(id, tab.Title);
        if (version != graphRefreshVersion) return;
        var nodes = new Dictionary<string,string> { [id] = tab.Title };
        var edges = new List<(string,string)>();
        foreach (var link in incoming.Take(30)) { nodes[link.Id] = link.Title; edges.Add((link.Id,id)); }
        foreach (var link in MarkdownMkII.Storage.NoteDatabase.ExtractLinks(tab.Text).Take(30))
        {
            var target = await ResolveLinkAsync(link.Target);
            if (version != graphRefreshVersion) return;
            if (target is not { } note) continue;
            nodes[note.Id] = note.Title; edges.Add((id,note.Id));
        }
        if (!ReferenceEquals(tab,ViewModel.CurrentNote)) return;
        GraphList.ItemsSource = nodes.Select(n => new BacklinkRow(n.Key,1,n.Value)).ToArray();
        GraphHost.Content = NoteGraphView.Render(nodes,edges,target => _ = SafeTask.RunAsync("Editor", () => ViewModel.OpenNoteAsync(target)));
    }
    private void OnLibraryChanged(object? sender, ArchiveChangedEventArgs e)
    {
        if (!IsLoaded || NoteSecurity.Blocking || ViewModel.CurrentNote is null) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!IsLoaded || NoteSecurity.Blocking || ViewModel.CurrentNote is not { } tab) return;
            // Saving the open note changes neither other notes' links to it nor where its own links lead.
            var ownSave = e.Kind == ArchiveChangeKind.Content && e.Ids.Count == 1 && e.Ids[0] == tab.NoteId;
            if (!ownSave) resolvedLinks.Clear();
            if (!ownSave && BacklinksList.ActualHeight > 0 && BacklinksList.Visibility == Visibility.Visible) _ = SafeTask.RunAsync("Editor", RefreshBacklinksAsync);
            if (OutgoingList.ActualHeight > 0 && OutgoingList.Visibility == Visibility.Visible) _ = SafeTask.RunAsync("Editor", RefreshOutgoingAsync);
            if (GraphHost.ActualHeight > 0 && GraphHost.Visibility == Visibility.Visible) _ = SafeTask.RunAsync("Editor", RefreshGraphAsync);
        });
    }
    private async Task RefreshOutgoingAsync()
    {
        var version = ++outgoingRefreshVersion;
        var tab = ViewModel.CurrentNote;
        if (tab is null) { OutgoingList.ItemsSource = null; return; }
        var rows = new List<BacklinkRow>();
        foreach (var link in MarkdownMkII.Storage.NoteDatabase.ExtractLinks(tab.Text).Take(100))
        {
            var target = await ResolveLinkAsync(link.Target);
            // A newer refresh has started: stop querying for this one.
            if (version != outgoingRefreshVersion) return;
            if (target is { } note) rows.Add(new(note.Id,1,note.Title));
        }
        if (ReferenceEquals(tab,ViewModel.CurrentNote)) OutgoingList.ItemsSource = rows;
    }
    private async Task RefreshBacklinksAsync()
    {
        var version = ++backlinksRefreshVersion;
        var tab = ViewModel.CurrentNote;
        if (tab?.NoteId is not { } id) { BacklinksList.ItemsSource = null; return; }
        var hits = await NoteArchive.Database.BacklinksAsync(id,tab.Title);
        if (version == backlinksRefreshVersion && ReferenceEquals(tab,ViewModel.CurrentNote))
            BacklinksList.ItemsSource = hits.Select(h => new BacklinkRow(h.Id,h.Line+1,h.Title)).ToArray();
    }

    private sealed record OutlineRow(int Level, string Title, string Id, int Line, bool Folded, bool HasBody)
    {
        public string Display
        {
            get
            {
                var indent = new string(' ', (Level - 1) * 2);
                var marker = HasBody ? (Folded ? "▸ " : "▾ ") : "  ";
                return indent + marker + Title;
            }
        }

        public override string ToString() => Display;
    }

    private sealed record BacklinkRow(string Path, int Line, string Display)
    {
        public override string ToString() => Display;
    }
}
