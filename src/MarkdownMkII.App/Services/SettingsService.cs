using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MarkdownMkII.Core.Models;
using MarkdownMkII.Core.Services;

namespace MarkdownMkII.Services;

public sealed class SettingsService
{
    private const string Stage = "SettingsService";

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new TolerantEnumConverter() }
    };

    private static readonly Lazy<SettingsService> LazyInstance = new(() => new SettingsService());

    public static SettingsService Instance => LazyInstance.Value;

    private readonly SemaphoreSlim writeGate = new(1, 1);
    private readonly string settingsFilePath;
    private AppSettings settings;
    // False while settings.json exists but could not be read: saving would replace it with defaults.
    private bool writable;
    private bool failing;

    internal SettingsService(string? filePath = null)
    {
        settingsFilePath = filePath ?? AppPaths.SettingsFile;
        settings = LoadFromDisk(settingsFilePath, out writable);
        var migrateWorkspace = settings.Version < 2;
        AppSettingsNormalizer.Normalize(settings);
        if (writable && (!settings.IsInitialized || migrateWorkspace))
        {
            settings.IsInitialized = true;
            try
            {
                DocumentStore.WriteAtomic(settingsFilePath, JsonSerializer.Serialize(settings, JsonOptions));
            }
            catch (Exception ex)
            {
                DiagnosticsService.LogError(Stage, "Settings could not be initialized", ex);
            }
        }
    }

    public event EventHandler<SettingsChangedEventArgs>? Changed;

    /// <summary>Raised by the first failed save after a successful one, on the thread that saved.</summary>
    public event EventHandler? SaveFailed;

    public AppSettings Current => settings;

    public LibrarySettings Library => settings.Library;

    public AppearanceSettings Appearance => settings.Appearance;

    public EditorSettings Editor => settings.Editor;

    public PreviewSettings Preview => settings.Preview;

    public ExportSettings Export => settings.Export;

    public DiagnosticsSettings Diagnostics => settings.Diagnostics;

    public async Task UpdateAsync(SettingsArea area, Action<AppSettings> mutate)
    {
        await MutateAndSaveAsync(mutate);
        Changed?.Invoke(this, new SettingsChangedEventArgs(area));
    }

    public async Task UpdateStateAsync(Action<AppSettings> mutate)
        => await MutateAndSaveAsync(mutate).ConfigureAwait(false);

    public async Task RestorePreferencesAsync(AppSettings restored)
    {
        AppSettingsNormalizer.Normalize(restored);
        await writeGate.WaitAsync();
        try { settings = restored; await WriteUnlockedAsync(replace: true, throwOnError: true); }
        finally { writeGate.Release(); }
        Changed?.Invoke(this, new SettingsChangedEventArgs(SettingsArea.All));
    }

    public async Task ResetAsync()
    {
        await writeGate.WaitAsync();
        try
        {
            var language = settings.Appearance.Language;
            settings = new AppSettings { IsInitialized = true, Version = 2 };
            settings.Appearance.Language = language;
            await WriteUnlockedAsync(replace: true);
        }
        finally
        {
            writeGate.Release();
        }

        Changed?.Invoke(this, new SettingsChangedEventArgs(SettingsArea.All));
    }

    public static string FilePath => Instance.settingsFilePath;

    private static AppSettings LoadFromDisk(string path, out bool writable)
    {
        writable = true;
        string json;
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return new AppSettings();
                }

                json = File.ReadAllText(path, Encoding.UTF8);
                break;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Antivirus and backup tools can hold the file for a moment.
                if (attempt < 3)
                {
                    Thread.Sleep(100 * attempt);
                    continue;
                }

                DiagnosticsService.LogError(Stage, "Settings could not be read; changes will not be saved this session", ex);
                writable = false;
                return new AppSettings();
            }
        }

        try
        {
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError(Stage, "Settings file is damaged; defaults are used", ex);
            writable = KeepDamagedCopy(path);
            return new AppSettings();
        }
    }

    private static bool KeepDamagedCopy(string path)
    {
        try
        {
            File.Copy(path, path + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticsService.LogError(Stage, "Damaged settings file could not be copied", ex);
            return false;
        }
    }

    private async Task MutateAndSaveAsync(Action<AppSettings> mutate)
    {
        await writeGate.WaitAsync();
        try
        {
            mutate(settings);
            AppSettingsNormalizer.Normalize(settings);
            await WriteUnlockedAsync().ConfigureAwait(false);
        }
        finally
        {
            writeGate.Release();
        }
    }

    public async Task FlushAsync()
    {
        // Every mutation includes its disk write. Acquiring the gate waits for earlier writes.
        await writeGate.WaitAsync().ConfigureAwait(false);
        writeGate.Release();
    }

    /// <param name="replace">A reset or restore may overwrite a file that could not be read.</param>
    private async Task WriteUnlockedAsync(bool replace = false, bool throwOnError = false)
    {
        if (!writable && !replace)
        {
            ReportFailure();
            return;
        }

        try
        {
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            await Task.Run(() => DocumentStore.WriteAtomic(settingsFilePath, json)).ConfigureAwait(false);
            writable = true;
            failing = false;
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError(Stage, "Settings could not be saved", ex);
            if (throwOnError) throw;
            ReportFailure();
        }
    }

    private void ReportFailure()
    {
        if (failing) return;
        failing = true;
        SaveFailed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Enums are stored by name. An unknown name (from a newer version or a hand edit) is read as an undefined
    /// value, which AppSettingsNormalizer replaces with that setting's default, instead of failing the whole file.
    /// </summary>
    private sealed class TolerantEnumConverter : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
            => (JsonConverter)Activator.CreateInstance(typeof(EnumConverter<>).MakeGenericType(typeToConvert))!;

        private sealed class EnumConverter<T> : JsonConverter<T> where T : struct, Enum
        {
            public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.String when Enum.TryParse<T>(reader.GetString(), ignoreCase: true, out var named):
                        return named;
                    case JsonTokenType.Number when reader.TryGetInt32(out var number):
                        return (T)Enum.ToObject(typeof(T), number);
                    case JsonTokenType.StartObject or JsonTokenType.StartArray:
                        reader.Skip();
                        break;
                }

                return (T)Enum.ToObject(typeof(T), -1);
            }

            public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
                => writer.WriteStringValue(value.ToString());
        }
    }
}
