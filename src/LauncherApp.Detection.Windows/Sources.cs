using LauncherApp.Core.Models;
using LauncherApp.Core.Sources;
using LauncherApp.Detection.Epic;
using LauncherApp.Detection.Gog;
using LauncherApp.Detection.Launchers;
using LauncherApp.Detection.Registry;
using LauncherApp.Detection.Steam;
using Microsoft.Win32;

namespace LauncherApp.Detection.Windows;

/// <summary>Programas da lista "Aplicativos instalados" do Windows (chaves Uninstall do registro).</summary>
public sealed class RegistryAppSource : IAppSource
{
    public AppSource Source => AppSource.Registry;

    public bool IsAvailable() => true;

    public Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default)
    {
        var found = RegistryReader.ReadUninstallEntries()
            .Where(r => LauncherGames.Classify(r) is null) // jogos de launchers têm origem própria
            .Select(UninstallEntryMapper.Map)
            .OfType<AppEntry>()
            .ToList();
        var entries = UninstallEntryMapper.FillInstallPaths(found).Select(FillExecutable).ToList();
        return Task.FromResult(UninstallEntryMapper.LinkAdobeLauncher(entries));
    }

    /// <summary>
    /// Sem ícone ou sem programa no registro (o ícone do Docker Desktop é o do instalador): procura o executável na pasta de
    /// instalação (e em "bin").
    /// </summary>
    internal static AppEntry FillExecutable(AppEntry entry)
    {
        var hasIcon = entry.IconSource is not null && File.Exists(entry.IconSource);
        var opens = entry.ExePath is not null || entry.LaunchUri is not null || entry.Kind == AppKind.Component || ExeGuesser.IsComponentName(entry.Name);
        if ((hasIcon && opens) || entry.InstallPath is not { } dir)
        {
            return entry;
        }

        try
        {
            if (!Directory.Exists(dir))
            {
                return entry;
            }

            var exes = Directory.EnumerateFiles(dir, "*.exe").ToList();
            var bin = Path.Combine(dir, "bin");
            if (Directory.Exists(bin))
            {
                exes.AddRange(Directory.EnumerateFiles(bin, "*.exe"));
            }

            return ExeGuesser.Pick(exes, entry.Name) is not { } pick ? entry
                : entry with { IconSource = hasIcon ? entry.IconSource : pick.Path, ExePath = entry.ExePath ?? (pick.NameMatches && !opens ? pick.Path : null) };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return entry;
        }
    }
}

/// <summary>Jogos de um launcher sem biblioteca legível (Ubisoft, EA, Battle.net, Riot), pelas entradas de desinstalação.</summary>
public sealed class LauncherAppSource(AppSource source) : IAppSource
{
    public AppSource Source => source;

    public bool IsAvailable() => true;

    public Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default)
    {
        var all = RegistryReader.ReadUninstallEntries();
        IReadOnlyList<AppEntry> entries = all
            .Where(r => LauncherGames.Classify(r) == source)
            .Select(r => UninstallEntryMapper.Map(r) is { } e ? LauncherGames.Apply(r, e, all) : null)
            .OfType<AppEntry>()
            .Select(RegistryAppSource.FillExecutable)
            .ToList();
        return Task.FromResult(entries);
    }
}

public sealed class GogAppSource : IAppSource
{
    private const string GamesPath = @"SOFTWARE\WOW6432Node\GOG.com\Games";

    public AppSource Source => AppSource.Gog;

    public bool IsAvailable() => Read().Count > 0;

    public Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<AppEntry> entries = Read().Select(GogRecordMapper.Map).OfType<AppEntry>().ToList();
        return Task.FromResult(entries);
    }

    private static IReadOnlyList<RegistryRecord> Read() =>
        RegistryReader.ReadSubKeys(RegistryHive.LocalMachine, RegistryView.Registry64, GamesPath);
}

public static class SteamLocator
{
    /// <summary>Pasta da Steam: primeiro do usuário (HKCU), depois da máquina.</summary>
    public static string? FindSteamPath()
    {
        var path = RegistryReader.ReadString(RegistryHive.CurrentUser, RegistryView.Default, @"Software\Valve\Steam", "SteamPath")
            ?? RegistryReader.ReadString(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Valve\Steam", "InstallPath")
            ?? RegistryReader.ReadString(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
        return path?.Replace('/', '\\');
    }
}

public static class DefaultSources
{
    /// <summary>Todas as origens, na ordem em que aparecem nas configurações.</summary>
    public static IReadOnlyList<IAppSource> Create() =>
    [
        new RegistryAppSource(),
        new StartMenuAppSource(),
        new SteamAppSource(SteamLocator.FindSteamPath),
        new EpicAppSource(EpicAppSource.DefaultManifestsDir),
        new GogAppSource(),
        new StoreAppSource(),
        new LauncherAppSource(AppSource.Ubisoft),
        new LauncherAppSource(AppSource.EA),
        new LauncherAppSource(AppSource.BattleNet),
        new LauncherAppSource(AppSource.Riot),
    ];
}
