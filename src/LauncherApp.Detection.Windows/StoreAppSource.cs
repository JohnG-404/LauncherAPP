using LauncherApp.Core.Models;
using LauncherApp.Core.Sources;
using LauncherApp.Detection.Icons;
using LauncherApp.Detection.Store;
using Windows.ApplicationModel;
using Windows.Management.Deployment;

namespace LauncherApp.Detection.Windows;

/// <summary>Apps e jogos da Microsoft Store / Xbox, e os pacotes MSIX/AppX que o usuário instalou por fora dela.</summary>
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
                    Kind = XboxGame.KindOf(installPath),
                    Publisher = Safe(() => package.PublisherDisplayName),
                    Version = $"{package.Id.Version.Major}.{package.Id.Version.Minor}.{package.Id.Version.Build}.{package.Id.Version.Revision}",
                    InstallPath = installPath,
                    IconSource = AppLogo(installPath, app.AppUserModelId) ?? ResolveLogo(Safe(() => package.Logo?.LocalPath)),
                    LaunchUri = $@"shell:AppsFolder\{app.AppUserModelId}",
                    UninstallCommand = $"appx:{package.Id.FullName}",
                    OriginUri = SignatureOf(package) == PackageSignatureKind.Store ? $"ms-windows-store://pdp/?PFN={package.Id.FamilyName}" : null,
                    InstalledAt = Safe(() => (DateTimeOffset?)package.InstalledDate),
                });
            }
        }

        return entries;
    }

    private static bool IsUserApp(Package package) =>
        !package.IsFramework && !package.IsResourcePackage && !package.IsBundle
        // Developer e Enterprise vêm de um site ou da empresa. System é do Windows, e None não tem assinatura.
        && SignatureOf(package) is PackageSignatureKind.Store or PackageSignatureKind.Developer or PackageSignatureKind.Enterprise;

    private static PackageSignatureKind SignatureOf(Package package) => Safe(() => package.SignatureKind);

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

    /// <summary>
    /// O ícone da lista de apps (Square44x44Logo) na maior variante sem placa, lido do AppxManifest.xml.
    /// O logo do pacote (StoreLogo) é pequeno e vem com fundo colorido.
    /// </summary>
    private static string? AppLogo(string? installPath, string appUserModelId)
    {
        if (installPath is null)
        {
            return null;
        }

        try
        {
            var manifest = Path.Combine(installPath, "AppxManifest.xml");
            if (!File.Exists(manifest))
            {
                return null;
            }

            var appId = appUserModelId[(appUserModelId.IndexOf('!') + 1)..];
            var doc = System.Xml.Linq.XDocument.Load(manifest);
            var app = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "Application" && (string?)e.Attribute("Id") == appId);
            var declared = app?.Descendants().FirstOrDefault(e => e.Name.LocalName == "VisualElements")?.Attribute("Square44x44Logo")?.Value;
            if (string.IsNullOrWhiteSpace(declared))
            {
                return null;
            }

            var full = Path.Combine(installPath, declared.Replace('/', '\\'));
            var dir = Path.GetDirectoryName(full);
            if (dir is null || !Directory.Exists(dir))
            {
                return null;
            }

            var best = StoreLogoPicker.Pick(Directory.EnumerateFiles(dir).Select(Path.GetFileName).OfType<string>(), Path.GetFileName(full));
            return best is null ? null : Path.Combine(dir, best);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return null;
        }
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
