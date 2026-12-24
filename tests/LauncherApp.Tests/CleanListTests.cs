using LauncherApp.Core.Actions;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Detection.Registry;
using LauncherApp.Detection.StartMenu;

namespace LauncherApp.Tests;

/// <summary>Achar o que abrir, separar os componentes e abrir certo os atalhos com argumentos. Os dados são de um PC de verdade.</summary>
public class CleanListTests
{
    private const string EaFolder = @"C:\Program Files\Electronic Arts\EA Desktop\EA Desktop";
    private const string ChromeProxy = @"C:\Program Files\Google\Chrome\Application\chrome_proxy.exe";

    private static AppEntry Registry(string name, string uninstall, params (string, object?)[] extra) =>
        UninstallEntryMapper.Map(RegistryRecord.Of(name, [("DisplayName", name), ("UninstallString", uninstall), .. extra]))!;

    private static AppEntry Shortcut(string name, string target, string? args = null, string? icon = null, string? folder = null) =>
        ShortcutMapper.Map(name, new ShortcutInfo(target, args, folder, icon), @"C:\Windows")!;

    private static AppEntry EaApp() => Registry(
        "EA app", $"\"{EaFolder}\\EAUninstall.exe\" /uninstall",
        ("Publisher", "Electronic Arts"),
        ("DisplayIcon", @"C:\ProgramData\Package Cache\{205d4094-228c-42d0-929a-98b0d18df93d}\EAappOfflineInstaller.exe,0"));

    [Fact]
    public void Folder_comes_from_the_uninstaller_when_the_registry_does_not_say_it()
    {
        Assert.Equal(EaFolder, UninstallEntryMapper.FillInstallPaths([EaApp()]).Single().InstallPath);
    }

    [Theory]
    [InlineData(@"C:\Program Files (x86)\Overwolf\OWUninstaller.exe --uninstall-app=cghphpbjeabdkomiphingn")] // o app é outro, dentro do Overwolf
    [InlineData("\"C:\\Users\\John\\.cargo\\bin\\rustup.exe\" self uninstall")]
    [InlineData("MsiExec.exe /X{DC65D4B9-B9F7-41B3-95E5-C7C6A5700C2E}")]
    [InlineData("\"C:\\ProgramData\\Package Cache\\{1}\\uninstall.exe\" /uninstall")]
    [InlineData("\"C:\\Windows\\uninstall.exe\"")]
    [InlineData("\"C:\\Program Files\\uninstall.exe\"")]
    public void Folder_of_a_shared_uninstaller_is_not_the_program_folder(string uninstall)
    {
        Assert.Null(UninstallEntryMapper.FillInstallPaths([Registry("X", uninstall)]).Single().InstallPath);
    }

    [Fact]
    public void Uninstaller_folder_of_another_program_is_not_used()
    {
        var owner = Registry("Dono", "\"C:\\Apps\\Dono\\unins000.exe\"", ("InstallLocation", @"C:\Apps\Dono"));
        var extra = Registry("Extra", "\"C:\\Apps\\Dono\\uninstall-extra.exe\"");

        Assert.Null(UninstallEntryMapper.FillInstallPaths([owner, extra])[1].InstallPath);
    }

    [Fact]
    public void Ea_app_opens_by_its_shortcut_and_the_error_reporter_is_not_an_item()
    {
        Assert.Null(ShortcutMapper.Map("EA Error Reporter", new ShortcutInfo(EaFolder + @"\ErrorReporter.exe"), @"C:\Windows"));

        var entry = Assert.Single(LibraryMerger.Merge([.. UninstallEntryMapper.FillInstallPaths([EaApp()]), Shortcut("EA", EaFolder + @"\EALauncher.exe")]));

        Assert.Equal(("EA app", EaFolder + @"\EALauncher.exe"), (entry.Name, entry.ExePath));
    }

    [Fact]
    public void Web_apps_of_the_browser_are_separate_items_that_open_the_site()
    {
        var entries = LibraryMerger.Merge(
        [
            Registry("Google Chrome", "\"C:\\Program Files\\Google\\Chrome\\Application\\setup.exe\" --uninstall", ("InstallLocation", @"C:\Program Files\Google\Chrome\Application"), ("DisplayIcon", @"C:\Program Files\Google\Chrome\Application\chrome.exe,0")),
            Shortcut("YouTube", ChromeProxy, "--profile-directory=Default --app-id=aaa", @"C:\Users\x\yt.ico"),
            Shortcut("WhatsApp Web", ChromeProxy, "--profile-directory=Default --app-id=bbb", @"C:\Users\x\wa.ico"),
        ]);

        Assert.Equal(["Google Chrome", "YouTube", "WhatsApp Web"], entries.Select(e => e.Name));
        Assert.Equal(3, entries.Select(e => e.Key).Distinct().Count());
        var command = LaunchPlan.Open(entries[1])!;
        Assert.Equal((ChromeProxy, "--profile-directory=Default --app-id=aaa"), (command.FileName, command.Arguments));
        Assert.Equal(@"C:\Users\x\yt.ico", entries[1].IconSource);
    }

    [Fact]
    public void Web_app_known_only_by_its_uninstaller_opens_too()
    {
        var entry = Registry(
            "YouTube", "\"C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe\" --uninstall-app-id=aaa --profile-directory=\"Profile 1\"",
            ("Publisher", @"Google\Chrome"), ("DisplayIcon", @"C:\Users\x\yt.ico"));

        var command = LaunchPlan.Open(entry)!;
        Assert.Equal(@"C:\Program Files\Google\Chrome\Application\chrome.exe", command.FileName);
        Assert.Equal("--profile-directory=\"Profile 1\" --app-id=aaa", command.Arguments);
        Assert.Equal("Google Chrome", entry.Publisher);
        Assert.Single(LibraryMerger.Merge([entry, Shortcut("YouTube", ChromeProxy, "--profile-directory=\"Profile 1\" --app-id=aaa")]));
    }

    [Fact]
    public void App_that_runs_inside_another_opens_by_its_shortcut()
    {
        var outplayed = Registry(
            "Outplayed", @"C:\Program Files (x86)\Overwolf\OWUninstaller.exe --uninstall-app=cgh", ("DisplayIcon", @"C:\Users\John\launcher-icon.ico"));
        var overwolf = Registry("Overwolf", @"C:\Program Files (x86)\Overwolf\OWUninstaller.exe", ("DisplayIcon", @"C:\Program Files (x86)\Overwolf\Overwolf.exe"));

        var entries = LibraryMerger.Merge([overwolf, outplayed, Shortcut("Outplayed", @"C:\Program Files (x86)\Overwolf\OverwolfLauncher.exe", "-launchapp cgh -from-startmenu")]);

        Assert.Equal(["Overwolf", "Outplayed"], entries.Select(e => e.Name));
        Assert.Equal("-launchapp cgh -from-startmenu", LaunchPlan.Open(entries[1])!.Arguments);
    }

    [Fact]
    public void Shortcut_arguments_and_folder_are_kept_without_changing_the_key()
    {
        const string exe = @"C:\Apps\Discord\Update.exe";
        var entry = Shortcut("Discord", exe, "--processStart Discord.exe", folder: @"C:\Apps\Discord\app-1");

        Assert.Equal(Shortcut("Discord", exe).Key, entry.Key);
        var command = LaunchPlan.Open(entry)!;
        Assert.Equal((exe, "--processStart Discord.exe", @"C:\Apps\Discord\app-1"), (command.FileName, command.Arguments, command.WorkingDirectory));
        Assert.Equal(exe, entry.ExePath);
    }

    [Fact]
    public void Program_without_exe_takes_the_whole_command_of_its_shortcut()
    {
        var program = Registry("Discord", "MsiExec.exe /X{1}");

        var entry = Assert.Single(LibraryMerger.Merge([program, Shortcut("Discord", @"C:\Apps\Discord\Update.exe", "--processStart Discord.exe")]));

        Assert.Equal("--processStart Discord.exe", LaunchPlan.Open(entry)!.Arguments);
    }

    [Theory]
    [InlineData("NVIDIA Driver de gráficos 621.47", true)]
    [InlineData("Microsoft ODBC Driver 17 for SQL Server", true)]
    [InlineData("NVIDIA Software do sistema PhysX 9.26.0904", true)]
    [InlineData("Docker Desktop", false)]
    [InlineData("Driver Booster 13", false)]
    [InlineData("DriverPack Solution", false)]
    public void Names_that_say_component(string name, bool component) => Assert.Equal(component, ExeGuesser.IsComponentName(name));

    [Fact]
    public async Task Registry_items_with_nothing_to_open_are_components()
    {
        var result = await new ScanService([new Source(
            Registry("Microsoft ODBC Driver 17 for SQL Server", "MsiExec.exe /I{4}"),
            Registry("Blender", "MsiExec.exe /I{5}", ("DisplayIcon", @"C:\Blender\blender.exe")),
            new AppEntry { Source = AppSource.Epic, SourceId = "x", Name = "Jogo", Kind = AppKind.Game })]).ScanAsync();

        Assert.Equal([AppKind.Component, AppKind.App, AppKind.Game], result.Entries.OrderBy(e => e.Name == "Jogo" ? 2 : e.Name == "Blender" ? 1 : 0).Select(e => e.Kind));
    }

    private sealed class Source(params AppEntry[] entries) : Core.Sources.IAppSource
    {
        AppSource Core.Sources.IAppSource.Source => AppSource.Registry;

        public bool IsAvailable() => true;

        public Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AppEntry>>(entries);
    }

    private const string OfficeFolder = @"C:\Program Files\Microsoft Office";
    private const string ClickToRun = @"C:\Program Files\Common Files\Microsoft Shared\ClickToRun\OfficeClickToRun.exe";

    private static AppEntry Office365() => Registry(
        "Microsoft 365 - en-us", $"\"{ClickToRun}\" scenario=install scenariosubtype=ARP", ("DisplayIcon", ClickToRun), ("InstallLocation", OfficeFolder), ("Publisher", "Microsoft Corporation"));

    private static AppEntry OfficeShortcut(string name, string exe) => Shortcut(name, $@"{OfficeFolder}\root\Office16\{exe}");

    [Fact]
    public void Each_office_program_is_an_item_and_the_suite_is_a_component()
    {
        var merged = LibraryMerger.Merge(
        [
            Office365(), OfficeShortcut("Word", "WINWORD.EXE"), OfficeShortcut("Excel", "EXCEL.EXE"), OfficeShortcut("Excel", "EXCEL.EXE"),
            OfficeShortcut("Office Language Preferences", "SETLANG.EXE"),
        ]);

        Assert.Equal(["Microsoft 365 - en-us", "Word", "Excel"], merged.Select(e => e.Name));
        Assert.Equal(AppKind.Component, merged[0].Kind);
        Assert.Null(merged[0].ExePath); // nem o instalador, nem uma das ferramentas dele
        Assert.NotNull(merged[0].UninstallCommand);
        Assert.EndsWith("WINWORD.EXE", merged[1].ExePath);
        Assert.EndsWith("EXCEL.EXE", merged[2].ExePath);
    }

    [Fact]
    public void Office_programs_are_separate_without_the_suite_too()
    {
        var merged = LibraryMerger.Merge([OfficeShortcut("Word", "WINWORD.EXE"), OfficeShortcut("PowerPoint", "POWERPNT.EXE")]);

        Assert.Equal(["Word", "PowerPoint"], merged.Select(e => e.Name));
    }
}
