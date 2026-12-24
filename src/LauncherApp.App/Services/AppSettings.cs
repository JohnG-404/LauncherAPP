using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LauncherApp.App.Services;

public sealed record AppSettings
{
    public string Language { get; init; } = LocalizationService.DefaultLanguage();

    public AppearanceSettings Appearance { get; init; } = new();

    /// <summary>Origens que o usuário desligou em Configurações; não são escaneadas.</summary>
    public HashSet<LauncherApp.Core.Models.AppSource> DisabledSources { get; init; } = [];

    /// <summary>Pastas com jogos portáteis: cada subpasta com um programa entra na biblioteca.</summary>
    public List<string> GameFolders { get; init; } = [];

    /// <summary>Baixa capas verticais: da Steam pelo AppID e, com chave, do SteamGridDB pelo nome.</summary>
    public bool DownloadCovers { get; init; } = true;

    /// <summary>
    /// Troca ícones pequenos, genéricos ou ausentes por um da internet (Wikidata, site oficial, SteamGridDB).
    /// São enviados o nome do app e, se preciso, o do fabricante.
    /// </summary>
    public bool DownloadIcons { get; init; } = true;

    /// <summary>Chave pessoal da API do SteamGridDB (opcional), para capas de jogos fora da Steam. No arquivo ela fica protegida pelo Windows.</summary>
    [JsonConverter(typeof(SecretConverter))]
    public string? SteamGridDbKey { get; init; }

    /// <summary>Fechar a janela deixa o app no ícone da bandeja.</summary>
    public bool CloseToTray { get; init; } = true;

    public bool StartWithWindows { get; init; }

    /// <summary>Conta também o tempo dos jogos abertos por fora do app, enquanto ele está aberto ou na bandeja.</summary>
    public bool TrackOutside { get; init; } = true;

    /// <summary>Atalho global que mostra a janela, como "Ctrl+Alt+L". Vazio desliga.</summary>
    public string Hotkey { get; init; } = "Ctrl+Alt+L";

    /// <summary>Procura versão nova no GitHub ao abrir e, com o app aberto, uma vez por dia.</summary>
    public bool CheckUpdates { get; init; } = true;

    /// <summary>Lê o controle de videogame enquanto a janela está em uso.</summary>
    public bool UseGamepad { get; init; } = true;

    /// <summary>Abre direto no modo controle, em tela cheia.</summary>
    public bool StartInControllerMode { get; init; }

    /// <summary>O aviso de que existe um modo controle já apareceu.</summary>
    public bool GamepadTipShown { get; init; }

    /// <summary>Onde a janela estava ao fechar; null na primeira vez (abre no centro).</summary>
    public WindowSettings? Window { get; init; }

    public LibraryViewSettings LibraryView { get; init; } = new();

    /// <summary>Cada coleção aparece também como uma estante na Biblioteca.</summary>
    public bool CollectionShelves { get; init; } = true;

    /// <summary>Mostra os usados por último: na Biblioteca, na bandeja e na barra de tarefas.</summary>
    public bool ShowRecents { get; init; } = true;
}

/// <summary>Posição e tamanho da janela fora do modo maximizado, e se ela estava maximizada.</summary>
public sealed record WindowSettings(LauncherApp.Core.Windowing.WindowBounds Bounds, bool Maximized);

/// <summary>Como a biblioteca estava: capas ou lista, a ordem e os filtros. A busca não é guardada.</summary>
public sealed record LibraryViewSettings
{
    public bool IsGrid { get; init; } = true;

    public LauncherApp.App.ViewModels.KindFilter Kind { get; init; } = LauncherApp.App.ViewModels.KindFilter.All;

    /// <summary>Null mostra todas as origens.</summary>
    public LauncherApp.Core.Models.AppSource? Source { get; init; }

    public LauncherApp.Core.Library.LibrarySort Sort { get; init; } = LauncherApp.Core.Library.LibrarySort.Name;
}

/// <summary>Aparência: tela principal, tema principal, tema por região, cor de destaque, imagens próprias e Wallpaper Engine.</summary>
public sealed record AppearanceSettings
{
    /// <summary>A tela principal: Prateleira, Palco ou Painel.</summary>
    public LauncherApp.Core.Library.LibraryLayout Layout { get; init; } = LauncherApp.Core.Library.LibraryLayout.Prateleira;

    public string MainTheme { get; init; } = ThemeManager.DefaultTheme;

    /// <summary>Tema por região (Lateral, Topo, Vitrine, Estantes). Sem entrada = tema principal.</summary>
    public Dictionary<string, string> Regions { get; init; } = [];

    public LauncherApp.Core.Themes.AccentMode AccentMode { get; init; } = LauncherApp.Core.Themes.AccentMode.Original;

    /// <summary>A cor do modo "uma para todos" (#RRGGBB).</summary>
    public string? OneAccent { get; init; }

    /// <summary>A cor de cada tema no modo "uma por tema".</summary>
    public Dictionary<string, string> Accents { get; init; } = [];

    /// <summary>Cores trocadas à mão em cada tema (Personalizar > Detalhes): tema -> cor (ThemeTokens) -> #RRGGBB ou #AARRGGBB.</summary>
    public Dictionary<string, Dictionary<string, string>> ThemeOverrides { get; init; } = [];

    /// <summary>Imagem de fundo do app (cópia na pasta de mídia do app). PNG, JPG, WebP ou GIF.</summary>
    public string? BackgroundImage { get; init; }

    /// <summary>Imagem da vitrine.</summary>
    public string? HeroImage { get; init; }

    /// <summary>Escurecimento por cima da imagem de fundo, em %, para o texto continuar legível.</summary>
    public int BackgroundDim { get; init; } = 45;

    public int HeroDim { get; init; } = 35;

    /// <summary>"Usar só minhas imagens, sem tema": todas as partes ficam no Sem tema.</summary>
    public bool OnlyMine { get; init; }

    public WallpaperSettings Wallpaper { get; init; } = new();

    /// <summary>O tema do Wallpaper Engine está valendo: substitui os temas fixos em todas as partes do app.</summary>
    [JsonIgnore]
    public bool UsesWallpaperTheme => Wallpaper.Enabled && Wallpaper.Folder is not null && !OnlyMine;
}

public enum WallpaperPlacement
{
    Background,
    Hero,
    Both,
}

/// <summary>Wallpaper Engine dentro do app.</summary>
public sealed record WallpaperSettings
{
    public bool Enabled { get; init; }

    /// <summary>Pasta do papel de parede escolhido (a que tem o project.json).</summary>
    public string? Folder { get; init; }

    /// <summary>Não é mais usado: com o tema do Wallpaper Engine o papel de parede fica atrás da janela inteira.</summary>
    public WallpaperPlacement Where { get; init; } = WallpaperPlacement.Background;

    /// <summary>Escurecimento do papel de parede, em %.</summary>
    public int Dim { get; init; } = 25;

    /// <summary>O quanto os painéis (lateral, botões, capas) cobrem o papel de parede, em %.</summary>
    public int Glass { get; init; } = 60;

    /// <summary>
    /// Escurecimento e cobertura calculados para cada papel de parede, em vez de <see cref="Dim"/> e <see cref="Glass"/>.
    /// Null, em configurações antigas, liga só para quem nunca mexeu nos dois.
    /// </summary>
    public bool? AutoLook { get; init; }

    [JsonIgnore]
    public bool UsesAutoLook => AutoLook ?? (Dim == 25 && Glass == 60);

    /// <summary>Painéis escuros, claros ou o que combinar com a imagem.</summary>
    public LauncherApp.Core.Themes.WallpaperTone Tone { get; init; }

    /// <summary>Desenho dos cards e letras (WallpaperStyle); null escolhe pelo papel de parede.</summary>
    public string? Style { get; init; }

    /// <summary>Cores já lidas do papel de parede em <see cref="ColorsFolder"/>, para abrir o app sem piscar.</summary>
    public string? ColorsFolder { get; init; }

    public LauncherApp.Core.Themes.WallpaperColors? Colors { get; init; }

    public bool Mute { get; init; } = true;

    /// <summary>Pausa a animação (no app e no Wallpaper Engine) quando um jogo aberto pelo app está rodando.</summary>
    public bool PauseWhenGame { get; init; } = true;

    /// <summary>Troca junto quando o papel de parede da área de trabalho muda.</summary>
    public bool FollowDesktop { get; init; } = true;

    /// <summary>De qual monitor copiar o papel de parede ("Monitor0"); null é o primeiro.</summary>
    public string? Monitor { get; init; }
}

/// <summary>Grava um texto protegido pelo Windows: só o mesmo usuário, neste computador, consegue ler.</summary>
public sealed class SecretConverter : JsonConverter<string?>
{
    private static readonly LauncherApp.Core.Text.SecretText Secret = new(
        data => ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser),
        data => ProtectedData.Unprotect(data, null, DataProtectionScope.CurrentUser));

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => Secret.Read(reader.GetString());

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (string.IsNullOrEmpty(value))
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(ProtectOrKeep(value));
        }
    }

    /// <summary>Se o Windows não conseguir proteger (perfil com problema), fica como nas versões antigas, em vez de perder a chave.</summary>
    private static string ProtectOrKeep(string value)
    {
        try
        {
            return Secret.Protect(value);
        }
        catch (CryptographicException)
        {
            return value;
        }
    }
}

/// <summary>Guarda as preferências em %LocalAppData%\LauncherAPP\settings.json.</summary>
public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    private readonly string _path = Path.Combine(LauncherApp.Core.AppPaths.DataDir, "settings.json");

    public AppSettings Current { get; private set; } = new();

    /// <summary>Depois de cada gravação.</summary>
    public event EventHandler? Changed;

    public AppSettings Load()
    {
        // Se o principal estiver corrompido, a cópia da gravação anterior salva as personalizações.
        Current = TryRead(_path) ?? TryRead(BackupPath) ?? new();
        ProtectOldKey();
        return Current;
    }

    /// <summary>
    /// Até a 1.4 a chave do SteamGridDB ficava em texto comum. Regrava os dois arquivos: cada gravação guarda o
    /// anterior como cópia, então a segunda tira a chave aberta também da cópia.
    /// </summary>
    private void ProtectOldKey()
    {
        try
        {
            for (var i = 0; i < 2 && (HasPlainKey(_path) || HasPlainKey(BackupPath)); i++)
            {
                Save(Current);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // disco protegido ou arquivo em uso: tenta de novo na próxima abertura
        }
    }

    private static bool HasPlainKey(string path) =>
        File.Exists(path) && LauncherApp.Core.Text.SecretText.IsPlainIn(File.ReadAllText(path), nameof(AppSettings.SteamGridDbKey));

    public void Save(AppSettings settings)
    {
        Current = settings;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);

        // Grava num arquivo temporário e só então troca: uma queda no meio nunca deixa o settings.json pela metade.
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
        if (File.Exists(_path))
        {
            try
            {
                File.Replace(temp, _path, BackupPath, ignoreMetadataErrors: true);
            }
            catch (Exception ex) when (ex is IOException or PlatformNotSupportedException)
            {
                // Alguns sistemas de arquivos não aceitam a troca: copia do jeito simples.
                File.Copy(_path, BackupPath, overwrite: true);
                File.Move(temp, _path, overwrite: true);
            }
        }
        else
        {
            File.Move(temp, _path);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Grava o que é só comodidade (janela, filtros): se o disco não deixar, segue sem avisar.</summary>
    public void TrySave(AppSettings settings)
    {
        if (settings == Current)
        {
            return;
        }

        try
        {
            Save(settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // fica valendo só enquanto o app está aberto
        }
    }

    private string BackupPath => _path + ".bak";

    private static AppSettings? TryRead(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), JsonOptions) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Arquivo corrompido ou inacessível: tenta o próximo em vez de travar a abertura.
            return null;
        }
    }
}
