using LauncherApp.Core.Models;
using LauncherApp.Core.Sources;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace LauncherApp.Detection.Windows;

/// <summary>Apps e jogos instalados pela Microsoft Store / Xbox (pacotes MSIX/AppX do usuário).</summary>
public sealed class StoreAppSource : IAppSource
{
    public AppSource Source => AppSource.MicrosoftStore;

    public bool IsAvailable() => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763);

    public async Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default)
    {
        var manager = new PackageManager();
        var entries = new List<AppEntry>();

        foreach (var package in manager.FindPackagesForUser(string.Empty))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsUserApp(package))
            {
                continue;
            }

            IReadOnlyList<global::Windows.ApplicationModel.Core.AppListEntry> apps;
            try
            {
                apps = await package.GetAppListEntriesAsync();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                continue;
            }

            foreach (var app in apps)
            {
                var name = app.DisplayInfo?.DisplayName;
                if (string.IsNullOrWhiteSpace(name) || name.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var installPath = SafeInstallPath(package);
                entries.Add(new AppEntry
                {
                    Source = AppSource.MicrosoftStore,
                    SourceId = app.AppUserModelId,
                    Name = name.Trim(),
                    Kind = AppKind.App,
                    Publisher = Safe(() => package.PublisherDisplayName),
                    Version = $"{package.Id.Version.Major}.{package.Id.Version.Minor}.{package.Id.Version.Build}.{package.Id.Version.Revision}",
                    InstallPath = installPath,
                    IconSource = ResolveLogo(Safe(() => package.Logo?.LocalPath)),
                    LaunchUri = $@"shell:AppsFolder\{app.AppUserModelId}",
                    UninstallCommand = $"appx:{package.Id.FullName}",
                    OriginUri = $"ms-windows-store://pdp/?PFN={package.Id.FamilyName}",
                    InstalledAt = Safe(() => (DateTimeOffset?)package.InstalledDate),
                });
            }
        }

        return entries;
    }

    private static bool IsUserApp(Package package) =>
        !package.IsFramework && !package.IsResourcePackage && !package.IsBundle
        && Safe(() => package.SignatureKind) == PackageSignatureKind.Store;

    private static string? SafeInstallPath(Package package) => Safe(() => package.InstalledLocation?.Path);

    /// <summary>O logo declarado (StoreLogo.png) costuma existir só em variantes como StoreLogo.scale-200.png.</summary>
    private static string? ResolveLogo(string? path)
    {
        if (path is null)
        {
            return null;
        }

        if (File.Exists(path))
        {
            return path;
        }

        var dir = Path.GetDirectoryName(path);
        if (dir is null || !Directory.Exists(dir))
        {
            return null;
        }

        var stem = Path.GetFileNameWithoutExtension(path);
        return Directory.EnumerateFiles(dir, stem + ".*" + Path.GetExtension(path))
            .OrderByDescending(f => f.Contains("scale-200", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(f => f.Length)
            .FirstOrDefault();
    }

    private static T? Safe<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Runtime.InteropServices.COMException or FileNotFoundException or InvalidOperationException)
        {
            return default;
        }
    }
}
