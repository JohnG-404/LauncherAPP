using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using LauncherApp.Detection.Steam;
using LauncherApp.Detection.Wallpapers;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.Services;

public enum MediaSlot
{
    /// <summary>Fundo das estantes.</summary>
    Background,

    /// <summary>Vitrine.</summary>
    Hero,
}

public enum MediaKind
{
    Image,
    Gif,
    Video,
    Web,
}

/// <summary>O que mostrar num espaço: o arquivo, como tocar, a imagem parada de reserva e o escurecimento.</summary>
public sealed record MediaSource(MediaKind Kind, string Path, string? StillPath, double Dim, bool Mute);

/// <summary>
/// "Meu tema" e Wallpaper Engine: decide o que aparece no fundo e na vitrine, guarda cópias das imagens
/// do usuário, lê os papéis de parede instalados e pausa tudo quando não deve gastar GPU
/// (janela minimizada, jogo aberto, Windows pedindo menos animações).
/// </summary>
public sealed class MediaService
{
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif"];
    private readonly DispatcherTimer _followTimer = new() { Interval = TimeSpan.FromSeconds(20) };
    private readonly HashSet<int> _runningGames = [];
    private bool _minimized;
    private bool _awayForGame;
    private IReadOnlyList<WallpaperProject>? _wallpapers;
    private string? _installDir;

    private MediaService()
    {
        _followTimer.Tick += async (_, _) => await FollowDesktopAsync();
        ThemeManager.Changed += (_, _) => OnSettingsChanged();
        OnSettingsChanged();
    }

    public static MediaService Instance { get; } = new();

    public static string MediaDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LauncherAPP", "media");

    /// <summary>Algo mudou: o que mostrar ou se deve pausar.</summary>
    public event EventHandler? Changed;

    /// <summary>Animações paradas agora (janela minimizada, jogo aberto ou Windows pedindo menos animações).</summary>
    public bool IsPaused => _minimized || _awayForGame || _runningGames.Count > 0 || !SystemParameters.ClientAreaAnimation;

    /// <summary>Pasta do Wallpaper Engine, se instalado.</summary>
    public string? InstallDir
    {
        get
        {
            _ = Wallpapers;
            return _installDir;
        }
    }

    /// <summary>Papéis de parede instalados (lidos uma vez; <see cref="RefreshWallpapers"/> relê).</summary>
    public IReadOnlyList<WallpaperProject> Wallpapers => _wallpapers ??= ScanWallpapers();

    private static AppearanceSettings Appearance => App.Settings.Current.Appearance;

    public void RefreshWallpapers()
    {
        _wallpapers = null;
        _ = Wallpapers;
    }

    public static bool IsSupportedImage(string path) => ImageExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>O que mostrar num espaço, ou null para nada (fica o tema).</summary>
    public MediaSource? For(MediaSlot slot)
    {
        var a = Appearance;
        var we = a.Wallpaper;
        var weHere = we.Enabled && we.Folder is not null
            && (we.Where == WallpaperPlacement.Both || (slot == MediaSlot.Background) == (we.Where == WallpaperPlacement.Background));
        var dim = (slot == MediaSlot.Background ? a.BackgroundDim : a.HeroDim) / 100.0;

        if (weHere && WallpaperLibrary.Read(we.Folder!, isOwn: false) is { } project)
        {
            var still = project.PreviewFile is { } p && File.Exists(p) ? p : null;
            if (project.Animates && File.Exists(project.MainFile))
            {
                return new MediaSource(project.Type == WallpaperType.Web ? MediaKind.Web : MediaKind.Video, project.MainFile!, still, dim, we.Mute);
            }

            if (still is not null)
            {
                return new MediaSource(KindOfImage(still), still, still, dim, true);
            }
        }

        var image = slot == MediaSlot.Background ? a.BackgroundImage : a.HeroImage;
        return image is not null && File.Exists(image) ? new MediaSource(KindOfImage(image), image, image, dim, true) : null;
    }

    /// <summary>Copia a imagem escolhida para a pasta do app e devolve o caminho da cópia.</summary>
    public static string ImportImage(string source, MediaSlot slot)
    {
        Directory.CreateDirectory(MediaDir);
        var prefix = slot == MediaSlot.Background ? "fundo-" : "vitrine-";
        var target = Path.Combine(MediaDir, prefix + DateTime.Now.Ticks + Path.GetExtension(source).ToLowerInvariant());
        File.Copy(source, target, overwrite: true);
        DeleteOld(prefix, keep: target);
        return target;
    }

    /// <summary>Apaga as cópias antigas de um espaço (chamado também ao remover a imagem).</summary>
    public static void DeleteOld(string prefix, string? keep)
    {
        if (!Directory.Exists(MediaDir))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(MediaDir, prefix + "*").Where(f => !string.Equals(f, keep, StringComparison.OrdinalIgnoreCase)))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // em uso por uma imagem na tela: fica para a próxima troca
            }
        }
    }

    public void SetMinimized(bool minimized)
    {
        if (_minimized != minimized)
        {
            _minimized = minimized;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Um jogo foi aberto pelo app: pausa até o processo terminar. Jogos abertos por um launcher
    /// (steam://, com.epicgames...) não dão um processo para acompanhar; nesses a pausa vale até a janela voltar a ficar ativa.
    /// </summary>
    public void GameLaunched(Process? process)
    {
        _awayForGame = true;
        try
        {
            if (process is { HasExited: false })
            {
                process.EnableRaisingEvents = true;
                process.Exited += (_, _) => Application.Current.Dispatcher.BeginInvoke(() =>
                {
                    _runningGames.Remove(process.Id);
                    Resume();
                });
                _runningGames.Add(process.Id);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // processo já terminou ou sem acesso: fica a pausa até a janela voltar
        }

        Control("pause");
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A janela voltou a ficar ativa: o usuário saiu do jogo (ou ele foi aberto por um launcher).</summary>
    public void WindowActivated()
    {
        if (_awayForGame)
        {
            _awayForGame = false;
            Resume();
        }
    }

    private void Resume()
    {
        if (_runningGames.Count == 0 && !_awayForGame)
        {
            Control("play");
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A pasta do papel de parede que está na área de trabalho agora, pela linha de comando do Wallpaper Engine.</summary>
    public async Task<string?> CurrentDesktopWallpaperAsync()
    {
        var output = await RunControlAsync("getWallpaper");
        return WallpaperLibrary.ParseCurrentWallpaper(output);
    }

    public static MediaKind KindOfImage(string path) =>
        Path.GetExtension(path).Equals(".gif", StringComparison.OrdinalIgnoreCase) ? MediaKind.Gif : MediaKind.Image;

    private void OnSettingsChanged()
    {
        var we = Appearance.Wallpaper;
        if (we.Enabled && we.FollowDesktop)
        {
            _followTimer.Start();
        }
        else
        {
            _followTimer.Stop();
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private async Task FollowDesktopAsync()
    {
        var folder = await CurrentDesktopWallpaperAsync();
        var a = Appearance;
        if (folder is not null && Directory.Exists(folder) && !string.Equals(folder, a.Wallpaper.Folder, StringComparison.OrdinalIgnoreCase))
        {
            ThemeManager.Update(a with { Wallpaper = a.Wallpaper with { Folder = folder } });
        }
    }

    /// <summary>pause/play no Wallpaper Engine da área de trabalho, se o usuário pediu.</summary>
    private void Control(string command)
    {
        if (Appearance.Wallpaper is { Enabled: true, PauseWhenGame: true })
        {
            _ = RunControlAsync(command);
        }
    }

    private async Task<string?> RunControlAsync(string command)
    {
        var exe = InstallDir is { } dir ? Path.Combine(dir, "wallpaper64.exe") : null;
        if (exe is null || !File.Exists(exe) || Process.GetProcessesByName("wallpaper64").Length == 0)
        {
            return null; // a linha de comando só funciona com o Wallpaper Engine aberto
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(exe, $"-control {command}")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
            });
            if (process is null)
            {
                return null;
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var output = await process.StandardOutput.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return output;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or OperationCanceledException or IOException)
        {
            return null;
        }
    }

    private IReadOnlyList<WallpaperProject> ScanWallpapers()
    {
        try
        {
            var steam = SteamLocator.FindSteamPath();
            var libraries = steam is null ? [] : SteamLibraryReader.Libraries(steam);
            _installDir = WallpaperLibrary.FindInstall(libraries);
            return WallpaperLibrary.Scan(libraries, _installDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            return [];
        }
    }
}
