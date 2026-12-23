using LauncherApp.Core.Models;
using LauncherApp.Detection.Epic;

namespace LauncherApp.Tests;

public class EpicTests
{
    private const string Fortnite = """
        {
          "FormatVersion": 0,
          "bIsIncompleteInstall": false,
          "LaunchExecutable": "FortniteGame/Binaries/Win64/FortniteLauncher.exe",
          "DisplayName": "Fortnite",
          "InstallLocation": "C:\\Program Files\\Epic Games\\Fortnite",
          "InstallSize": 32000000000,
          "AppName": "Fortnite",
          "CatalogNamespace": "fn",
          "CatalogItemId": "4fe75bbc5a674f4f9b356b5c90567da5",
          "AppVersionString": "++Fortnite+Release-33.00",
          "MainGameAppName": "Fortnite",
          "AppCategories": ["public", "games", "applications"],
        }
        """;

    [Fact]
    public void Maps_game_manifest_with_launch_uri()
    {
        var entry = EpicManifestReader.ParseManifest(Fortnite)!;

        Assert.Equal(AppSource.Epic, entry.Source);
        Assert.Equal("Fortnite", entry.SourceId);
        Assert.Equal(AppKind.Game, entry.Kind);
        Assert.Equal("com.epicgames.launcher://apps/fn%3A4fe75bbc5a674f4f9b356b5c90567da5%3AFortnite?action=launch&silent=true", entry.LaunchUri);
        Assert.Equal(32000000000, entry.SizeBytes);
        Assert.EndsWith("FortniteLauncher.exe", entry.ExePath);
    }

    [Fact]
    public void Treats_engine_tools_as_apps()
    {
        var unreal = Fortnite.Replace("\"public\", \"games\", \"applications\"", "\"public\", \"applications\"");
        Assert.Equal(AppKind.App, EpicManifestReader.ParseManifest(unreal)!.Kind);
    }

    [Fact]
    public void Treats_the_unreal_engine_catalog_as_apps()
    {
        Assert.Equal(AppKind.App, EpicManifestReader.ParseManifest(Fortnite.Replace("\"CatalogNamespace\": \"fn\"", "\"CatalogNamespace\": \"ue\""))!.Kind);
    }

    [Fact]
    public void Skips_dlc_and_incomplete_installs()
    {
        Assert.Null(EpicManifestReader.ParseManifest(Fortnite.Replace("\"MainGameAppName\": \"Fortnite\"", "\"MainGameAppName\": \"OutroJogo\"")));
        Assert.Null(EpicManifestReader.ParseManifest(Fortnite.Replace("\"bIsIncompleteInstall\": false", "\"bIsIncompleteInstall\": true")));
    }

    [Fact]
    public void Reads_folder_and_ignores_broken_files()
    {
        using var temp = new TempDir();
        var dir = temp.Create("Manifests");
        File.WriteAllText(Path.Combine(dir, "a.item"), Fortnite);
        File.WriteAllText(Path.Combine(dir, "b.item"), "{ quebrado");
        File.WriteAllText(Path.Combine(dir, "c.txt"), Fortnite);

        Assert.Single(EpicManifestReader.ReadManifests(dir));
    }
}
