using MarkdownMkII.Core.Editor;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace MarkdownMkII.Views;
public sealed partial class CommandPaletteDialog : ContentDialog
{
    private readonly EditorViewModel viewModel;
    private PaletteCommand? chosen;
    private static readonly string[] Frequent = ["new", "quickOpen", "find", "bold", "italic", "wiki", "table", "history", "exportMd", "close"];
    public sealed record Group(string Name, IReadOnlyList<PaletteCommand> Items);
    public CommandPaletteDialog(EditorViewModel vm)
    {
        viewModel = vm;
        InitializeComponent();
        Title = Strings.T("ArchiveCommandSearch");
        Opened += (_, _) =>
        {
            Refresh();
            SearchBox.Focus(FocusState.Programmatic);
        };
    }

    public static async Task ShowForAsync(EditorViewModel vm)
    {
        var root = (FrameworkElement)App.MainWindow!.Content;
        var previous = FocusManager.GetFocusedElement(root.XamlRoot) as Control;
        var dialog = new CommandPaletteDialog(vm)
        {
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.ActualTheme
        };
        ((Grid)dialog.Content).Width = Math.Max(280, Math.Min(500, root.ActualWidth - 100));
        await ArchiveDialogs.ShowAsync(dialog);
        previous?.Focus(FocusState.Programmatic);
        if (dialog.chosen is { } command)
            await ShortcutService.ExecuteAsync(command);
    }

    private void Refresh()
    {
        if (ResultsList is null)
            return;
        var commands = EditorPalette.Commands(viewModel).Where(c => c.Id != "palette").ToDictionary(c => c.Id);
        var recent = SettingsService.Instance.Current.RecentCommands;
        // The ellipsis of a label that opens a prompt is not part of its name: "rename" is an exact match for "Rename…".
        var ids = CommandSearch.Find(commands.Values.Select(c => new CommandSearchEntry(c.Id, c.Label.TrimEnd('…'), c.Category, c.Keywords, (viewModel.CurrentNote is not null || c.IsGlobal) && c.Command.CanExecute(null))), SearchBox.Text, recent, Frequent);
        IEnumerable<Group> groups;
        if (string.IsNullOrWhiteSpace(SearchBox.Text))
        {
            // Ids the palette does not list ("palette" itself, or a removed command) must not take a slot.
            var last = recent.Where(commands.ContainsKey).Take(5).ToHashSet();
            groups = new[]
            {
                new Group(Strings.T("CommandRecent"), ids.Where(last.Contains).Select(id => commands[id]).ToArray()),
                new Group(Strings.T("CommandFrequent"), ids.Where(id => !last.Contains(id)).Select(id => commands[id]).ToArray())
            }.Where(g => g.Items.Count > 0);
        }
        else
            groups = [new Group(Strings.T("CommandResults"), ids.Select(id => commands[id]).ToArray())];
        ResultsList.ItemsSource = new CollectionViewSource
        {
            Source = groups.ToArray(),
            IsSourceGrouped = true,
            ItemsPath = new PropertyPath("Items")
        }.View;
        if (ResultsList.Items.Count > 0)
            ResultsList.SelectedIndex = 0;
        var hint = Strings.T(ids.Count == 0 ? "CommandNoResults" : "CommandKeyboardHint");
        if (HintText.Text == hint)
            return;
        HintText.Text = hint;
        // A polite live region is announced only when the app raises this event; once per change, not per keystroke.
        FrameworkElementAutomationPeer.CreatePeerForElement(HintText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void OnSearch(object sender, TextChangedEventArgs e) => Refresh();
    private void OnCommandClick(object sender, ItemClickEventArgs e)
    {
        chosen = e.ClickedItem as PaletteCommand;
        Hide();
    }

    private void OnSearchKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && ResultsList.SelectedItem is PaletteCommand command)
        {
            chosen = command;
            e.Handled = true;
            Hide();
        }
        else if (e.Key is VirtualKey.Down or VirtualKey.Up && ResultsList.Items.Count > 0)
        {
            ResultsList.SelectedIndex = Math.Clamp(ResultsList.SelectedIndex + (e.Key == VirtualKey.Down ? 1 : -1), 0, ResultsList.Items.Count - 1);
            ResultsList.ScrollIntoView(ResultsList.SelectedItem);
            // Focus stays in the search box, so a screen reader hears the new selection only through a notification.
            if (ResultsList.SelectedItem is PaletteCommand selected)
                FrameworkElementAutomationPeer.FromElement(SearchBox)?.RaiseNotificationEvent(
                    AutomationNotificationKind.Other, AutomationNotificationProcessing.MostRecent, selected.ToString(), "PaletteSelection");
            e.Handled = true;
        }
    }
}
