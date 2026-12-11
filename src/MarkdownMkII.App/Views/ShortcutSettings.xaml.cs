using MarkdownMkII.Core.Editor;
using MarkdownMkII.Core.Models;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace MarkdownMkII.Views;
public sealed partial class ShortcutSettings : UserControl
{
    private IReadOnlyList<PaletteCommand> Commands => EditorPalette.Commands(((MainWindow)App.MainWindow!).Editor);

    public ShortcutSettings()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            SettingsService.Instance.Changed += OnSettingsChanged;
            Refresh();
        };
        Unloaded += (_, _) => SettingsService.Instance.Changed -= OnSettingsChanged;
    }

    // The settings page is cached, so a reset or a restore changes shortcuts while this list stays loaded.
    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Includes(SettingsArea.Commands)) DispatcherQueue.TryEnqueue(Refresh);
    }

    private void Refresh()
    {
        if (App.MainWindow is null || CommandsList is null)
            return;
        var query = SearchBox.Text.Trim();
        CommandsList.ItemsSource = Commands.Where(c => (c.Label + " " + c.Category + " " + c.Shortcut).Contains(query, StringComparison.CurrentCultureIgnoreCase)).OrderBy(c => c.Category).ThenBy(c => c.Label).Select(c => c with { }).ToArray();
    }

    private void OnSearch(object sender, TextChangedEventArgs e) => Refresh();
    private async void OnReset(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: PaletteCommand command })
            return;
        await ArchiveDialogs.RunAsync(async () =>
        {
            if (CommandGesture.TryParse(command.DefaultShortcut, out var gesture) && ShortcutService.Conflict(command, gesture, Commands)is { } other)
            {
                await ArchiveDialogs.MessageAsync(command.Label, Strings.Format(Strings.DefaultMap, "ShortcutConflict", other));
                return;
            }

            await ShortcutService.ResetAsync(command.Id);
            Refresh();
        });
    }

    private async void OnResetAll(object sender, RoutedEventArgs e) => await ArchiveDialogs.RunAsync(async () =>
    {
        await ShortcutService.ResetAsync();
        Refresh();
    });

    private async void OnEdit(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: PaletteCommand command })
            return;
        var input = new TextBox
        {
            IsReadOnly = true,
            PlaceholderText = Strings.T("ShortcutPressKeys"),
            MinWidth = 300
        };
        var message = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 400
        };
        var panel = new StackPanel
        {
            Spacing = 12
        };
        panel.Children.Add(input);
        panel.Children.Add(message);
        var dialog = new ContentDialog
        {
            Title = command.Label,
            Content = panel,
            PrimaryButtonText = Strings.T("Ok"),
            SecondaryButtonText = Strings.T("ShortcutRemove"),
            CloseButtonText = Strings.T("Cancel"),
            IsPrimaryButtonEnabled = false,
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme
        };
        CommandGesture? selected = null;
        // PreviewKeyDown sees keys before the text box handles them.
        input.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Escape)
                return;
            var pressed = ShortcutService.Current(args.Key);
            // Without a mouse, Tab reaches the buttons and Enter confirms a shortcut that is ready.
            if (args.Key == VirtualKey.Tab && pressed.Modifiers is GestureModifiers.None or GestureModifiers.Shift)
                return;
            if (args.Key == VirtualKey.Enter && pressed.Modifiers == GestureModifiers.None && dialog.IsPrimaryButtonEnabled)
                return;
            args.Handled = true;
            if (args.Key is VirtualKey.Control or VirtualKey.Shift or VirtualKey.Menu or VirtualKey.LeftControl or VirtualKey.RightControl or VirtualKey.LeftShift or VirtualKey.RightShift or VirtualKey.LeftMenu or VirtualKey.RightMenu)
                return;
            selected = ShortcutService.Recorded(pressed);
            input.Text = (selected ?? pressed).ToString();
            var conflict = selected is { } gesture ? ShortcutService.Conflict(command, gesture, Commands) : null;
            dialog.IsPrimaryButtonEnabled = selected is { CanAssign: true } && conflict is null;
            message.Text = pressed.Key == 0 || selected is { CanAssign: false } ? Strings.T("ShortcutReserved")
                : selected is null ? Strings.T("ShortcutUnsupported")
                : conflict is not null ? Strings.Format(Strings.DefaultMap, "ShortcutConflict", conflict)
                : Strings.T("ShortcutReady");
        };
        // Saving inside the click keeps the dialog open to explain a rejected shortcut.
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                if (selected is { } gesture) await ShortcutService.AssignAsync(command.Id, gesture.ToString());
            }
            catch (Exception ex)
            {
                DiagnosticsService.LogError("Shortcuts", "Shortcut not assigned", ex);
                args.Cancel = true;
                dialog.IsPrimaryButtonEnabled = false;
                // Validation messages are already localized; anything else gets a generic explanation.
                message.Text = ex is ArgumentException or InvalidOperationException ? ex.Message : ErrorMessages.Text(ex);
            }
            finally
            {
                deferral.Complete();
            }
        };
        dialog.Opened += (_, _) => input.Focus(FocusState.Programmatic);
        try
        {
            ShortcutService.Capturing = true;
            if (await ArchiveDialogs.ShowAsync(dialog) == ContentDialogResult.Secondary)
                await ShortcutService.AssignAsync(command.Id, null);
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Shortcuts", "Shortcut dialog failed", ex);
        }
        finally
        {
            ShortcutService.Capturing = false;
            Refresh();
        }
    }
}
