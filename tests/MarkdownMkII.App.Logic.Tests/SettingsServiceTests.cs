using System.Text.Json;
using MarkdownMkII.Core.Models;
using MarkdownMkII.Services;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "mkii-settings-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(directory, "settings.json");

    [Fact]
    public async Task AwaitingConcurrentUpdatesPersistsEveryMutation()
    {
        var service = new SettingsService(FilePath);
        await Task.WhenAll(Enumerable.Range(0, 40)
            .Select(index => service.UpdateStateAsync(settings => settings.RecentCommands.Add($"command{index}"))));
        await service.FlushAsync();
        var persisted = JsonSerializer.Deserialize<AppSettings>(await File.ReadAllTextAsync(FilePath), SettingsService.JsonOptions)!;
        Assert.Equal(40, persisted.RecentCommands.Count);
        Assert.Equal(service.Current.RecentCommands, persisted.RecentCommands);
    }

    [Fact]
    public async Task ConcurrentShortcutAssignmentsRemainUnique()
    {
        var service = new SettingsService(FilePath);
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => service.UpdateStateAsync(s => s.Shortcuts["bold"] = "Ctrl+Shift+B")));
        Assert.Equal("Ctrl+Shift+B", Assert.Single(service.Current.Shortcuts).Value);
        var persisted = new SettingsService(FilePath);
        Assert.Single(persisted.Current.Shortcuts);
    }

    [Fact]
    public void NullJsonSectionsAreRepairedBeforeLegacyMigration()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(FilePath, """{"Version":1,"Appearance":null,"Editor":null,"Library":null}""");
        var service = new SettingsService(FilePath);
        Assert.Equal(EditorViewMode.Editor, service.Editor.DefaultViewMode);
        Assert.NotNull(service.Current.Shortcuts);
        Assert.Equal(2, service.Current.Version);
    }

    [Fact]
    public async Task ResetPreservesLanguageAndRestoresPreferencesOnDisk()
    {
        var service = new SettingsService(FilePath);
        await service.UpdateStateAsync(settings =>
        {
            settings.Shortcuts["bold"] = "Ctrl+Shift+B";
            settings.Appearance.Language = "it";
            settings.Editor.FontSize = 27;
        });
        await service.ResetAsync();
        var persisted = new SettingsService(FilePath);
        Assert.Empty(persisted.Current.Shortcuts);
        Assert.Equal("it", persisted.Appearance.Language);
        Assert.Equal(14, persisted.Editor.FontSize);
    }

    [Theory]
    [InlineData("""{"Shortcuts":{"bold":"Ctrl+Shift+B"},""")]
    [InlineData("""{"Shortcuts":{"bold":"Ctrl+Shift+B"},"Editor":{"FontSize":"big"}}""")]
    public void DamagedFileIsKeptAsideBeforeDefaultsReplaceIt(string damaged)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(FilePath, damaged);
        var service = new SettingsService(FilePath);
        Assert.Empty(service.Current.Shortcuts);
        var copy = Assert.Single(Directory.GetFiles(directory, "settings.json.corrupt-*"));
        Assert.Equal(damaged, File.ReadAllText(copy));
    }

    [Fact]
    public void UnknownEnumNamesFallBackWithoutLosingOtherSettings()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(FilePath, """
            {"IsInitialized":true,"Shortcuts":{"bold":"Ctrl+Shift+B"},
             "Appearance":{"Theme":"dark","Backdrop":"Tabbed"},
             "Editor":{"DefaultViewMode":{"Columns":2},"FontSize":20},"Diagnostics":{"LogLevel":"Chatty"}}
            """);
        var service = new SettingsService(FilePath);
        Assert.Equal("Ctrl+Shift+B", service.Current.Shortcuts["bold"]);
        Assert.Equal(AppTheme.Dark, service.Appearance.Theme);
        Assert.Equal(WindowBackdrop.Mica, service.Appearance.Backdrop);
        Assert.Equal(EditorViewMode.Editor, service.Editor.DefaultViewMode);
        Assert.Equal(LogLevel.ErrorsOnly, service.Diagnostics.LogLevel);
        Assert.Equal(20, service.Editor.FontSize);
        Assert.Empty(Directory.GetFiles(directory, "settings.json.corrupt-*"));
    }

    [Fact]
    public async Task FileThatCannotBeReadIsNeverReplacedWithDefaults()
    {
        Directory.CreateDirectory(directory);
        const string original = """{"IsInitialized":true,"Shortcuts":{"bold":"Ctrl+Shift+B"}}""";
        File.WriteAllText(FilePath, original);
        SettingsService service;
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
            service = new SettingsService(FilePath);
        var failures = 0;
        service.SaveFailed += (_, _) => failures++;

        await service.UpdateStateAsync(s => s.RecentCommands.Add("bold"));
        await service.UpdateAsync(SettingsArea.Appearance, s => s.Appearance.Theme = AppTheme.Dark);

        Assert.Equal(original, File.ReadAllText(FilePath));
        Assert.Equal(1, failures);
    }

    [Fact]
    public async Task FailedSavesAreReportedOncePerFailureStreak()
    {
        // The read-only attribute blocks the replacing rename only on Windows; Unix needs only a writable folder.
        if (!OperatingSystem.IsWindows()) return;
        var service = new SettingsService(FilePath);
        var failures = 0;
        service.SaveFailed += (_, _) => failures++;
        File.SetAttributes(FilePath, FileAttributes.ReadOnly);
        try
        {
            await service.UpdateAsync(SettingsArea.Appearance, s => s.Appearance.Theme = AppTheme.Dark);
            await service.UpdateStateAsync(s => s.RecentCommands.Add("bold"));
            Assert.Equal(1, failures);
        }
        finally
        {
            File.SetAttributes(FilePath, FileAttributes.Normal);
        }

        await service.UpdateStateAsync(s => s.RecentCommands.Add("italic"));
        File.SetAttributes(FilePath, FileAttributes.ReadOnly);
        try
        {
            await service.UpdateStateAsync(s => s.RecentCommands.Add("code"));
            Assert.Equal(2, failures);
        }
        finally
        {
            File.SetAttributes(FilePath, FileAttributes.Normal);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
}
