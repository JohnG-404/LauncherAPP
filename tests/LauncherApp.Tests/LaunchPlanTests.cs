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
        Assert.Equal(new ProcessCommand(@"D:\GOG\Witcher 3\witcher3.exe", "-net -debugscripts", WorkingDirectory: @"D:\GOG\Witcher 3"),
            LaunchPlan.Open(App(AppSource.Gog, launch: "\"D:\\GOG\\Witcher 3\\witcher3.exe\" -net"), "-debugscripts"));
        Assert.Equal(new ProcessCommand(@"C:\Jogos\jogo.exe", "-windowed", WorkingDirectory: @"C:\Jogos"), LaunchPlan.Open(App(exe: @"C:\Jogos\jogo.exe"), " -windowed "));
        Assert.Null(LaunchPlan.Open(App()));
    }

    [Fact]
    public void Steam_games_take_arguments_through_another_link()
    {
        var game = App(AppSource.Steam, launch: "steam://rungameid/730");
        Assert.Equal(new ProcessCommand("steam://run/730//-novid%20%2Bmap%20%22a%20b%22/"), LaunchPlan.Open(game, " -novid +map \"a b\" "));
        Assert.Equal("steam://rungameid/730", LaunchPlan.Open(game, " ")!.FileName);
        Assert.True(LaunchPlan.CanTakeArguments(game));
        Assert.False(LaunchPlan.CanElevate(game));

        // Um atalho criado na Steam tem um número de 64 bits, e as outras lojas não têm onde pôr argumentos.
        var shortcut = App(AppSource.Steam, launch: "steam://rungameid/13835058055282163712");
        Assert.Equal(shortcut.LaunchUri, LaunchPlan.Open(shortcut, "-x")!.FileName);
        Assert.False(LaunchPlan.CanTakeArguments(shortcut));
        Assert.False(LaunchPlan.CanTakeArguments(App(AppSource.Epic, launch: "com.epicgames.launcher://apps/x?action=launch")));
        Assert.True(LaunchPlan.CanTakeArguments(App(exe: @"C:\A\a.exe")));
    }

    [Theory]
    [InlineData(@"C:\Jogos\X\jogo.exe", null, @"C:\Jogos\X")]
    [InlineData(@"C:\Jogos\X\bin\jogo.exe", @"C:\Jogos\X", @"C:\Jogos\X")] // o atalho pedia outra pasta
    [InlineData(@"D:\jogo.exe", null, @"D:\")] // "D:" sozinho seria a pasta atual do disco
    [InlineData("jogo.exe", null, null)]
    [InlineData(@"C:\Menu\Loja.lnk", null, null)] // o atalho já diz a sua
    public void Opens_in_the_folder_of_the_program_or_of_the_shortcut(string exe, string? shortcutFolder, string? expected)
    {
        var entry = App(exe: exe) with { WorkingDirectory = shortcutFolder };
        Assert.Equal(expected, LaunchPlan.Open(entry)!.WorkingDirectory);
    }

    [Fact]
    public void Links_and_uninstallers_have_no_working_folder()
    {
        Assert.Null(LaunchPlan.Open(App(AppSource.Steam, launch: "steam://rungameid/730", exe: @"C:\A\a.exe"))!.WorkingDirectory);
        Assert.Null(LaunchPlan.Uninstall(App(uninstall: @"C:\A\unins000.exe"))!.WorkingDirectory);
    }

    [Fact]
    public void Manual_items_with_different_arguments_are_different()
    {
        const string exe = @"C:\Chrome\chrome.exe";
        Assert.Equal(@"c:\chrome\chrome.exe", AppKeys.ManualId(exe, " ")); // igual às versões anteriores
        Assert.NotEqual(AppKeys.ManualId(exe, "--profile-directory=\"Profile 1\""), AppKeys.ManualId(exe, "--profile-directory=\"Profile 2\""));
    }

    [Fact]
    public void Open_folder_selects_the_exe_when_known()
    {
        Assert.Equal(new ProcessCommand("explorer.exe", "/select,\"C:\\A\\a.exe\"", UseShell: false), LaunchPlan.OpenFolder(App(exe: @"C:\A\a.exe", dir: @"C:\A")));
        Assert.Equal(new ProcessCommand("explorer.exe", "\"C:\\A\"", UseShell: false), LaunchPlan.OpenFolder(App(dir: @"C:\A\")));
        Assert.Null(LaunchPlan.OpenFolder(App()));
    }

    [Fact]
    public void Open_folder_uses_the_slashes_the_explorer_understands()
    {
        Assert.Equal("/select,\"C:\\Epic\\Jogo\\Binaries\\Win64\\jogo.exe\"", LaunchPlan.OpenFolder(App(AppSource.Epic, exe: @"C:\Epic\Jogo\Binaries/Win64/jogo.exe"))!.Arguments);
        Assert.Equal("\"D:\\Riot Games\\VALORANT\\live\"", LaunchPlan.OpenFolder(App(AppSource.Riot, dir: "D:/Riot Games/VALORANT/live/"))!.Arguments);
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\VS Code\\unins000.exe\"", @"C:\Program Files\VS Code\unins000.exe", "")]
    [InlineData("\"C:\\Program Files\\X\\uninstall.exe\" /S", @"C:\Program Files\X\uninstall.exe", "/S")]
    [InlineData(@"C:\Program Files\7-Zip\Uninstall.exe", @"C:\Program Files\7-Zip\Uninstall.exe", "")]
    [InlineData("\"C:\\Ubisoft Game Launcher\\upc.exe\" uplay://uninstall/635", @"C:\Ubisoft Game Launcher\upc.exe", "uplay://uninstall/635")]
    [InlineData(@"C:\Program Files (x86)\Ubisoft\upc.exe uplay://uninstall/635", @"C:\Program Files (x86)\Ubisoft\upc.exe", "uplay://uninstall/635")]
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
