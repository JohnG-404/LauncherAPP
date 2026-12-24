using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LauncherApp.Core.Themes;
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

    /// <summary>Atrás da janela inteira: o papel de parede do tema do Wallpaper Engine.</summary>
    Window,
}

public enum MediaKind
{
    Image,
    Gif,
    Video,
    Web,
}

/// <summary>O que mostrar num espaço: o arquivo, como tocar, a imagem parada de reserva e o escurecimento.</summary>
public sealed record MediaSource(MediaKind Kind, string Path, string? StillPath, double Dim, bool Mute)
{
    /// <summary>O véu é branco em vez de preto: painéis claros sobre o papel de parede.</summary>
    public bool LightVeil { get; init; }

    /// <summary>Imagem já decodificada na memória (arte em resolução total de uma cena). Tem prioridade sobre <see cref="Path"/>.</summary>
    public BitmapSource? Bitmap { get; init; }
}

/// <summary>Arte em resolução total e cores de um papel de parede, lidas uma vez por escolha.</summary>
public sealed record WallpaperArt(string Folder, BitmapSource? Image, WallpaperColors Colors);

/// <summary>
/// "Meu tema" e Wallpaper Engine: decide o que aparece no fundo e na vitrine, guarda cópias das imagens
/// do usuário, lê os papéis de parede instalados, acompanha a área de trabalho e pausa tudo quando não deve gastar GPU
/// (janela minimizada, jogo aberto, Windows pedindo menos animações).
/// </summary>
public sealed class MediaService
{
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif"];
    private readonly DispatcherTimer _followTimer = new() { Interval = TimeSpan.FromSeconds(20) };
    private readonly DispatcherTimer _configSaved = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly HashSet<int> _runningGames = [];
    private bool _minimized;
    private bool _awayForGame;
    private IReadOnlyList<WallpaperProject>? _wallpapers;
    private string? _installDir;
    private WallpaperArt? _art;
    private string? _artLoading;
    private Task<string?>? _install;
    private FileSystemWatcher? _configWatcher;
    private string? _following;
    private bool _checking;
    private bool _checkAgain;

    private MediaService()
    {
        _followTimer.Tick += async (_, _) => await FollowDesktopAsync();
        _configSaved.Tick += async (_, _) =>
        {
            _configSaved.Stop();
            await FollowDesktopAsync();
        };
        ThemeManager.Changed += (_, _) => OnSettingsChanged();
        SystemParameters.StaticPropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
            {
                Changed?.Invoke(this, EventArgs.Empty); // ligou ou desligou as animações com o app aberto
            }
        };
        OnSettingsChanged();
    }

    public static MediaService Instance { get; } = new();

    public static string MediaDir => Path.Combine(LauncherApp.Core.AppPaths.DataDir, "media");

    /// <summary>Algo mudou: o que mostrar ou se deve pausar.</summary>
    public event EventHandler? Changed;

    /// <summary>Animações paradas agora (janela minimizada, jogo aberto ou Windows pedindo menos animações).</summary>
    public bool IsPaused => _minimized || _awayForGame || _runningGames.Count > 0 || WindowsAnimationsOff;

    /// <summary>O Windows está com as animações desligadas: os papéis de parede ficam na imagem parada.</summary>
    public static bool WindowsAnimationsOff => !SystemParameters.ClientAreaAnimation;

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

    /// <summary>O que o Wallpaper Engine tem em cada monitor, da última leitura.</summary>
    public IReadOnlyList<DesktopWallpaper> Monitors { get; private set; } = [];

    public void RefreshWallpapers()
    {
        _install = null;
        _wallpapers = null;
        _ = Wallpapers;
    }

    public static bool IsSupportedImage(string path) => ImageExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>
    /// O que mostrar num espaço, ou null para nada (fica o tema). Com o tema do Wallpaper Engine, o papel de parede
    /// vai só para <see cref="MediaSlot.Window"/> (atrás da janela inteira); fundo e vitrine ficam de vidro.
    /// </summary>
    public MediaSource? For(MediaSlot slot)
    {
        var a = Appearance;
        if (a.UsesWallpaperTheme)
        {
            return slot == MediaSlot.Window ? WallpaperSource(a.Wallpaper) : null;
        }

        if (slot == MediaSlot.Window)
        {
            return null;
        }

        var dim = (slot == MediaSlot.Background ? a.BackgroundDim : a.HeroDim) / 100.0;
        var image = slot == MediaSlot.Background ? a.BackgroundImage : a.HeroImage;
        return image is not null && File.Exists(image) ? new MediaSource(KindOfImage(image), image, image, dim, true) : null;
    }

    /// <summary>A arte e as cores do papel de parede atual, quando já lidas.</summary>
    public WallpaperArt? Art => _art;

    private MediaSource? WallpaperSource(WallpaperSettings we)
    {
        if (WallpaperLibrary.Read(we.Folder!, isOwn: false) is not { } project)
        {
            return null;
        }

        var look = ThemeManager.WallpaperLook(we);
        var dim = look.Dim;
        var art = _art is { } loaded && string.Equals(loaded.Folder, project.Folder, StringComparison.OrdinalIgnoreCase) ? loaded.Image : null;
        var still = project.PreviewFile is { } p && File.Exists(p) ? p : null;
        if (project.Animates && File.Exists(project.MainFile))
        {
            return new MediaSource(project.Type == WallpaperType.Web ? MediaKind.Web : MediaKind.Video, project.MainFile!, still, dim, we.Mute) { LightVeil = look.Light };
        }

        if (art is not null)
        {
            // Cena ou aplicativo: a arte original em resolução total, tirada do scene.pkg.
            return new MediaSource(MediaKind.Image, project.Folder + "#art", project.Folder + "#art", dim, true) { Bitmap = art, LightVeil = look.Light };
        }

        return still is not null ? new MediaSource(KindOfImage(still), still, still, dim, true) { LightVeil = look.Light } : null;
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

    /// <summary>Um jogo aberto pelo app está rodando.</summary>
    public bool IsGameRunning => _runningGames.Count > 0;

    public void SetMinimized(bool minimized)
    {
        if (_minimized != minimized)
        {
            _minimized = minimized;
            UpdateFollowing();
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

        if (_following is not null)
        {
            _ = FollowDesktopAsync(); // voltou para cá: talvez depois de trocar o papel de parede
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

    /// <summary>
    /// A pasta do papel de parede que está no monitor escolhido agora. Com o Wallpaper Engine aberto quem responde é a linha
    /// de comando dele, que sabe até o item atual de uma playlist; senão vale o último guardado no config.json.
    /// </summary>
    public async Task<string?> CurrentDesktopWallpaperAsync()
    {
        if (await InstallAsync() is not { } dir)
        {
            return null;
        }

        var monitors = await Task.Run(() => WallpaperConfig.Read(dir, Environment.UserName));
        if (!monitors.SequenceEqual(Monitors))
        {
            Monitors = monitors;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        var wanted = Appearance.Wallpaper.Monitor;
        var monitor = monitors.FirstOrDefault(m => m.Monitor == wanted) ?? monitors.FirstOrDefault();
        var output = await RunControlAsync(monitor is null ? "getWallpaper" : $"getWallpaper -monitor {monitor.Index}");
        var file = output?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()?.Trim('"');
        return WallpaperLibrary.ProjectFolder(file) ?? monitor?.Folder;
    }

    /// <summary>A pasta do Wallpaper Engine, procurada uma vez, fora da interface.</summary>
    private Task<string?> InstallAsync() => _install ??= Task.Run(() =>
    {
        try
        {
            return FindInstall(Libraries());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            return null;
        }
    });

    private static string? FindInstall(IReadOnlyList<string> libraries)
    {
        // Os testes de tela põem um Wallpaper Engine de mentira na pasta de dados deles.
        var fake = Path.Combine(LauncherApp.Core.AppPaths.DataDir, "wallpaper_engine");
        return LauncherApp.Core.AppPaths.IsCustom && Directory.Exists(fake) ? fake : WallpaperLibrary.FindInstall(libraries);
    }

    private static IReadOnlyList<string> Libraries() => SteamLocator.FindSteamPath() is { } steam ? [.. SteamLibraryReader.Libraries(steam)] : [];

    public static MediaKind KindOfImage(string path) =>
        Path.GetExtension(path).Equals(".gif", StringComparison.OrdinalIgnoreCase) ? MediaKind.Gif : MediaKind.Image;

    private void OnSettingsChanged()
    {
        var we = Appearance.Wallpaper;
        if (Appearance.UsesWallpaperTheme && we.Folder is { } folder
            && !string.Equals(_art?.Folder, folder, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(_artLoading, folder, StringComparison.OrdinalIgnoreCase))
        {
            _ = LoadArtAsync(folder);
        }

        UpdateFollowing();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Liga ou desliga o acompanhamento da área de trabalho; ao ligar ou trocar de monitor, já confere uma vez.</summary>
    private void UpdateFollowing()
    {
        var we = Appearance.Wallpaper;
        var following = we.Enabled && we.FollowDesktop && !Appearance.OnlyMine && !_minimized ? we.Monitor ?? "" : null;
        if (following == _following)
        {
            return;
        }

        _following = following;
        if (following is null)
        {
            _followTimer.Stop();
            _configSaved.Stop();
            _configWatcher?.Dispose();
            _configWatcher = null;
            return;
        }

        _followTimer.Start(); // a troca de item de uma playlist nem sempre passa pelo config.json
        _ = StartFollowingAsync();
    }

    private async Task StartFollowingAsync()
    {
        if (await InstallAsync() is { } dir && _following is not null && _configWatcher is null)
        {
            try
            {
                var watcher = new FileSystemWatcher(dir, WallpaperConfig.FileName) { NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size };
                watcher.Changed += OnConfigSaved;
                watcher.Created += OnConfigSaved;
                watcher.Renamed += OnConfigSaved;
                watcher.EnableRaisingEvents = true;
                _configWatcher = watcher;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
            {
                // sem aviso de mudança fica a conferência de tempos em tempos
            }
        }

        await FollowDesktopAsync();
    }

    /// <summary>O Wallpaper Engine grava em mais de uma vez: espera ele parar.</summary>
    private void OnConfigSaved(object sender, FileSystemEventArgs e) => Application.Current?.Dispatcher.BeginInvoke(() =>
    {
        if (_following is not null)
        {
            _configSaved.Stop();
            _configSaved.Start();
        }
    });

    private async Task FollowDesktopAsync()
    {
        if (_checking)
        {
            _checkAgain = true;
            return;
        }

        _checking = true;
        try
        {
            do
            {
                _checkAgain = false;
                var folder = await CurrentDesktopWallpaperAsync();
                if (_following is null || folder is null || string.Equals(folder, Appearance.Wallpaper.Folder, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // Lê tudo antes de trocar: imagem, cores e estilo mudam de uma vez, sem passar pela prévia.
                var monitor = _following;
                var art = await Task.Run(() => SafeReadArt(folder));
                if (_following != monitor)
                {
                    continue; // desligado ou trocado de monitor enquanto lia
                }

                _artLoading = null;
                _art = art;
                ThemeManager.SetWallpaperColors(art.Colors, apply: false);
                var a = Appearance;
                ThemeManager.Update(a with { Wallpaper = a.Wallpaper with { Folder = folder, ColorsFolder = folder, Colors = art.Colors } });
            }
            while (_checkAgain);
        }
        finally
        {
            _checking = false;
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
        var dir = await InstallAsync();
        var name = new[] { "wallpaper64", "wallpaper32" }.FirstOrDefault(IsRunning);
        var exe = dir is null || name is null ? null : Path.Combine(dir, name + ".exe");
        if (exe is null || !File.Exists(exe))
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

    private static bool IsRunning(string name)
    {
        var found = Process.GetProcessesByName(name);
        foreach (var process in found)
        {
            process.Dispose();
        }

        return found.Length > 0;
    }

    /// <summary>Lê a arte em resolução total (cenas) e as cores do papel de parede fora da tela, e reaplica o tema.</summary>
    private async Task LoadArtAsync(string folder)
    {
        _artLoading = folder;
        var art = await Task.Run(() => SafeReadArt(folder));
        if (!string.Equals(_artLoading, folder, StringComparison.OrdinalIgnoreCase))
        {
            return; // trocou de papel de parede enquanto lia
        }

        _artLoading = null;
        _art = art;
        var we = Appearance.Wallpaper;
        if (string.Equals(we.Folder, folder, StringComparison.OrdinalIgnoreCase)
            && (we.ColorsFolder != folder || we.Colors != art.Colors))
        {
            // Guarda as cores para a próxima abertura já sair com o tema certo.
            App.Settings.Save(App.Settings.Current with
            {
                Appearance = Appearance with { Wallpaper = we with { ColorsFolder = folder, Colors = art.Colors } },
            });
        }

        ThemeManager.SetWallpaperColors(art.Colors);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static WallpaperArt SafeReadArt(string folder)
    {
        try
        {
            return ReadArt(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or InvalidOperationException or OutOfMemoryException)
        {
            return new WallpaperArt(folder, null, WallpaperColors.Fallback);
        }
    }

    /// <summary>Roda fora da interface. Nada é gravado em disco.</summary>
    public static WallpaperArt ReadArt(string folder)
    {
        var project = WallpaperLibrary.Read(folder, isOwn: false);
        BitmapSource? image = null;
        if (project is { Type: WallpaperType.Scene or WallpaperType.Application or WallpaperType.Unknown })
        {
            // A cena montada com todas as camadas; sem ela, a maior textura.
            var scene = SceneComposer.Compose(folder, Decode) ?? SceneArt.Load(folder);
            image = scene switch
            {
                { Bgra: { } bgra, Width: var w, Height: var h } => BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4),
                { Encoded: { } bytes } => FromBytes(bytes),
                _ => null,
            };
            image?.Freeze();
        }

        // As cores saem da arte grande ou, sem ela, da prévia.
        var sample = image ?? (project?.PreviewFile is { } preview && File.Exists(preview) ? Small(new Uri(preview)) : null);
        var words = project is null ? null : string.Join(' ', project.Tags.Prepend(project.Title));
        var colors = sample is null
            ? (project?.SchemeColor is { } scheme ? WallpaperTheme.FromAccent(scheme) : WallpaperColors.Fallback)
            : ColorsOf(sample, project?.SchemeColor, words);
        return new WallpaperArt(folder, image, colors);
    }

    /// <summary>PNG ou JPG de uma camada, em pixels BGRA. O arquivo vem de um desconhecido: confere o tamanho antes de abrir.</summary>
    private static SceneImage? Decode(byte[] bytes)
    {
        try
        {
            var decoder = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
            var frame = decoder.Frames[0];
            if ((long)frame.PixelWidth * frame.PixelHeight is 0 or > 100_000_000)
            {
                return null;
            }

            var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
            bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
            return new SceneImage(bgra.PixelWidth, bgra.PixelHeight, pixels, null);
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException or InvalidOperationException or FileFormatException or OverflowException)
        {
            return null;
        }
    }

    private static BitmapSource? FromBytes(byte[] bytes)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.StreamSource = new MemoryStream(bytes);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException or InvalidOperationException or FileFormatException)
        {
            return null;
        }
    }

    private static BitmapSource? Small(Uri file)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = file;
            bitmap.DecodePixelWidth = 256;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or ArgumentException or InvalidOperationException or FileFormatException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Reduz a imagem para uns 256 px, converte para BGRA e tira as cores.</summary>
    private static WallpaperColors ColorsOf(BitmapSource source, string? scheme, string? words)
    {
        var scale = Math.Min(1.0, 256.0 / Math.Max(1, source.PixelWidth));
        BitmapSource small = scale < 1 ? new TransformedBitmap(source, new ScaleTransform(scale, scale)) : source;
        var bgra = new FormatConvertedBitmap(small, PixelFormats.Bgra32, null, 0);
        var w = bgra.PixelWidth;
        var h = bgra.PixelHeight;
        var pixels = new byte[w * h * 4];
        bgra.CopyPixels(pixels, w * 4, 0);
        return WallpaperTheme.Extract(pixels, w, h, scheme, words);
    }

    private IReadOnlyList<WallpaperProject> ScanWallpapers()
    {
        try
        {
            var libraries = Libraries();
            _installDir = FindInstall(libraries);
            return WallpaperLibrary.Scan(libraries, _installDir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            return [];
        }
    }
}
