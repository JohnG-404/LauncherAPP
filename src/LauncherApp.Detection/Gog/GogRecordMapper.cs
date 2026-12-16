using LauncherApp.Core.Models;
using LauncherApp.Detection.Registry;

namespace LauncherApp.Detection.Gog;

/// <summary>Jogos do GOG, a partir de HKLM\SOFTWARE\WOW6432Node\GOG.com\Games\&lt;id&gt;.</summary>
public static class GogRecordMapper
{
    public static AppEntry? Map(RegistryRecord record)
    {
        var id = record.String("gameID") ?? record.KeyName;
        var name = record.String("gameName") ?? record.String("GAMENAME");
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        // Entradas de DLC apontam para o jogo-pai.
        var dependsOn = record.String("dependsOn");
        if (!string.IsNullOrWhiteSpace(dependsOn) && dependsOn != id)
        {
            return null;
        }

        var exe = record.String("exe")?.Trim('"');
        return new AppEntry
        {
            Source = AppSource.Gog,
            SourceId = id,
            Name = name.Trim(),
            Kind = AppKind.Game,
            Version = record.String("ver"),
            InstallPath = record.String("path")?.Trim('"'),
            ExePath = exe,
            IconSource = exe,
            LaunchUri = record.String("launchCommand"),
            UninstallCommand = record.String("uninstallCommand"),
            OriginUri = $"goggalaxy://openGameView/{id}",
        };
    }
}
