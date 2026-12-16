using LauncherApp.Core.Actions;
using LauncherApp.Core.Models;
using LauncherApp.Detection.Registry;

namespace LauncherApp.Tests;

public class LaunchPlanTests
{
    private static AppEntry App(AppSource source = AppSource.Registry, string? launch = null, string? exe = null, string? dir = null, string? uninstall = null, string? origin = null) =>
        new() { Source = source, SourceId = "x", Name = "X", LaunchUri = launch, ExePath = exe, InstallPath = dir, UninstallCommand = uninstall, OriginUri = origin };

    [Fact]
    public void Opens_store_links_through_the_shell()
    {
        Assert.Equal(new ProcessCommand("steam://rungameid/730"), LaunchPlan.Open(App(AppSource.Steam, launch: "steam://rungameid/730")));
        Assert.Equal(new ProcessCommand(@"shell:AppsFolder\Microsoft.MinecraftUWP_8wekyb3d8bbwe!App"),
            LaunchPlan.Open(App(AppSource.MicrosoftStore, launch: @"shell:AppsFolder\Microsoft.MinecraftUWP_8wekyb3d8bbwe!App")));
    }

    [Fact]
    public void Opens_gog_command_line_and_exe_with_extra_args()
    {
        Assert.Equal(new ProcessCommand(@"D:\GOG\Witcher 3\witcher3.exe", "-net -debugscripts"),
            LaunchPlan.Open(App(AppSource.Gog, launch: "\"D:\\GOG\\Witcher 3\\witcher3.exe\" -net"), "-debugscripts"));
        Assert.Equal(new ProcessCommand(@"C:\Jogos\jogo.exe", "-windowed"), LaunchPlan.Open(App(exe: @"C:\Jogos\jogo.exe"), " -windowed "));
        Assert.Null(LaunchPlan.Open(App()));
    }

    [Fact]
    public void Open_folder_selects_the_exe_when_known()
    {
        Assert.Equal(new ProcessCommand("explorer.exe", "/select,\"C:\\A\\a.exe\"", UseShell: false), LaunchPlan.OpenFolder(App(exe: @"C:\A\a.exe", dir: @"C:\A")));
        Assert.Equal(new ProcessCommand("explorer.exe", "\"C:\\A\"", UseShell: false), LaunchPlan.OpenFolder(App(dir: @"C:\A\")));
        Assert.Null(LaunchPlan.OpenFolder(App()));
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\VS Code\\unins000.exe\"", @"C:\Program Files\VS Code\unins000.exe", "")]
    [InlineData("\"C:\\Program Files\\X\\uninstall.exe\" /S", @"C:\Program Files\X\uninstall.exe", "/S")]
    [InlineData(@"C:\Program Files\7-Zip\Uninstall.exe", @"C:\Program Files\7-Zip\Uninstall.exe", "")]
    [InlineData("MsiExec.exe /I{8A2B1234-4C1E-4A2B-9C1E-123456789ABC}", "MsiExec.exe", "/X{8A2B1234-4C1E-4A2B-9C1E-123456789ABC}")]
    [InlineData("MsiExec.exe /X{8A2B1234-4C1E-4A2B-9C1E-123456789ABC}", "MsiExec.exe", "/X{8A2B1234-4C1E-4A2B-9C1E-123456789ABC}")]
    public void Builds_uninstall_command(string raw, string file, string args)
    {
        Assert.Equal(new ProcessCommand(file, args), LaunchPlan.Uninstall(App(uninstall: raw)));
    }

    [Fact]
    public void Uninstall_uses_links_and_leaves_store_packages_to_the_api()
    {
        Assert.Equal(new ProcessCommand("steam://uninstall/730"), LaunchPlan.Uninstall(App(AppSource.Steam, uninstall: "steam://uninstall/730")));
        Assert.Null(LaunchPlan.Uninstall(App(AppSource.MicrosoftStore, uninstall: "appx:Microsoft.X_1.0_x64__abc")));
        Assert.Null(LaunchPlan.Uninstall(App()));
    }

    [Fact]
    public void Adobe_programs_open_creative_cloud()
    {
        var cc = new AppEntry { Source = AppSource.Adobe, SourceId = "cc", Name = "Adobe Creative Cloud", ExePath = @"C:\Adobe\Creative Cloud.exe" };
        var ps = new AppEntry { Source = AppSource.Adobe, SourceId = "ps", Name = "Adobe Photoshop 2026" };
        var other = new AppEntry { Source = AppSource.Registry, SourceId = "o", Name = "Outro" };

        var linked = UninstallEntryMapper.LinkAdobeLauncher([cc, ps, other]);

        Assert.Equal(@"C:\Adobe\Creative Cloud.exe", linked[1].OriginUri);
        Assert.Null(linked[0].OriginUri);
        Assert.Null(linked[2].OriginUri);
    }
}
