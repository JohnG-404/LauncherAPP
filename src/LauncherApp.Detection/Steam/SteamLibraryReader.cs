using System.Globalization;
using LauncherApp.Core.Models;
using LauncherApp.Detection.Vdf;

namespace LauncherApp.Detection.Steam;

/// <summary>Lê as bibliotecas da Steam e os jogos instalados em cada uma.</summary>
public static class SteamLibraryReader
{
    /// <summary>Itens da Steam que não são jogos nem programas do usuário.</summary>
    private static readonly HashSet<string> IgnoredAppIds = ["228980"]; // Steamworks Common Redistributables

    /// <summary>Programas vendidos na Steam. O manifesto não diz o que é jogo, então os mais comuns ficam nesta lista.</summary>
    private static readonly HashSet<string> Applications =
    [
        "431960", // Wallpaper Engine
        "404790", // Godot Engine
        "250820", // SteamVR
        "365670", // Blender
        "1905180", // OBS Studio
        "280680", // Krita
        "431730", // Aseprite
        "629520", // Soundpad
        "993090", // Lossless Scaling
        "227260", // DisplayFusion
        "1325860", // VTube Studio
        "1096900", // RPG Maker MZ
    ];

    private const int StateFullyInstalled = 4;

    /// <summary>Pastas de biblioteca listadas em steamapps\libraryfolders.vdf (formato novo e antigo).</summary>
    public static IReadOnlyList<string> ParseLibraryFolders(string vdfText)
    {
        var root = VdfParser.Parse(vdfText);
        var folders = root.Node("libraryfolders") ?? root.Node("LibraryFolders");
        if (folders is null)
        {
            return [];
        }

        var result = new List<string>();
        foreach (var (key, value) in folders.Children)
        {
            if (!int.TryParse(key, out _))
            {
                continue; // "TimeNextStatsReport", "ContentStatsID" no formato antigo
            }

            var path = value switch
            {
                VdfNode node => node.Value("path"),
                string text => text,
                _ => null,
            };

            if (!string.IsNullOrWhiteSpace(path))
            {
                result.Add(path);
            }
        }

        return result;
    }

    /// <summary>Converte um appmanifest_&lt;id&gt;.acf em item da biblioteca, ou null se não for algo para listar.</summary>
    public static AppEntry? ParseAppManifest(string acfText, string libraryPath)
    {
        var state = VdfParser.Parse(acfText).Node("AppState");
        var appId = state?.Value("appid");
        var name = state?.Value("name");
        if (state is null || string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(name) || IgnoredAppIds.Contains(appId))
        {
            return null;
        }

        if (int.TryParse(state.Value("StateFlags"), out var flags) && (flags & StateFullyInstalled) == 0)
        {
            return null; // download em andamento ou desinstalado
        }

        var installDir = state.Value("installdir");
        return new AppEntry
        {
            Source = AppSource.Steam,
            SourceId = appId,
            Name = name.Trim(),
            Kind = Applications.Contains(appId) ? AppKind.App : AppKind.Game,
            InstallPath = string.IsNullOrWhiteSpace(installDir) ? null : Path.Combine(libraryPath, "steamapps", "common", installDir),
            LaunchUri = $"steam://rungameid/{appId}",
            UninstallCommand = $"steam://uninstall/{appId}",
            OriginUri = $"steam://nav/games/details/{appId}",
            SizeBytes = long.TryParse(state.Value("SizeOnDisk"), out var size) && size > 0 ? size : null,
            InstalledAt = long.TryParse(state.Value("LastUpdated"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var unix) && unix > 0
                ? DateTimeOffset.FromUnixTimeSeconds(unix)
                : null,
        };
    }

    /// <summary>A pasta da Steam e as outras bibliotecas listadas no libraryfolders.vdf, sem repetir.</summary>
    public static IReadOnlyList<string> Libraries(string steamPath)
    {
        var libraries = new List<string> { steamPath };
        var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
        {
            libraries.AddRange(ParseLibraryFolders(File.ReadAllText(vdf)));
        }

        return libraries.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Antes disto a data é um marcador: a Steam grava 86400 quando não sabe quando foi.</summary>
    private const long FirstRealDate = 1_000_000_000;

    /// <summary>A última vez que cada jogo foi aberto pela Steam, em qualquer conta usada neste PC.</summary>
    private static Dictionary<string, DateTimeOffset> ReadLastUsed(string steamPath)
    {
        var result = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        try
        {
            var userData = Path.Combine(steamPath, "userdata");
            if (!Directory.Exists(userData))
            {
                return result;
            }

            foreach (var account in Directory.EnumerateDirectories(userData))
            {
                foreach (var (id, at) in ReadAccount(Path.Combine(account, "config", "localconfig.vdf")))
                {
                    if (!result.TryGetValue(id, out var other) || at > other)
                    {
                        result[id] = at;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // sem as datas, os jogos continuam na lista
        }

        return result;
    }

    private static List<(string Id, DateTimeOffset At)> ReadAccount(string file)
    {
        try
        {
            var apps = File.Exists(file)
                ? VdfParser.Parse(File.ReadAllText(file)).Node("UserLocalConfigStore")?.Node("Software")?.Node("Valve")?.Node("Steam")?.Node("apps")
                : null;
            return (apps?.Children ?? [])
                .Select(a => (a.Key, Time: long.TryParse((a.Value as VdfNode)?.Value("LastPlayed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var unix) ? unix : 0))
                .Where(a => a.Time is >= FirstRealDate and < 253_402_300_800)
                .Select(a => (a.Key, DateTimeOffset.FromUnixTimeSeconds(a.Time)))
                .ToList();
        }
        catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
        {
            return []; // a Steam pode estar gravando o arquivo bem agora
        }
    }

    /// <summary>Lê todas as bibliotecas a partir da pasta da Steam.</summary>
    public static IReadOnlyList<AppEntry> ReadInstalledGames(string steamPath)
    {
        var libraries = Libraries(steamPath);
        var games = new List<AppEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var library in libraries)
        {
            var steamapps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamapps))
            {
                continue; // disco externo desconectado
            }

            foreach (var manifest in Directory.EnumerateFiles(steamapps, "appmanifest_*.acf"))
            {
                try
                {
                    if (ParseAppManifest(File.ReadAllText(manifest), library) is { } entry && seen.Add(entry.SourceId))
                    {
                        games.Add(entry);
                    }
                }
                catch (Exception ex) when (ex is FormatException or IOException or UnauthorizedAccessException)
                {
                    // Um manifesto corrompido não impede a leitura dos outros.
                }
            }
        }

        var used = ReadLastUsed(steamPath);
        return games.Select(g => used.TryGetValue(g.SourceId, out var at) ? g with { LastUsed = at } : g).ToList();
    }
}
