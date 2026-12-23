using LauncherApp.Core.Models;
using LauncherApp.Detection.Store;

namespace LauncherApp.Tests;

public class XboxGameTests
{
    [Fact]
    public void Package_with_the_game_config_is_a_game()
    {
        using var temp = new TempDir();
        File.WriteAllText(Path.Combine(temp.Path, "MicrosoftGame.config"), "<Game configVersion=\"1\" />");

        Assert.Equal(AppKind.Game, XboxGame.KindOf(temp.Path));
    }

    [Fact]
    public void Other_packages_are_apps()
    {
        using var temp = new TempDir();
        File.WriteAllText(Path.Combine(temp.Path, "AppxManifest.xml"), "<Package />");

        Assert.Equal(AppKind.App, XboxGame.KindOf(temp.Path));
        Assert.Equal(AppKind.App, XboxGame.KindOf(null));
    }
}
