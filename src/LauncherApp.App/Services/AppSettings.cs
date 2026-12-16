using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LauncherApp.App.Services;

public sealed record AppSettings
{
    public string Language { get; init; } = LocalizationService.DefaultLanguage();

    public AppearanceSettings Appearance { get; init; } = new();

    /// <summary>Origens que o usuário desligou em Configurações; não são escaneadas.</summary>
    public HashSet<LauncherApp.Core.Models.AppSource> DisabledSources { get; init; } = [];
}

/// <summary>Aparência: tema principal, tema por região e cor de destaque. Imagens próprias chegam na Fase 4.</summary>
public sealed record AppearanceSettings
{
    public string MainTheme { get; init; } = ThemeManager.DefaultTheme;

    /// <summary>Tema por região (Lateral, Topo, Vitrine, Estantes). Sem entrada = tema principal.</summary>
    public Dictionary<string, string> Regions { get; init; } = [];

    public LauncherApp.Core.Themes.AccentMode AccentMode { get; init; } = LauncherApp.Core.Themes.AccentMode.Original;

    /// <summary>A cor do modo "uma para todos" (#RRGGBB).</summary>
    public string? OneAccent { get; init; }

    /// <summary>A cor de cada tema no modo "uma por tema".</summary>
    public Dictionary<string, string> Accents { get; init; } = [];
}

/// <summary>Guarda as preferências em %LocalAppData%\LauncherAPP\settings.json.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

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
