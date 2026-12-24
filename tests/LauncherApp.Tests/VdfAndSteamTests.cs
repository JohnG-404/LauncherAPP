using LauncherApp.Core.Models;
using LauncherApp.Detection.Steam;
using LauncherApp.Detection.Vdf;

namespace LauncherApp.Tests;

public class VdfAndSteamTests
{
    private const string NewLibraryFolders = """
        "libraryfolders"
        {
            "0"
            {
                "path"      "C:\\Program Files (x86)\\Steam"
                "label"     ""
                "apps"
                {
                    "228980"  "123"
                    "730"     "456"
                }
            }
            "1"
            {
                "path"      "D:\\SteamLibrary"
            }
        }
        """;

    private const string OldLibraryFolders = """
        "LibraryFolders"
        {
            "TimeNextStatsReport"  "1700000000"
            "ContentStatsID"       "-123"
            "1"                    "E:\\Jogos\\Steam"
        }
        """;

    private const string Cs2Manifest = """
        "AppState"
        {
            "appid"        "730"
            "name"         "Counter-Strike 2"
            "StateFlags"   "4"
            "installdir"   "Counter-Strike Global Offensive"
            "LastUpdated"  "1700000000"
            "SizeOnDisk"   "35866345472"
        }
        """;

    [Fact]
    public void Parses_nested_nodes_escapes_and_comments()
    {
        var root = VdfParser.Parse("""
            // comentário
            "a" { "b" "x\\y" "c" { "d" "1" } unquoted value }
            """);

        Assert.Equal(@"x\y", root.Node("a")!.Value("b"));
        Assert.Equal("1", root.Node("a")!.Node("c")!.Value("d"));
        Assert.Equal("value", root.Node("a")!.Value("unquoted"));
    }

    [Fact]
    public void Rejects_unbalanced_braces()
    {
        Assert.Throws<FormatException>(() => VdfParser.Parse("\"a\" { \"b\" \"c\""));
    }

    [Fact]
    public void Reads_library_folders_in_new_format()
    {
        Assert.Equal([@"C:\Program Files (x86)\Steam", @"D:\SteamLibrary"], SteamLibraryReader.ParseLibraryFolders(NewLibraryFolders));
    }

    [Fact]
    public void Reads_library_folders_in_old_format()
    {
        Assert.Equal([@"E:\Jogos\Steam"], SteamLibraryReader.ParseLibraryFolders(OldLibraryFolders));
    }

    [Fact]
    public void Maps_app_manifest_to_game_with_steam_links()
    {
        var entry = SteamLibraryReader.ParseAppManifest(Cs2Manifest, "/lib")!;

        Assert.Equal(AppSource.Steam, entry.Source);
        Assert.Equal("730", entry.SourceId);
        Assert.Equal("Counter-Strike 2", entry.Name);
        Assert.Equal(AppKind.Game, entry.Kind);
        Assert.Equal("steam://rungameid/730", entry.LaunchUri);
        Assert.Equal("steam://uninstall/730", entry.UninstallCommand);
        Assert.Equal(35866345472, entry.SizeBytes);
        Assert.Equal(Path.Combine("/lib", "steamapps", "common", "Counter-Strike Global Offensive"), entry.InstallPath);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), entry.InstalledAt);
    }

    [Fact]
    public void Known_steam_software_is_an_app()
    {
        Assert.Equal(AppKind.App, SteamLibraryReader.ParseAppManifest(Cs2Manifest.Replace("\"730\"", "\"431960\""), "/lib")!.Kind);
    }

    [Fact]
    public void Skips_redistributables_and_unfinished_downloads()
    {
        Assert.Null(SteamLibraryReader.ParseAppManifest(Cs2Manifest.Replace("\"730\"", "\"228980\""), "/lib"));
        Assert.Null(SteamLibraryReader.ParseAppManifest(Cs2Manifest.Replace("\"StateFlags\"   \"4\"", "\"StateFlags\"   \"1026\""), "/lib"));
    }

    [Fact]
    public void Reads_games_from_every_library_on_disk()
    {
        using var temp = new TempDir();
        var main = temp.Create("Steam", "steamapps");
        var second = temp.Create("Lib2", "steamapps");
        File.WriteAllText(Path.Combine(main, "libraryfolders.vdf"),
            $"\"libraryfolders\" {{ \"0\" {{ \"path\" \"{Escape(Path.GetDirectoryName(main)!)}\" }} \"1\" {{ \"path\" \"{Escape(Path.GetDirectoryName(second)!)}\" }} \"2\" {{ \"path\" \"/nao/existe\" }} }}");
        File.WriteAllText(Path.Combine(main, "appmanifest_730.acf"), Cs2Manifest);
        File.WriteAllText(Path.Combine(second, "appmanifest_570.acf"), Cs2Manifest.Replace("730", "570").Replace("Counter-Strike 2", "Dota 2"));
        File.WriteAllText(Path.Combine(second, "appmanifest_999.acf"), "\"AppState\" { quebrado");

        var games = SteamLibraryReader.ReadInstalledGames(Path.GetDirectoryName(main)!);

        Assert.Equal(["Counter-Strike 2", "Dota 2"], games.Select(g => g.Name).Order());
    }

    [Fact]
    public void Last_use_comes_from_the_steam_accounts_on_this_pc()
    {
        using var temp = new TempDir();
        var apps = temp.Create("steamapps");
        foreach (var id in new[] { "730", "570", "400", "10" })
        {
            File.WriteAllText(Path.Combine(apps, $"appmanifest_{id}.acf"), Cs2Manifest.Replace("730", id));
        }

        void Account(string id, string content) => File.WriteAllText(Path.Combine(temp.Create("userdata", id, "config"), "localconfig.vdf"), content);
        string Config(string games) => $"\"UserLocalConfigStore\" {{ \"Software\" {{ \"Valve\" {{ \"Steam\" {{ \"apps\" {{ {games} }} }} }} }} }}";
        Account("1", Config("\"730\" { \"LastPlayed\" \"1700000000\" \"Playtime\" \"90\" } \"400\" { \"LastPlayed\" \"86400\" }"));
        Account("2", Config("\"730\" { \"LastPlayed\" \"1750000000\" } \"570\" { \"LastPlayed\" \"1600000000\" } \"10\" { \"Playtime\" \"5\" }"));
        Account("3", "\"UserLocalConfigStore\" { quebrado");
        temp.Create("userdata", "4");

        var used = SteamLibraryReader.ReadInstalledGames(temp.Path).ToDictionary(g => g.SourceId, g => g.LastUsed?.ToUnixTimeSeconds());

        Assert.Equal(1750000000, used["730"]);
        Assert.Equal(1600000000, used["570"]);
        Assert.Null(used["400"]); // a Steam grava 86400 quando não sabe a data
        Assert.Null(used["10"]);
    }

    private static string Escape(string path) => path.Replace("\\", "\\\\");
}
