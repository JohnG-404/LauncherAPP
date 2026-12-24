using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.Tests;

public class RunningItemsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    private static LibraryItem Item(string name, string? folder = null, string? exe = null, AppKind kind = AppKind.App) =>
        new() { Entry = new AppEntry { Source = AppSource.Registry, SourceId = name, Name = name, InstallPath = folder, ExePath = exe, Kind = kind } };

    private static OpenProgram Program(int id, string path, int minutes = 0, bool window = false) => new(id, path, Now.AddMinutes(-minutes), 100, window);

    private static IReadOnlyList<RunningItem> Match(LibraryItem[] items, params OpenProgram[] programs) =>
        RunningItems.Match(items, programs, f => [f], [@"C:\Program Files\Common Files"], [@"C:\Windows", @"C:\App\LauncherAPP"]);

    [Fact]
    public void All_processes_of_a_program_become_one_row()
    {
        var row = Assert.Single(Match(
            [Item("Discord", @"C:\Users\J\AppData\Local\Discord", @"C:\Users\J\AppData\Local\Discord\Update.exe")],
            Program(1, @"C:\Users\J\AppData\Local\Discord\app-1\Discord.exe", 5, window: true),
            Program(2, @"c:\users\j\appdata\local\discord\app-1\Discord.exe", 9)));
        Assert.Equal([1, 2], row.Programs.Select(p => p.Id));
        Assert.Equal((Now.AddMinutes(-9), 200, true), (row.Since!.Value, row.MemoryBytes, row.HasWindow));
    }

    [Fact]
    public void The_closest_folder_wins()
    {
        LibraryItem[] items = [Item("Steam", @"C:\Program Files (x86)\Steam"), Item("Hades", @"C:\Program Files (x86)\Steam\steamapps\common\Hades")];
        Assert.Equal(["Hades", "Steam"], Match(
            items,
            Program(1, @"C:\Program Files (x86)\Steam\steamapps\common\Hades\x64\Hades.exe"),
            Program(2, @"C:\Program Files (x86)\Steam\steam.exe")).Select(r => r.Item.DisplayName));
    }

    [Fact]
    public void Folders_of_many_programs_only_count_for_the_exact_file()
    {
        LibraryItem[] items =
        [
            Item("Word", @"C:\Program Files\Office", @"C:\Program Files\Office\WINWORD.EXE"),
            Item("Excel", @"C:\Program Files\Office", @"C:\Program Files\Office\EXCEL.EXE"),
            Item("Raso", @"C:\Jogos"),
            Item("Comum", @"C:\Program Files\Common Files"),
        ];
        Assert.Equal(["Excel"], Match(
            items,
            Program(1, @"C:\Program Files\Office\EXCEL.EXE"),
            Program(2, @"C:\Program Files\Office\ajudante.exe"),
            Program(3, @"C:\Jogos\Outro\outro.exe"),
            Program(4, @"C:\Program Files\Common Files\x.exe")).Select(r => r.Item.DisplayName));
    }

    [Fact]
    public void Windows_and_the_app_itself_never_show_up()
    {
        LibraryItem[] items = [Item("Explorer", exe: @"C:\Windows\explorer.exe"), Item("LauncherAPP", @"C:\App\LauncherAPP")];
        Assert.Empty(Match(items, Program(1, @"C:\Windows\explorer.exe"), Program(2, @"C:\App\LauncherAPP\LauncherAPP.exe")));
    }

    [Fact]
    public void A_draw_skips_what_cannot_be_opened_and_the_current_game()
    {
        LibraryItem[] items =
        [
            Item("Programa", exe: @"C:\A\a.exe"),
            Item("Sem como abrir", kind: AppKind.Game),
            Item("Fora", exe: @"C:\B\b.exe", kind: AppKind.Game) with { Missing = true },
            Item("Um", exe: @"C:\C\c.exe", kind: AppKind.Game),
            Item("Dois", exe: @"C:\D\d.exe", kind: AppKind.Game),
        ];
        var random = new Random(1);
        var drawn = Enumerable.Range(0, 30).Select(_ => RandomPick.Game(items, null, random)!.DisplayName).Distinct().Order();
        Assert.Equal(["Dois", "Um"], drawn);
        Assert.All(Enumerable.Range(0, 10), _ => Assert.Equal("Dois", RandomPick.Game(items, items[3].Entry.Key, random)!.DisplayName));
        Assert.Equal("Um", RandomPick.Game(items[..4], items[3].Entry.Key, random)!.DisplayName);
        Assert.Null(RandomPick.Game(items[..3], null, random));
    }
}
