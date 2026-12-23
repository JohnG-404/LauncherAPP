using System.IO;
using System.Windows;
using System.Windows.Threading;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Detection.Epic;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.Services;

/// <summary>
/// Mantém a biblioteca em dia com o app parado na bandeja: escaneia quando a Steam, a Epic ou a Microsoft Store instala
/// ou remove algo, quando o usuário volta para a janela e de tempos em tempos (veja <see cref="RescanSchedule"/>).
/// Espera o jogo fechar para não disputar o disco com ele.
/// </summary>
public sealed class LibraryWatcher : IDisposable
{
    private readonly RescanSchedule _schedule = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly List<IDisposable> _watchers = [];
    private DateTimeOffset? _lastScan;
    private Func<bool> _onScreen = () => true;
    private bool _disposed;

    public LibraryWatcher()
    {
        // Conta do início de cada escaneamento, com ou sem erro: um disco com problema não vira um escaneamento atrás do outro.
        LibraryStore.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LibraryStore.IsScanning) && LibraryStore.Instance.IsScanning)
            {
                _lastScan = DateTimeOffset.Now;
                _schedule.Scanned();
            }
        };
        _timer.Tick += (_, _) =>
        {
            if (_schedule.IsDue(DateTimeOffset.Now, _lastScan, _onScreen()))
            {
                Rescan();
            }
        };
    }

    public async void Start(Func<bool> onScreen)
    {
        _onScreen = onScreen;
        _timer.Start();
        var watchers = await Task.Run(Watch);
        if (_disposed)
        {
            watchers.ForEach(w => w.Dispose());
            return;
        }

        _watchers.AddRange(watchers);
    }

    public void WindowActivated()
    {
        if (_schedule.IsDueOnFocus(DateTimeOffset.Now, _lastScan))
        {
            Rescan();
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _timer.Stop();
        _watchers.ForEach(w => w.Dispose());
        _watchers.Clear();
    }

    private static void Rescan()
    {
        if (!LibraryStore.Instance.IsScanning && !MediaService.Instance.IsGameRunning)
        {
            _ = LibraryStore.Instance.RescanAsync();
        }
    }

    private List<IDisposable> Watch()
    {
        var watchers = new List<IDisposable>();

        // Só a pasta principal da Steam: o libraryfolders.vdf dela lista os jogos de todas as bibliotecas, e vigiar uma
        // pasta num HD externo impediria o Windows de ejetá-lo.
        if (SteamLocator.FindSteamPath() is { } steam)
        {
            Add(AppSource.Steam, Path.Combine(steam, "steamapps"), "appmanifest_*.acf", "libraryfolders.vdf");
        }

        Add(AppSource.Epic, EpicAppSource.DefaultManifestsDir, "*.item");
        if (StorePackageWatcher.TryStart(() => Changed(AppSource.MicrosoftStore)) is { } store)
        {
            watchers.Add(store);
        }

        return watchers;

        void Add(AppSource source, string folder, params string[] filters)
        {
            try
            {
                if (!Directory.Exists(folder))
                {
                    return;
                }

                var watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
                foreach (var filter in filters)
                {
                    watcher.Filters.Add(filter);
                }

                watcher.Created += (_, _) => Changed(source);
                watcher.Changed += (_, _) => Changed(source);
                watcher.Deleted += (_, _) => Changed(source);
                watcher.Renamed += (_, _) => Changed(source);
                watcher.EnableRaisingEvents = true;
                watchers.Add(watcher);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                // sem acesso à pasta: ficam os outros momentos de escanear
            }
        }
    }

    /// <summary>Chega de outra thread.</summary>
    private void Changed(AppSource source) => Application.Current?.Dispatcher.BeginInvoke(() =>
    {
        if (!App.Settings.Current.DisabledSources.Contains(source))
        {
            _schedule.Changed(DateTimeOffset.Now);
        }
    });
}
