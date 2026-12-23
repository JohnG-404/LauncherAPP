using LauncherApp.Core.Models;
using LauncherApp.Detection.Covers;
using LauncherApp.Detection.Registry;

namespace LauncherApp.Detection.Launchers;

/// <summary>Um jogo da biblioteca e as pastas de onde ele roda.</summary>
public sealed record GameFolders(string Key, string Name, IReadOnlyList<string> Folders);

/// <summary>Descobre, pelos programas abertos, quais jogos da biblioteca estão rodando.</summary>
public static class RunningGames
{
    /// <summary>Launchers ficam em Jogos, mas passam o dia abertos na bandeja: não são uma partida.</summary>
    public static bool IsLauncher(AppEntry entry) => LauncherCovers.Find(entry.Name) is not null;

    /// <param name="paths">Caminho do executável de cada programa aberto.</param>
    /// <returns>A chave dos jogos abertos. Um programa conta só para o jogo da pasta mais específica.</returns>
    public static IReadOnlySet<string> Find(IReadOnlyList<GameFolders> games, IEnumerable<string> paths)
    {
        var folders = games
            .SelectMany(g => g.Folders.Select(f => (Game: g, Prefix: f.Replace('/', '\\').TrimEnd('\\') + "\\")))
            .OrderByDescending(f => f.Prefix.Length)
            .ToList();
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in paths)
        {
            var game = folders.Find(f => path.StartsWith(f.Prefix, StringComparison.OrdinalIgnoreCase)).Game;
            if (game is not null && ExeGuesser.IsMainOf(path, game.Name))
            {
                found.Add(game.Key);
            }
        }

        return found;
    }
}
