using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Data;
using LauncherApp.Detection.Folders;

namespace LauncherApp.Tests;

public class PortableFolderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static void Exe(TempDir temp, string relative, int size = 10)
    {
        var file = Path.Combine([temp.Path, .. relative.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, new byte[size]);
    }

    private static async Task<IReadOnlyList<AppEntry>> Scan(string folder, params string[] manual) =>
        await new FolderAppSource([folder], manual).ScanAsync();

    [Fact]
    public async Task Each_subfolder_with_a_program_is_one_game()
    {
        using var temp = new TempDir();
        Exe(temp, "Celeste/Celeste.exe");
        Exe(temp, "Celeste/unins000.exe");
        Exe(temp, "Hollow Knight/bin/win64/hollow_knight.exe");
        temp.Create("Saves");

        var found = (await Scan(temp.Path)).OrderBy(e => e.Name).ToList();

        Assert.Equal(["Celeste", "Hollow Knight"], found.Select(e => e.Name));
        Assert.All(found, e => Assert.Equal((AppSource.Folder, AppKind.Game), (e.Source, e.Kind)));
        Assert.Equal(["Celeste.exe", "hollow_knight.exe"], found.Select(e => Path.GetFileName(e.ExePath)));
        Assert.Equal(Path.Combine(temp.Path, "Celeste"), found[0].InstallPath);
        Assert.Null(found[0].UninstallCommand);
    }

    [Fact]
    public async Task Without_a_matching_name_the_largest_program_wins()
    {
        using var temp = new TempDir();
        Exe(temp, "Meu Jogo/config.exe", 10);
        Exe(temp, "Meu Jogo/engine.exe", 500);
        Exe(temp, "Meu Jogo/UnityCrashHandler64.exe", 900);

        Assert.Equal("engine.exe", Path.GetFileName((await Scan(temp.Path)).Single().ExePath));
    }

    [Fact]
    public async Task Installers_that_come_with_a_game_are_not_the_game()
    {
        using var temp = new TempDir();
        Exe(temp, "Jogo/_CommonRedist/vcredist/abc.exe");
        Exe(temp, "Jogo/data/jogo.exe");
        Exe(temp, "So Redist/_CommonRedist/dotnet.exe");

        Assert.Equal("jogo.exe", Path.GetFileName((await Scan(temp.Path)).Single().ExePath));
    }

    [Fact]
    public async Task Loose_programs_in_the_folder_are_items_too()
    {
        using var temp = new TempDir();
        Exe(temp, "Tetris.exe");
        Exe(temp, "setup.exe");

        var item = (await Scan(temp.Path)).Single();

        Assert.Equal("Tetris", item.Name);
        Assert.Null(item.InstallPath); // a pasta não é só dele
    }

    [Fact]
    public async Task Game_already_added_by_hand_is_not_repeated()
    {
        using var temp = new TempDir();
        Exe(temp, "Celeste/Celeste.exe");
        Exe(temp, "Tetris.exe");

        Assert.Empty(await Scan(temp.Path, Path.Combine(temp.Path, "Celeste", "Celeste.exe"), Path.Combine(temp.Path, "Tetris.exe")));
    }

    [Fact]
    public async Task Folder_inside_another_chosen_folder_is_not_taken_as_a_game()
    {
        using var temp = new TempDir();
        Exe(temp, "Emuladores/RPCS3/rpcs3.exe");
        Exe(temp, "Celeste/Celeste.exe");
        var source = new FolderAppSource([temp.Path, Path.Combine(temp.Path, "Emuladores")], []);

        Assert.Equal(["Celeste", "RPCS3"], (await source.ScanAsync()).Select(e => e.Name).Order());
    }

    [Fact]
    public async Task Missing_folder_is_skipped()
    {
        using var temp = new TempDir();
        Exe(temp, "Celeste/Celeste.exe");
        var source = new FolderAppSource([Path.Combine(temp.Path, "nada"), temp.Path], []);

        Assert.Single(await source.ScanAsync());
        Assert.False(new FolderAppSource([], []).IsAvailable());
    }

    private static AppEntry Entry(AppSource source, string id, string? dir, string? exe) =>
        new() { Source = source, SourceId = id, Name = id, InstallPath = dir, ExePath = exe };

    [Fact]
    public void Installed_program_wins_over_the_folder()
    {
        var merged = LibraryMerger.Merge([
            Entry(AppSource.Folder, "a", @"D:\Jogos\A", @"D:\Jogos\A\a.exe"),
            Entry(AppSource.Steam, "1", @"D:\Jogos\A", null),
            Entry(AppSource.Folder, "b", @"D:\Jogos\B", @"D:\Jogos\B\b.exe"),
            Entry(AppSource.Registry, "2", null, @"D:\Jogos\B\bin\outro.exe"),
            Entry(AppSource.Folder, "c", @"D:\Jogos\C", @"D:\Jogos\C\c.exe"),
            Entry(AppSource.StartMenu, "3", null, @"D:\Jogos\C\c.exe"),
        ]);

        Assert.Equal(["1", "2", "c"], merged.Select(e => e.SourceId));
    }

    [Theory]
    [InlineData(@"D:\Jogos", true)]
    [InlineData(@"\\nas\jogos", true)]
    [InlineData(@"D:\", false)]
    [InlineData(@"C:\Windows\System32", false)]
    [InlineData(@"C:\Windows", false)]
    [InlineData("", false)]
    public void Refuses_a_whole_drive_and_windows_itself(string folder, bool ok) =>
        Assert.Equal(ok, PortableFolders.CanUse(folder, @"C:\Windows"));

    [Fact]
    public void Items_leave_when_their_folder_is_no_longer_chosen_even_with_the_drive_offline()
    {
        var keep = PortableFolders.KeepOnlyChosen((_, _) => true, [@"E:\Jogos"]);

        Assert.True(keep(AppSource.Folder, @"e:\jogos\A"));
        Assert.False(keep(AppSource.Folder, @"E:\Outros\B"));
        Assert.True(keep(AppSource.Steam, @"E:\Outros\B"));
    }

    [Fact]
    public void Item_without_a_folder_is_kept_by_its_program_when_the_drive_is_offline()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Entry(AppSource.Folder, "t", null, @"E:\Jogos\Tetris.exe")], Now);

        repo.ApplyScan([], Now, (_, path) => path == @"E:\Jogos\Tetris.exe");

        Assert.False(repo.GetAll().Single().Missing);
    }
}
