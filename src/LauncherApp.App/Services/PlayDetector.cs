using System.Collections.Concurrent;
using System.Windows.Threading;
using LauncherApp.App.ViewModels;
using LauncherApp.Core.Models;
using LauncherApp.Detection.Launchers;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.Services;

/// <summary>
/// Percebe os jogos abertos por fora do app (pela Steam, por um atalho...) e passa cada um para o <see cref="PlayTracker"/>
/// contar o tempo. Só olha o caminho dos programas abertos, e nada sai do computador.
/// </summary>
public sealed class PlayDetector : IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(10) };

    /// <summary>As pastas de cada jogo já resolvidas: olhar o disco a cada passada acordaria um HD parado.</summary>
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> _folders = new(StringComparer.OrdinalIgnoreCase);

    private IReadOnlySet<string> _seen = new HashSet<string>();
    private bool _looking;

    public PlayDetector() => _timer.Tick += async (_, _) => await LookAsync();

    /// <summary>Chamado depois que as partidas da última abertura foram retomadas.</summary>
    public void Start() => _timer.Start();

    public void Dispose() => _timer.Stop();

    private async Task LookAsync()
    {
        if (_looking || !App.Settings.Current.TrackOutside)
        {
            return;
        }

        _looking = true;
        try
        {
            var games = LibraryStore.Instance.Items.Concat(LibraryStore.Instance.HiddenItems)
                .Where(i => i.IsGame && !RunningGames.IsLauncher(i.Item.Entry) && !PlayTracker.IsWatching(i.Key) && PlayTracker.FolderOf(i) is not null)
                .ToDictionary(i => i.Key, StringComparer.Ordinal);
            var running = games.Count == 0 ? new HashSet<string>() : await Task.Run(() => Running(games.Values));

            // Duas vezes seguidas: um programa que só abre e fecha, como um atualizador, não é uma partida.
            foreach (var key in running.Where(_seen.Contains))
            {
                PlayTracker.TrackRunning(games[key]);
            }

            _seen = running;
        }
        finally
        {
            _looking = false;
        }
    }

    private IReadOnlySet<string> Running(IEnumerable<AppItemViewModel> games) => RunningGames.Find(
        games.Select(g => new GameFolders(g.Key, g.Item.Entry.Name, FoldersOf(g))).ToList(),
        ProcessPaths.All());

    private IReadOnlyList<string> FoldersOf(AppItemViewModel game) =>
        _folders.GetOrAdd(PlayTracker.FolderOf(game)!, folder => game.Source == AppSource.MicrosoftStore ? ProcessPaths.FoldersOf(folder) : [folder]);
}
