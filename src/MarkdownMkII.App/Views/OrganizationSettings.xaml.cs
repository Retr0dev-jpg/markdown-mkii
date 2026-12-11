using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.Storage;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace MarkdownMkII.Views;
public sealed partial class OrganizationSettings : UserControl
{
    private const string Stage = "Organization";
    private int generation;
    private bool Categories => KindBox.SelectedIndex == 0;

    public OrganizationSettings()
    {
        InitializeComponent();
        // A row is read by the item's ToString, and NamedLabel is a Storage record that cannot localize its count.
        LabelsList.ContainerContentChanging += (_, args) =>
        {
            if (args.Item is NamedLabel label)
                AutomationProperties.SetName(args.ItemContainer, label.Name + ", " + Strings.Format(Strings.DefaultMap, "OrganizationNoteCount", label.Count));
        };
        KindBox.Items.Add(Strings.T("ArchiveCategories"));
        KindBox.Items.Add(Strings.T("ArchiveTags"));
        KindBox.SelectedIndex = 0;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        NoteSecurity.Clearing += OnSecurityClearing;
        NoteSecurity.Changed += OnSecurityChanged;
        NoteArchive.Changed += OnArchiveChanged;
        await SafeTask.RunAsync(Stage, RefreshAsync);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        generation++;
        NoteSecurity.Clearing -= OnSecurityClearing;
        NoteSecurity.Changed -= OnSecurityChanged;
        NoteArchive.Changed -= OnArchiveChanged;
    }

    private void OnSecurityClearing(object? sender, EventArgs e) { generation++; LabelsList.ItemsSource = null; NameBox.Text = ""; }
    private async void OnSecurityChanged(object? sender, EventArgs e) => await SafeTask.RunAsync(Stage, RefreshAsync);

    // Labels also change from the note menu while this page is open.
    private void OnArchiveChanged(object? sender, ArchiveChangedEventArgs e)
    {
        if (e.LabelsChanged) DispatcherQueue.TryEnqueue(() => _ = SafeTask.RunAsync(Stage, RefreshAsync));
    }

    private async Task RefreshAsync()
    {
        if (LabelsList is null)
            return;
        var version = ++generation;
        var session = NoteArchive.Database.SessionVersion;
        var labels = await NoteArchive.Database.LabelsAsync(Categories);
        // A later refresh, for example after switching kind, wins over a slower earlier one.
        if (version == generation && session == NoteArchive.Database.SessionVersion && !NoteSecurity.Blocking) LabelsList.ItemsSource = labels;
    }

    private async void OnKindChanged(object sender, SelectionChangedEventArgs e) => await SafeTask.RunAsync(Stage, RefreshAsync);
    private async Task ChangeAsync(bool categories, Func<Task> change, string? labelId = null)
    {
        try
        {
            var ids = labelId is null ? Array.Empty<string>() : await NoteArchive.Database.LabelNoteIdsAsync(categories, labelId);
            await change();
            NoteArchive.NotifyChanged(ArchiveChangeKind.Organization, ids);
            await RefreshAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError(Stage, "Label change failed", ex);
            await ArchiveDialogs.MessageAsync(Strings.T("ArchiveActionFailed"),
                ErrorMessages.IsNameConflict(ex) ? Strings.T("OrganizationNameConflict") : ErrorMessages.Text(ex));
        }
    }

    private async void OnAdd(object sender, RoutedEventArgs e)
    {
        var categories = Categories;
        var name = NameBox.Text;
        // A tag name is stored without its leading '#'.
        if (string.IsNullOrWhiteSpace(categories ? name : name.Trim().TrimStart('#')))
            return;
        await ArchiveDialogs.RunAsync(() => ChangeAsync(categories, async () =>
        {
            if (categories)
                await NoteArchive.Database.AddCategoryAsync(name);
            else
                await NoteArchive.Database.AddTagAsync(name);
            NameBox.Text = "";
        }));
    }

    private async void OnRename(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string id })
            return;
        var categories = Categories;
        await ArchiveDialogs.RunAsync(async () =>
        {
            if ((await NoteArchive.Database.ProtectionSettingsAsync()).Configured && !await NoteSecurity.EnsureUnlockedAsync()) return;
            var label = (await NoteArchive.Database.LabelsAsync(categories)).FirstOrDefault(l => l.Id == id);
            if (label is null)
                return;
            var name = await ArchiveDialogs.PromptAsync(Strings.T("RenameTitle"), label.Name);
            if (!string.IsNullOrWhiteSpace(name))
                await ChangeAsync(categories, () => NoteArchive.Database.RenameLabelAsync(categories, id, name), id);
        });
    }

    private async void OnDelete(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string id })
            return;
        var categories = Categories;
        await ArchiveDialogs.RunAsync(async () =>
        {
            if ((await NoteArchive.Database.ProtectionSettingsAsync()).Configured && !await NoteSecurity.EnsureUnlockedAsync()) return;
            var label = (await NoteArchive.Database.LabelsAsync(categories)).FirstOrDefault(l => l.Id == id);
            if (label is null || !await ArchiveDialogs.ConfirmAsync(Strings.T("OrganizationDeleteTitle"),
                    Strings.Format(Strings.DefaultMap, "OrganizationDeleteConfirm", label.Name, label.Count), Strings.T("OrganizationDeleteTitle")))
                return;
            await ChangeAsync(categories, () => NoteArchive.Database.DeleteLabelAsync(categories, id), id);
        });
    }
}
