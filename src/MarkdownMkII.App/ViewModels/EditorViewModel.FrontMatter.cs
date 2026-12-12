using CommunityToolkit.Mvvm.Input;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;

namespace MarkdownMkII.ViewModels;

public partial class EditorViewModel
{
    [RelayCommand(CanExecute = nameof(HasNote))]
    public void EnsureNoteId()
        => ApplyEdit((text, _, _) =>
        {
            var next = FrontMatter.EnsureId(text);
            return new EditResult(next, 0, 0);
        });

    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public Task EnsureNoteTitleAsync() => RenameAsync();

    [RelayCommand(CanExecute = nameof(HasNote))]
    public Task EnsureAliasAsync()
        => PromptFrontMatterAsync(Strings.T("YamlAliasTitle"), CurrentNote?.Title ?? string.Empty, FrontMatter.EnsureAlias);

    [RelayCommand(CanExecute = nameof(HasArchiveNote))]
    public Task EnsureTagsAsync()
        => CurrentNote?.NoteId is { } id ? Services.ArchiveDialogs.TagsAsync(id) : Task.CompletedTask;

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void EnsureDescription()
        => ApplyEdit((text, _, _) => new EditResult(FrontMatter.EnsureDescription(text), 0, 0));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void EnsureDate()
    {
        var stem = CurrentNote?.Title;
        ApplyEdit((text, _, _) => new EditResult(FrontMatter.EnsureDate(text, DateTime.Now, stem), 0, 0));
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public Task EnsureStatusAsync()
        => PromptFrontMatterAsync(Strings.T("YamlStatusTitle"), "draft", FrontMatter.EnsureStatus);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public Task EnsureAuthorAsync()
        => PromptFrontMatterAsync(Strings.T("YamlAuthorTitle"), Environment.UserName, FrontMatter.EnsureAuthor);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public Task EnsureCssclassAsync()
        => PromptFrontMatterAsync(Strings.T("YamlCssclassTitle"), string.Empty, FrontMatter.EnsureCssclass);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public Task EnsureLangAsync()
        => PromptFrontMatterAsync(Strings.T("YamlLangTitle"), "it", FrontMatter.EnsureLang);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public Task EnsureTypeAsync()
        => PromptFrontMatterAsync(Strings.T("YamlTypeTitle"), "note", FrontMatter.EnsureType);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void StripEmptyYamlKeys()
        => ApplyEdit((text, _, _) => new EditResult(FrontMatter.StripEmptyKeys(text), 0, 0));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void SortYamlKeys()
        => ApplyEdit((text, _, _) => new EditResult(FrontMatter.SortKeys(text), 0, 0));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public async Task StripYamlKeyAsync()
    {
        var tab = CurrentNote;
        if (tab is null || host is null)
        {
            return;
        }

        var key = await host.PromptAsync(Strings.T("CmdStripYamlKey.Label"), string.Empty);
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        ApplyEdit(tab, (text, _, _) => new EditResult(FrontMatter.RemoveKey(text, key.Trim()), 0, 0));
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public async Task RenameYamlKeyAsync()
    {
        var tab = CurrentNote;
        if (tab is null || host is null)
        {
            return;
        }

        var raw = await host.PromptAsync(Strings.T("CmdRenameYamlKey.Label"), "old:new");
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        var separator = raw.IndexOf(':');
        if (separator <= 0 || separator >= raw.Length - 1)
        {
            return;
        }

        var oldKey = raw[..separator].Trim();
        var newKey = raw[(separator + 1)..].Trim();
        if (oldKey.Length == 0 || newKey.Length == 0)
        {
            return;
        }

        ApplyEdit(tab, (text, _, _) => new EditResult(FrontMatter.RenameKey(text, oldKey, newKey), 0, 0));
    }

    [RelayCommand] public void StripFrontMatter() => ApplyEdit((t, s, l) => MarkdownEditing.StripFrontMatter(t));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public Task FrontMatterAsync() => EditFrontMatterAsync(null);

    // The editor context menu calls this directly, so failures are reported here.
    public Task EditFrontMatterAsync(string? key) => ArchiveDialogs.RunAsync(() => EditFrontMatterCoreAsync(key));

    private async Task EditFrontMatterCoreAsync(string? key)
    {
        if (CurrentNote is not { } sourceTab) return;
        if (!FrontMatter.TrySplit(sourceTab.Text, out var fields, out _))
        {
            ApplyEdit(sourceTab, (_, _, _) => MarkdownEditing.InsertFrontMatter(sourceTab.Text));
            return;
        }

        if (host is null)
        {
            return;
        }

        key ??= await host.PromptAsync(Strings.T("FrontMatterKey"), "title");
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        fields.TryGetValue(key, out var current);
        var value = await host.PromptAsync(Strings.T("FrontMatterValue"), current ?? string.Empty);
        if (value is null)
        {
            return;
        }

        var next = FrontMatter.Upsert(sourceTab.Text, key.Trim(), value);
        ApplyEdit(sourceTab, (_, _, _) => new EditResult(next, 0, 0));
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void StampUpdated()
        => ApplyEdit((text, _, _) =>
        {
            var next = FrontMatter.StampUpdated(text, DateTimeOffset.Now);
            return new EditResult(next, 0, 0);
        });

    private async Task PromptFrontMatterAsync(
        string title,
        string initialValue,
        Func<string, string, string> transform)
    {
        if (CurrentNote is not { } tab || host is null) return;

        var value = await host.PromptAsync(title, initialValue);
        if (string.IsNullOrWhiteSpace(value) || !ReferenceEquals(tab, CurrentNote)) return;

        ApplyEdit(tab, (text, _, _) => new EditResult(transform(text, value.Trim()), 0, 0));
    }
}
