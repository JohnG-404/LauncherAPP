using LauncherApp.Core.Models;
using LauncherApp.Detection.Gog;
using LauncherApp.Detection.Registry;
using LauncherApp.Detection.StartMenu;

namespace LauncherApp.Tests;

public class RegistryRulesTests
{
    private static RegistryRecord Vscode(params (string, object?)[] extra) => RegistryRecord.Of(
        "{771FD6B0-FA20-440A-A002-3B3BAC16DC50}_is1",
        [
            ("DisplayName", "Microsoft Visual Studio Code"),
            ("Publisher", "Microsoft Corporation"),
            ("DisplayVersion", "1.107.0"),
            ("InstallLocation", @"C:\Users\John\AppData\Local\Programs\Microsoft VS Code\"),
            ("DisplayIcon", @"C:\Users\John\AppData\Local\Programs\Microsoft VS Code\Code.exe"),
            ("UninstallString", "\"C:\\Users\\John\\AppData\\Local\\Programs\\Microsoft VS Code\\unins000.exe\""),
            ("EstimatedSize", 400000),
            ("InstallDate", "20261201"),
            .. extra,
        ]);

    [Fact]
    public void Maps_regular_program()
    {
        var entry = UninstallEntryMapper.Map(Vscode())!;

        Assert.Equal(AppSource.Registry, entry.Source);
        Assert.Equal("Microsoft Visual Studio Code", entry.Name);
        Assert.Equal(@"C:\Users\John\AppData\Local\Programs\Microsoft VS Code\Code.exe", entry.ExePath);
        Assert.Equal(400000L * 1024, entry.SizeBytes);
        Assert.Equal(new DateTime(2026, 12, 1), entry.InstalledAt!.Value.Date);
    }

    [Theory]
    [InlineData("SystemComponent", 1)]
    [InlineData("ParentKeyName", "Office16")]
    [InlineData("ReleaseType", "Security Update")]
    public void Skips_system_components_and_updates(string name, object value)
    {
        Assert.Null(UninstallEntryMapper.Map(Vscode((name, value))));
    }

    [Theory]
    [InlineData("Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.44.35211")]
    [InlineData("Microsoft .NET Runtime - 10.0.1 (x64)")]
    [InlineData("Microsoft Windows Desktop Runtime - 10.0.1 (x64)")]
    [InlineData("Windows Software Development Kit - Windows 10.0.26100")]
    public void Skips_redistributables(string name)
    {
        Assert.Null(UninstallEntryMapper.Map(Vscode(("DisplayName", name))));
    }

    [Fact]
    public void Skips_steam_games_registered_by_steam()
    {
        var record = RegistryRecord.Of("Steam App 730", ("DisplayName", "Counter-Strike 2"), ("UninstallString", "\"C:\\steam.exe\" steam://uninstall/730"));
        Assert.Null(UninstallEntryMapper.Map(record));
    }

    [Fact]
    public void Marks_adobe_programs()
    {
        Assert.Equal(AppSource.Adobe, UninstallEntryMapper.Map(Vscode(("Publisher", "Adobe Inc.")))!.Source);
    }

    [Fact]
    public void Ignores_uninstaller_as_executable_and_strips_icon_index()
    {
        var entry = UninstallEntryMapper.Map(Vscode(("DisplayIcon", @"C:\Jogo\unins000.exe,0")))!;
        Assert.Null(entry.ExePath);
        Assert.Equal(@"C:\Jogo\unins000.exe", entry.IconSource);
    }

    [Theory]
    [InlineData(@"C:\Program Files\Microsoft OneDrive\26.218.1108.0006\OneDriveSetup.exe", false)]
    [InlineData(@"D:\Jogo\AntiCheatExpert\ACE-Setup64.exe", false)]
    [InlineData(@"C:\X\setup.exe", false)]
    [InlineData(@"C:\Program Files\Common Files\Microsoft Shared\ClickToRun\OfficeClickToRun.exe", false)]
    [InlineData(@"C:\X\SetupStudio\Studio.exe", true)]
    [InlineData(@"C:\X\PageSetupPro.exe", true)]
    public void Installers_are_not_the_program(string icon, bool opens)
    {
        Assert.Equal(opens ? icon : null, UninstallEntryMapper.Map(Vscode(("DisplayIcon", icon)))!.ExePath);
    }

    [Fact]
    public void Maps_gog_game_and_skips_dlc()
    {
        var game = RegistryRecord.Of("1207658924", ("gameID", "1207658924"), ("gameName", "The Witcher 3"), ("path", @"D:\GOG\Witcher 3"),
            ("exe", @"D:\GOG\Witcher 3\bin\x64\witcher3.exe"), ("launchCommand", "\"D:\\GOG\\Witcher 3\\bin\\x64\\witcher3.exe\""));
        var dlc = RegistryRecord.Of("1207664663", ("gameID", "1207664663"), ("gameName", "Blood and Wine"), ("dependsOn", "1207658924"));

        var entry = GogRecordMapper.Map(game)!;
        Assert.Equal(AppKind.Game, entry.Kind);
        Assert.Equal("goggalaxy://openGameView/1207658924", entry.OriginUri);
        Assert.Null(GogRecordMapper.Map(dlc));
    }

    [Theory]
    [InlineData("Blender 5.0", @"C:\Program Files\Blender Foundation\Blender 5.0\blender-launcher.exe", true)]
    [InlineData("Desinstalar Blender", @"C:\Program Files\Blender\uninstall.exe", false)]
    [InlineData("Notepad", @"C:\Windows\System32\notepad.exe", false)]
    [InlineData("Site oficial", @"C:\Program Files\X\x.exe", false)]
    [InlineData("Manual", @"C:\Program Files\X\manual.pdf", false)]
    public void Filters_start_menu_shortcuts(string name, string target, bool kept)
    {
        Assert.Equal(kept, ShortcutMapper.Map(name, new ShortcutInfo(target), @"C:\Windows") is not null);
    }
}
