using LauncherApp.Core.Models;
using LauncherApp.Detection.Launchers;

namespace LauncherApp.Tests;

public class RunningGamesTests
{
    private static readonly GameFolders[] Games =
    [
        new("steam:1", "Stardew Valley", [@"D:\Steam\steamapps\common\Stardew Valley"]),
        new("steam:2", "Crash Bandicoot N. Sane Trilogy", ["D:/Steam/steamapps/common/Crash Bandicoot"]),
        new("store:3", "Forza", [@"C:\Program Files\WindowsApps\Forza", @"C:\XboxGames\Forza\Content"]),
        new("folder:4", "Mod", [@"D:\Steam\steamapps\common\Stardew Valley\Mod"]),
    ];

    [Theory]
    [InlineData(@"d:\steam\steamapps\common\stardew valley\Stardew Valley.exe", "steam:1")]
    [InlineData(@"D:\Steam\steamapps\common\Stardew Valley 2\Game.exe", null)] // outra pasta com o começo igual
    [InlineData(@"D:\Steam\steamapps\common\Stardew Valley\UnityCrashHandler64.exe", null)]
    [InlineData(@"D:\Steam\steamapps\common\Crash Bandicoot\CrashBandicootNSaneTrilogy.exe", "steam:2")]
    [InlineData(@"C:\XboxGames\Forza\Content\Forza.exe", "store:3")]
    [InlineData(@"D:\Steam\steamapps\common\Stardew Valley\Mod\Mod.exe", "folder:4")]
    [InlineData(@"C:\Windows\explorer.exe", null)]
    public void Finds_the_game_of_an_open_program(string path, string? key) =>
        Assert.Equal(key is null ? [] : [key], RunningGames.Find(Games, [path]));

    [Fact]
    public void Launchers_are_not_a_match()
    {
        Assert.True(RunningGames.IsLauncher(new AppEntry { Source = AppSource.Riot, SourceId = "riot_client.live", Name = "Riot Client" }));
        Assert.False(RunningGames.IsLauncher(new AppEntry { Source = AppSource.Riot, SourceId = "valorant.live", Name = "VALORANT" }));
    }
}
