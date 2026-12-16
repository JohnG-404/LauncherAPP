using LauncherApp.Core.Models;
using LauncherApp.Core.Sources;

namespace LauncherApp.Detection.Steam;

/// <summary>Jogos da Steam. A pasta da Steam vem de fora (no Windows, do registro).</summary>
public sealed class SteamAppSource(Func<string?> steamPathProvider) : IAppSource
{
    public AppSource Source => AppSource.Steam;

    public bool IsAvailable() => steamPathProvider() is { } path && Directory.Exists(path);

    public Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(steamPathProvider() is { } path ? SteamLibraryReader.ReadInstalledGames(path) : (IReadOnlyList<AppEntry>)[]);
}
