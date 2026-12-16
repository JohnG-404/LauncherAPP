using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LauncherApp.App.Services;

public enum AppTheme
{
    Dark,
    Light,
}

public sealed record AppSettings
{
    public string Language { get; init; } = LocalizationService.DefaultLanguage();

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public AppTheme Theme { get; init; } = AppTheme.Dark;
}

/// <summary>Guarda as preferências em %LocalAppData%\LauncherAPP\settings.json.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LauncherAPP", "settings.json");

    public AppSettings Current { get; private set; } = new();

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), JsonOptions) ?? new();
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Arquivo corrompido ou inacessível: segue com o padrão em vez de travar a abertura.
            Current = new();
        }

        return Current;
    }

    public void Save(AppSettings settings)
    {
        Current = settings;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(settings, JsonOptions));
    }
}
