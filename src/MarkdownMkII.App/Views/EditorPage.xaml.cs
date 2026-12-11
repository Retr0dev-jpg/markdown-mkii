using MarkdownMkII.Core.Models;
using MarkdownMkII.Editor;
using MarkdownMkII.Preview;
using MarkdownMkII.Services;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Printing;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Printing;
using Windows.System;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

namespace MarkdownMkII.Views;

public sealed partial class EditorPage : Page, IEditorHost
{
    private readonly MarkdownHighlighter highlighter = new();
    private readonly PreviewRenderer previewRenderer = new();
    private readonly DispatcherQueueTimer parseTimer;
    private readonly DispatcherQueueTimer highlightTimer;
    private readonly DispatcherQueueTimer chromeHideTimer;
    private string? minimapText;
    private DispatcherQueueTimer? minimapTimer;
    private DispatcherQueueTimer? findTimer;
    private (double Zoom, bool RemoteImages, bool LivePreview) renderedPreviewSettings;
    private Microsoft.UI.Xaml.Media.FontFamily? minimapFont;
    private double minimapHeight;
    private double minimapWidth;
    private double miniatureExtent;
    private bool draggingMinimap;
    private bool isApplyingText;
    private bool composing;
    private PrintDocument? printDocument;
    private PrintManager? printManager;
    private NoteEditorViewModel? boundTab;
    private bool printWired;
    private ScrollViewer? editorScroller;
    private IReadOnlyList<UIElement> printPages = [];
    private bool isRefreshingPreview;
    private bool isRebuildingChrome;
    private bool isSplitting;
    private MarkdownMkII.Core.Editor.Splitter splitKind;
    private double lastSplitX;
    private double splitStartX;
    private double splitStartWidth;
    private Grid? splitGrid;
    private bool splitUsesRows;
    private bool immersive;
    private bool pointerOverChrome;
    private bool commandBarOpen;
    private bool chromeVisible = true;
    private DataTransferManager? shareManager;
    private bool shareWired;
    private int findRangeStart;
    private int findRangeLength = -1;
    private int graphRefreshVersion;
    private int outgoingRefreshVersion;
    private int backlinksRefreshVersion;
    // Kept on the page: these settings raise their change events only while an instance is alive.
    private Windows.UI.ViewManagement.AccessibilitySettings? accessibilitySettings;
    private Windows.UI.ViewManagement.UISettings? uiSettings;
    private bool watchingDisplay;

    public EditorViewModel ViewModel { get; }

    public EditorPage()
    {
        InitializeComponent();
        ViewModel = App.MainWindow is MainWindow window ? window.Editor : new EditorViewModel();
        ViewModel.AttachHost(this);

        parseTimer = DispatcherQueue.CreateTimer();
        parseTimer.IsRepeating = false;
        parseTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(50, SettingsService.Instance.Preview.LivePreviewDelayMs));
        parseTimer.Tick += (_, _) => RefreshPreview();

        highlightTimer = DispatcherQueue.CreateTimer();
        highlightTimer.IsRepeating = false;
        highlightTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(50, SettingsService.Instance.Editor.HighlightDebounceMs));
        highlightTimer.Tick += (_, _) => ApplyHighlight();


        chromeHideTimer = DispatcherQueue.CreateTimer();
        chromeHideTimer.IsRepeating = false;
        chromeHideTimer.Interval = TimeSpan.FromSeconds(3);
        chromeHideTimer.Tick += (_, _) =>
        {
            if (immersive && !pointerOverChrome && !commandBarOpen)
            {
                SetEditorChromeVisible(false);
            }
        };

        EditorBox.SizeChanged += (_, _) => RebuildLineNumbers();
        EditorBox.LayoutUpdated += OnEditorLayoutUpdated;
        WirePreviewInput();
        EditorBox.TextCompositionStarted += (_, _) => composing = true;
        EditorBox.TextCompositionEnded += (_, _) =>
        {
            composing = false;
            OnEditorTextChanged(EditorBox, new RoutedEventArgs());
        };
        InitializeEditorMenus();
        InitializeStatusActions();

        ApplyEditorSettings();
        renderedPreviewSettings = PreviewSettings();
        // Code colors, formulas, diagrams and preview brushes are fixed when drawn.
        EditorBox.ActualThemeChanged += (_, _) => { ApplyHighlight(); minimapText = null; RebuildMinimap(); RefreshPreview(force: true); };
        FindBox.TextChanged += (_, _) => OnFindQueryChanged();
        MatchCaseBox.Click += (_, _) => UpdateFindCount();
        WholeWordBox.Click += (_, _) => UpdateFindCount();
        RegexBox.Click += (_, _) => UpdateFindCount();
        Loaded += OnSubscriptionsLoaded;
        Unloaded += OnSubscriptionsUnloaded;
        Loaded += OnPageLoaded;
    }

    private void OnSubscriptionsLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        SettingsService.Instance.Changed -= OnSettingsChanged;
        SettingsService.Instance.Changed += OnSettingsChanged;
        NoteArchive.Changed -= OnLibraryChanged; NoteArchive.Changed += OnLibraryChanged;
        NoteSecurity.Clearing -= OnSecurityClearing; NoteSecurity.Clearing += OnSecurityClearing;
        NoteSecurity.Changed -= OnSecurityChanged; NoteSecurity.Changed += OnSecurityChanged;
        WatchDisplaySettings(true);
        ViewModel.AttachHost(this); WireEditorScroller();
        if (ShowSurfaceIfAllowed()) LoadCurrentNote();
    }
    private void OnSubscriptionsUnloaded(object sender, RoutedEventArgs e)
    {
        SyncPendingEditorText();
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        SettingsService.Instance.Changed -= OnSettingsChanged;
        NoteArchive.Changed -= OnLibraryChanged;
        NoteSecurity.Clearing -= OnSecurityClearing; NoteSecurity.Changed -= OnSecurityChanged;
        WatchDisplaySettings(false);
        if (boundTab is not null) boundTab.PropertyChanged -= OnTabPropertyChanged;
        boundTab = null;
        if (editorScroller is not null) editorScroller.ViewChanged -= OnEditorScrollChanged;
        editorScroller = null;
        parseTimer.Stop(); highlightTimer.Stop(); chromeHideTimer.Stop(); ClearSelectionWork();
        graphRefreshVersion++; outgoingRefreshVersion++; backlinksRefreshVersion++;
        UnwireInterop();
        composing = false;
        // A lock no longer reaches an unloaded page: it keeps none of the note, and the view model lets it go.
        ClearEditorSurface();
        ViewModel.DetachHost(this);
    }

    /// <summary>Text still only in the control (an IME composition) reaches the model before the story is erased.</summary>
    private void SyncPendingEditorText()
    {
        if (boundTab is null || !ReferenceEquals(boundTab, ViewModel.CurrentNote) || NoteSecurity.Blocking) return;
        try
        {
            EditorBox.Document.GetText(TextGetOptions.None, out var raw);
            var text = ReadEditorText(raw);
            if (text == boundTab.Text) return;
            var (start, length) = GetSelection();
            boundTab.SetTextFromEditor(text, start, length);
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Editor", "Editor text could not be read before unloading", ex);
        }
    }

    private void ClearEditorSurface()
    {
        isApplyingText = true;
        try
        {
            // RichEdit rejects programmatic writes while IsReadOnly is true.
            EditorBox.IsReadOnly = false;
            EditorBox.Document.SetText(TextSetOptions.None, string.Empty);
        }
        finally { isApplyingText = false; }
        PreviewHost.Content = null;
        previewShownFor = null;
        GraphHost.Content = null;
        OutlineList.ItemsSource = null; BacklinksList.ItemsSource = null;
        OutgoingList.ItemsSource = null; GraphList.ItemsSource = null;
        TagsLine.Text = string.Empty; FindBox.Text = string.Empty; ReplaceBox.Text = string.Empty; FindCount.Text = string.Empty;
        MinimapCanvas.Children.Clear(); HeadingRailCanvas.Children.Clear(); LineNumbers.Children.Clear();
        minimapText = null; printPages = []; shareNoteId = null; printNoteId = null;
        ClearStatus();
    }
    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (e.PropertyName == nameof(EditorViewModel.SaveStatus)) UpdateStatus();
        // A note reopened after a protection change is the first sign the change ended: no security event follows it.
        if (e.PropertyName == nameof(EditorViewModel.CurrentNote) && ShowSurfaceIfAllowed()) LoadCurrentNote();
    }

    private void OnPageLoaded(object sender, RoutedEventArgs e)
    {
        // Loaded can fire again when the page is reattached; wire and initialize it once.
        Loaded -= OnPageLoaded;
        EditorSplitter.PointerEntered += (_, _) =>
            ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
        EditorSplitter.PointerExited += (_, _) => ProtectedCursor = null;
        PreviewSplitter.PointerEntered += (_, _) =>
            ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);
        PreviewSplitter.PointerExited += (_, _) => ProtectedCursor = null;
        EditorCommands.PointerEntered += OnChromePointerEntered;
        EditorCommands.PointerExited += OnChromePointerExited;
        StatusBar.PointerEntered += OnChromePointerEntered;
        StatusBar.PointerExited += OnChromePointerExited;

    }

    private void OnChromePointerEntered(object sender, PointerRoutedEventArgs e)
    {
        pointerOverChrome = true;
        chromeHideTimer.Stop();
        SetEditorChromeVisible(true);
    }

    private void OnChromePointerExited(object sender, PointerRoutedEventArgs e)
    {
        pointerOverChrome = false;
        if (immersive)
        {
            chromeHideTimer.Stop();
            chromeHideTimer.Start();
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ApplyEditorSettings();
    }

    public (int Start, int Length) GetSelection()
    {
        var start = EditorBox.Document.Selection.StartPosition;
        var end = EditorBox.Document.Selection.EndPosition;
        if (end < start)
        {
            (start, end) = (end, start);
        }

        return (start, end - start);
    }

    public void SetSelection(int start, int length)
    {
        // A programmatic jump wins over a rewrap anchor, which would scroll back to the old top line.
        anchorHeld = false;
        EditorBox.Document.Selection.SetRange(start, start + length);
        try
        {
            EditorBox.Document.Selection.ScrollIntoView(PointOptions.Start);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            // A collapsed or detached editor has no layout to scroll; the selection is set all the same.
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Editor", "Selection could not be scrolled into view", ex);
        }
    }

    public void FocusEditor() => EditorBox.Focus(FocusState.Programmatic);

    public void NavigateToEditor()
    {
        if (App.MainWindow is MainWindow window)
        {
            window.NavigateToEditor();
        }
    }

    public void SetImmersive(bool value)
    {
        immersive = value;
        if (App.MainWindow is MainWindow window)
        {
            window.SetImmersive(value);
        }

        // Matches the workspace's corners (32, square in full screen), so its background never shows behind the minimap.
        MinimapPanel.CornerRadius = value ? new CornerRadius(0) : new CornerRadius(0, 30, 30, 0);
        chromeHideTimer.Stop();
        SetEditorChromeVisible(true);
        if (value)
        {
            chromeHideTimer.Start();
        }
    }

    private void SetEditorChromeVisible(bool visible)
    {
        if (chromeVisible == visible)
        {
            return;
        }

        chromeVisible = visible;
        FadeTo(FloatingToolbar, visible ? 1 : 0);
        FadeTo(StatusBar, visible ? 1 : 0);
    }

    private void FadeTo(UIElement element, double opacity)
    {
        element.IsHitTestVisible = opacity > 0;
        if (opacity > 0)
        {
            element.Visibility = Visibility.Visible;
        }

        var animation = new DoubleAnimation
        {
            To = opacity,
            Duration = TimeSpan.FromMilliseconds(180)
        };
        Storyboard.SetTarget(animation, element);
        Storyboard.SetTargetProperty(animation, "Opacity");
        var storyboard = new Storyboard();
        storyboard.Children.Add(animation);
        storyboard.Completed += (_, _) =>
        {
            // A fade-in may have started meanwhile: collapse only while the chrome is still meant to be hidden.
            if (opacity <= 0 && !chromeVisible)
            {
                element.Visibility = Visibility.Collapsed;
            }
        };
        storyboard.Begin();
    }

    private void OnRootPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!immersive)
        {
            return;
        }

        SetEditorChromeVisible(true);
        chromeHideTimer.Stop();
        chromeHideTimer.Start();
    }

    public void ToggleImmersive() => SetImmersive(!immersive);

    public void ShowReplace() { ShowFind(); ReplaceBox.Focus(FocusState.Programmatic); }
    public void RefreshPreviewNow() => RefreshPreview(force: true);
    public void ToggleInspector()
        => _ = SafeTask.RunAsync("Editor", () => SettingsService.Instance.UpdateAsync(SettingsArea.Editor, s => s.Editor.ShowOutline = !s.Editor.ShowOutline));

    public void ShowFind()
    {
        FindBar.Visibility = Visibility.Visible;
        if (ViewModel.CurrentNote is not null)
        {
            ViewModel.CurrentNote.FindBarOpen = true;
        }

        FindBox.Focus(FocusState.Programmatic);
        UpdateFindCount();
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Includes(SettingsArea.Commands)) DispatcherQueue.TryEnqueue(RefreshCommandTooltips);
        if (e.Includes(SettingsArea.Editor) || e.Includes(SettingsArea.Preview))
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                ApplyEditorSettings();
                if (PreviewSettings() == renderedPreviewSettings) return;
                renderedPreviewSettings = PreviewSettings();
                RefreshPreview(force: true);
            });
        }
    }

    /// <summary>The highlighter and the preview read the contrast theme, and the preview the text size, each time they draw.</summary>
    private void WatchDisplaySettings(bool watch)
    {
        if (watch == watchingDisplay) return;
        watchingDisplay = watch;
        try
        {
            accessibilitySettings ??= new Windows.UI.ViewManagement.AccessibilitySettings();
            uiSettings ??= new Windows.UI.ViewManagement.UISettings();
            if (watch)
            {
                accessibilitySettings.HighContrastChanged += OnHighContrastChanged;
                uiSettings.TextScaleFactorChanged += OnTextScaleFactorChanged;
            }
            else
            {
                accessibilitySettings.HighContrastChanged -= OnHighContrastChanged;
                uiSettings.TextScaleFactorChanged -= OnTextScaleFactorChanged;
            }
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Editor", "Display settings could not be watched", ex);
        }
    }

    // Both events arrive off the UI thread.
    private void OnHighContrastChanged(Windows.UI.ViewManagement.AccessibilitySettings sender, object args)
        => DispatcherQueue.TryEnqueue(() =>
        {
            if (!IsLoaded) return;
            ApplyHighlight();
            RefreshPreview(force: true);
        });

    private void OnTextScaleFactorChanged(Windows.UI.ViewManagement.UISettings sender, object args)
        => DispatcherQueue.TryEnqueue(() =>
        {
            if (IsLoaded) RefreshPreview(force: true);
        });
}
