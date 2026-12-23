using LauncherApp.Core.Actions;
using LauncherApp.Core.Models;
using LauncherApp.Detection.Launchers;
using LauncherApp.Detection.Registry;

namespace LauncherApp.Tests;

public class LauncherGamesTests
{
    private static AppEntry Apply(RegistryRecord record, params RegistryRecord[] others)
    {
        var all = others.Append(record).ToList();
        var entry = UninstallEntryMapper.Map(record);
        Assert.NotNull(entry);
        var result = LauncherGames.Apply(record, entry!, all);
        Assert.NotNull(result);
        return result!;
    }

    [Fact]
    public void Ubisoft_game_from_uplay_install_key()
    {
        var record = RegistryRecord.Of("Uplay Install 635",
            ("DisplayName", "Assassin's Creed Origins"),
            ("InstallLocation", @"C:\Games\ACO\"),
            ("UninstallString", "\"C:\\Program Files (x86)\\Ubisoft\\Ubisoft Game Launcher\\upc.exe\" uplay://uninstall/635"));

        Assert.Equal(AppSource.Ubisoft, LauncherGames.Classify(record));
        var game = Apply(record);
        Assert.Equal("635", game.SourceId);
        Assert.Equal(AppKind.Game, game.Kind);
        Assert.Equal("uplay://launch/635/0", game.LaunchUri);
        Assert.EndsWith("upc.exe", game.OriginUri);
        Assert.Equal("uplay://launch/635/0", LaunchPlan.Open(game)!.FileName);
    }

    [Fact]
    public void BattleNet_game_launches_through_battlenet_exe()
    {
        var bnet = RegistryRecord.Of("Battle.net", ("DisplayName", "Battle.net"), ("InstallLocation", @"C:\Program Files (x86)\Battle.net"),
            ("UninstallString", "\"C:\\ProgramData\\Battle.net\\Agent\\Blizzard Uninstaller.exe\" --lang=enUS --uid=battle.net --displayname=\"Battle.net\""));
        var wow = RegistryRecord.Of("World of Warcraft", ("DisplayName", "World of Warcraft"), ("InstallLocation", @"C:\Games\World of Warcraft"),
            ("UninstallString", "\"C:\\ProgramData\\Battle.net\\Agent\\Blizzard Uninstaller.exe\" --lang=enUS --uid=wow --displayname=\"World of Warcraft\""));

        Assert.Equal(AppSource.BattleNet, LauncherGames.Classify(wow));
        var game = Apply(wow, bnet);
        Assert.Equal("wow", game.SourceId);
        Assert.Equal("battlenet://WoW", game.OriginUri);
        var open = LaunchPlan.Open(game)!;
        Assert.Equal(@"C:\Program Files (x86)\Battle.net\Battle.net.exe", open.FileName);
        Assert.Equal("--exec=\"launch WoW\"", open.Arguments);
    }

    [Fact]
    public void Riot_game_and_client_is_not_a_game()
    {
        var valorant = RegistryRecord.Of("Riot Game valorant.live", ("DisplayName", "VALORANT"), ("InstallLocation", @"C:\Riot Games\VALORANT\live"),
            ("UninstallString", "\"C:\\Riot Games\\Riot Client\\RiotClientServices.exe\" --uninstall-product=valorant --uninstall-patchline=live"));
        var client = RegistryRecord.Of("Riot Game Riot_Client.", ("DisplayName", "Riot Client"),
            ("UninstallString", "\"C:\\Riot Games\\Riot Client\\RiotClientServices.exe\" --uninstall-product=riot_client --uninstall-patchline=live"));

        Assert.Null(LauncherGames.Classify(client));
        var game = Apply(valorant);
        Assert.Equal("valorant.live", game.SourceId);
        var open = LaunchPlan.Open(game)!;
        Assert.Equal(@"C:\Riot Games\Riot Client\RiotClientServices.exe", open.FileName);
        Assert.Equal("--launch-product=valorant --launch-patchline=live", open.Arguments);
    }

    [Fact]
    public void EA_game_opens_in_ea_app()
    {
        var eaApp = RegistryRecord.Of("{EA-APP}", ("DisplayName", "EA app"), ("InstallLocation", @"C:\Program Files\Electronic Arts\EA Desktop\EA Desktop\"));
        var game = RegistryRecord.Of("{A1B2}", ("DisplayName", "Apex Legends"), ("InstallLocation", @"C:\Games\Apex"),
            ("UninstallString", "\"C:\\Program Files\\Common Files\\EAInstaller\\Apex\\Cleanup.exe\" uninstall_game -autologging"));

        Assert.Equal(AppSource.EA, LauncherGames.Classify(game));
        var entry = Apply(game, eaApp);
        Assert.Equal(AppKind.Game, entry.Kind);
        Assert.Equal(@"C:\Program Files\Electronic Arts\EA Desktop\EA Desktop\EADesktop.exe", entry.OriginUri);
    }

    [Fact]
    public void Ordinary_program_is_not_a_launcher_game()
    {
        var record = RegistryRecord.Of("7-Zip", ("DisplayName", "7-Zip"), ("UninstallString", @"C:\Program Files\7-Zip\Uninstall.exe"));
        Assert.Null(LauncherGames.Classify(record));
    }

    [Theory]
    [InlineData("x --uid=wow --lang=enUS", "--uid", "wow")]
    [InlineData("x --displayname=\"World of Warcraft\"", "--displayname", "World of Warcraft")]
    [InlineData("x --uid wow", "--uid", "wow")]
    [InlineData("x --lang=enUS", "--uid", null)]
    public void Reads_arguments(string commandLine, string name, string? expected) =>
        Assert.Equal(expected, LauncherGames.Arg(commandLine, name));
}

public class CoverSourcesTests
{
    [Fact]
    public void Finds_steam_cached_cover_in_old_and_new_layout()
    {
        using var temp = new TempDir();
        var cache = Path.Combine(temp.Path, "appcache", "librarycache");
        Directory.CreateDirectory(Path.Combine(cache, "570", "abc123"));
        File.WriteAllText(Path.Combine(cache, "440_library_600x900.jpg"), "x");
        File.WriteAllText(Path.Combine(cache, "570", "abc123", "library_600x900.jpg"), "x");

        Assert.EndsWith("440_library_600x900.jpg", LauncherApp.Detection.Covers.CoverSources.FindSteamCached(temp.Path, "440"));
        Assert.EndsWith("library_600x900.jpg", LauncherApp.Detection.Covers.CoverSources.FindSteamCached(temp.Path, "570"));
        Assert.Null(LauncherApp.Detection.Covers.CoverSources.FindSteamCached(temp.Path, "730"));
    }

    [Fact]
    public void Finds_steam_cached_hero_in_old_and_new_layout()
    {
        using var temp = new TempDir();
        var cache = Path.Combine(temp.Path, "appcache", "librarycache");
        Directory.CreateDirectory(Path.Combine(cache, "570", "abc123"));
        Directory.CreateDirectory(Path.Combine(cache, "730"));
        File.WriteAllText(Path.Combine(cache, "440_library_hero.jpg"), "x");
        File.WriteAllText(Path.Combine(cache, "570", "abc123", "library_hero.jpg"), "x");

        Assert.EndsWith("440_library_hero.jpg", LauncherApp.Detection.Covers.CoverSources.FindSteamCachedHero(temp.Path, "440"));
        Assert.EndsWith("library_hero.jpg", LauncherApp.Detection.Covers.CoverSources.FindSteamCachedHero(temp.Path, "570"));
        Assert.Null(LauncherApp.Detection.Covers.CoverSources.FindSteamCachedHero(temp.Path, "730"));
        Assert.Null(LauncherApp.Detection.Covers.CoverSources.FindSteamCachedHero(temp.Path, "10"));
    }

    [Fact]
    public void Parses_steamgriddb_answers()
    {
        Assert.Equal(12345, LauncherApp.Detection.Covers.CoverSources.ParseSteamGridSearch("""{"success":true,"data":[{"id":12345,"name":"Hades"}]}"""));
        Assert.Null(LauncherApp.Detection.Covers.CoverSources.ParseSteamGridSearch("""{"success":true,"data":[]}"""));
        Assert.Null(LauncherApp.Detection.Covers.CoverSources.ParseSteamGridSearch("not json"));
        Assert.Equal("https://cdn2.steamgriddb.com/grid/a.png",
            LauncherApp.Detection.Covers.CoverSources.ParseSteamGridGrids("""{"data":[{"url":"http://x/a.png"},{"url":"https://cdn2.steamgriddb.com/grid/a.png"}]}"""));
    }
}
