using MarkdownMkII.Services.Localization;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MarkdownMkII.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsViewModel ViewModel { get; } = new();

    public SettingsPage()
    {
        InitializeComponent();
        CategoryNavigation.SelectedItem = CategoryNavigation.MenuItems[0];
        foreach (var (tag, display) in ViewModel.Languages)
            LanguageBox.Items.Add(new ComboBoxItem { Content = display, Tag = tag });
        SelectLanguage();
        ViewModel.PropertyChanged += OnViewModelChanged;
    }

    private bool syncingLanguage;

    // The page is cached: a restored backup can change the language while it stays open.
    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SettingsViewModel.Language)) return;
        DispatcherQueue.TryEnqueue(() =>
        {
            syncingLanguage = true;
            try { SelectLanguage(); }
            finally { syncingLanguage = false; }
        });
    }

    private void SelectLanguage()
    {
        for (var i = 0; i < LanguageBox.Items.Count; i++)
        {
            if (LanguageBox.Items[i] is ComboBoxItem { Tag: string tag } && string.Equals(tag, ViewModel.Language, StringComparison.OrdinalIgnoreCase))
            {
                LanguageBox.SelectedIndex = i;
                return;
            }
        }

        if (LanguageBox.Items.Count > 0)
        {
            LanguageBox.SelectedIndex = 0;
        }
    }

    private void OnCategorySelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (SettingsSections is null || args.SelectedItem is not NavigationViewItem { Tag: string category })
            return;

        foreach (FrameworkElement section in SettingsSections.Children)
            section.Visibility = Equals(section.Tag, category) ? Visibility.Visible : Visibility.Collapsed;
        SettingsScroller.ChangeView(null, 0, null, true);
    }

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!syncingLanguage && LanguageBox.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            ViewModel.Language = tag;
        }
    }

    private async void OnBackup(object sender, RoutedEventArgs e) => await MarkdownMkII.Services.ArchiveDialogs.RunAsync(MarkdownMkII.Services.ArchiveBackup.CreateAsync);
    private async void OnRestoreBackup(object sender, RoutedEventArgs e) => await MarkdownMkII.Services.ArchiveDialogs.RunAsync(MarkdownMkII.Services.ArchiveBackup.RestoreAsync);
    private async void OnFactoryResetClick(object sender, RoutedEventArgs e) => await MarkdownMkII.Services.ArchiveDialogs.RunAsync(MarkdownMkII.Services.ArchiveReset.RunAsync);

    private async void OnResetClick(object sender, Microsoft.UI.Xaml.RoutedEventArgs e) => await MarkdownMkII.Services.ArchiveDialogs.RunAsync(ResetPreferencesAsync);

    private async Task ResetPreferencesAsync()
    {
        var dialog = new ContentDialog
        {
            Title = Strings.T("SettingsReset.Header"),
            Content = Strings.T("SettingsResetConfirm"),
            PrimaryButtonText = Strings.T("SettingsResetButton.Content"),
            CloseButtonText = Strings.T("Cancel"),
            DefaultButton = ContentDialogButton.Close,
            RequestedTheme = ActualTheme,
            XamlRoot = XamlRoot
        };
        if (await MarkdownMkII.Services.ArchiveDialogs.ShowAsync(dialog) == ContentDialogResult.Primary)
        {
            await ViewModel.ResetCommand.ExecuteAsync(null);
        }
    }
}
