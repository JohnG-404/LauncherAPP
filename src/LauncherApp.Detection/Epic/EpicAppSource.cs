using LauncherApp.Core.Models;
using LauncherApp.Core.Sources;

namespace LauncherApp.Detection.Epic;

public sealed class EpicAppSource(string manifestsDir) : IAppSource
{
    public static string DefaultManifestsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");

    public AppSource Source => AppSource.Epic;

    public bool IsAvailable() => Directory.Exists(manifestsDir);

    public Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(EpicManifestReader.ReadManifests(manifestsDir));
}
