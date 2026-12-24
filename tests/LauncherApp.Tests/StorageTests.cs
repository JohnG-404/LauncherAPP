using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Core.Text;
using LauncherApp.Data;

namespace LauncherApp.Tests;

/// <summary>Tamanho calculado pelo app, espaço nos discos e o que está sem uso.</summary>
public class StorageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly string[] Shared = [@"C:\Program Files", @"C:\Users\Ana", @"C:\Users\Ana\Downloads", @"C:\Users\Ana\AppData\Local"];

    private static LibraryItem Item(string id, AppSource source = AppSource.Registry, string? folder = null, string? exe = null, long? size = null, AppKind kind = AppKind.App) =>
        new() { Entry = new AppEntry { Source = source, SourceId = id, Name = id, InstallPath = folder, ExePath = exe, SizeBytes = size, Kind = kind } };

    private static IReadOnlyList<SizeTarget> Due(params LibraryItem[] items) => SizePlan.Due(items, Shared, @"C:\Windows", Now);

    private static string? FolderOf(LibraryItem item) => Due(item).SingleOrDefault()?.Folder;

    [Fact]
    public void Only_items_without_a_recent_size_are_measured()
    {
        var fresh = Item("a", folder: @"C:\Apps\A") with { MeasuredBytes = 1, MeasuredAt = Now.AddDays(-1) };
        var old = Item("b", folder: @"C:\Apps\B") with { MeasuredBytes = 1, MeasuredAt = Now.AddDays(-8) };
        var never = Item("c", folder: @"C:\Apps\C");
        var known = Item("d", folder: @"C:\Apps\D", size: 5);
        var missing = Item("e", folder: @"C:\Apps\E") with { Missing = true };

        Assert.Equal([old.Entry.Key, never.Entry.Key], Due(fresh, old, never, known, missing).Select(t => t.Key));
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Program Files")]
    [InlineData(@"C:\Users")]
    [InlineData(@"C:\Users\Ana\Downloads")]
    [InlineData(@"C:\Windows\System32")]
    [InlineData(@"\\servidor\jogos\A")]
    public void Folders_that_are_not_of_one_program_are_never_measured(string folder)
    {
        Assert.Null(FolderOf(Item("a", folder: folder)));
        Assert.Null(FolderOf(Item("b", AppSource.StartMenu, folder, folder.TrimEnd('\\') + @"\b.exe")));
    }

    [Fact]
    public void The_folder_of_a_shortcut_climbs_out_of_bin()
    {
        Assert.Equal(@"C:\Program Files\Editor", FolderOf(Item("a", AppSource.StartMenu, @"C:\Program Files\Editor\bin\x64", @"C:\Program Files\Editor\bin\x64\e.exe")));
        Assert.Equal(@"C:\Program Files\Editor", FolderOf(Item("b", exe: @"C:\Program Files\Editor\bin\e.exe")));

        // Quem informa a própria pasta sabe qual é, e não se sobe até uma pasta geral.
        Assert.Equal(@"D:\Jogos\X\bin", FolderOf(Item("c", AppSource.Epic, @"D:\Jogos\X\bin")));
        Assert.Equal(@"C:\Program Files\bin", FolderOf(Item("d", AppSource.StartMenu, @"C:\Program Files\bin")));
    }

    [Fact]
    public void A_folder_of_two_items_is_measured_for_neither()
    {
        var word = Item("word", AppSource.StartMenu, @"C:\Program Files\Office16");
        var excel = Item("excel", AppSource.StartMenu, @"c:\program files\office16\");
        Assert.Empty(Due(word, excel));
    }

    [Fact]
    public void Folders_of_other_items_are_left_out_of_the_one_around_them()
    {
        var steam = Item("steam", folder: @"C:\Steam\App");
        var game = Item("game", AppSource.Steam, @"C:\Steam\App\steamapps\common\Jogo", size: 100);
        var target = Assert.Single(Due(steam, game));
        Assert.Equal([PathText.Normalize(game.Entry.InstallPath)!], target.Exclude);
    }

    [Fact]
    public void Measuring_adds_up_every_file_except_the_excluded_folders()
    {
        using var temp = new TempDir();
        Write(temp, "a.bin", 100);
        Write(temp, "sub/b.bin", 20);
        Write(temp, "outro/c.bin", 3);
        Assert.Equal(123, FolderSize.Measure(temp.Path, new HashSet<string>()));
        Assert.Equal(120, FolderSize.Measure(temp.Path, new HashSet<string> { PathText.Normalize(Path.Combine(temp.Path, "outro"))! }));

        Directory.CreateDirectory(Path.Combine(temp.Path, "vazia"));
        Assert.Null(FolderSize.Measure(Path.Combine(temp.Path, "vazia"), new HashSet<string>()));
        Assert.Null(FolderSize.Measure(Path.Combine(temp.Path, "nada"), new HashSet<string>()));
    }

    [Fact]
    public void Links_to_other_folders_are_not_followed()
    {
        using var temp = new TempDir();
        Write(temp, "real/a.bin", 100);
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(temp.Path, "real", "volta"), Path.Combine(temp.Path, "real"));
        }
        catch (IOException)
        {
            return; // no Windows, criar uma ligação pede permissão
        }

        Assert.Equal(100, FolderSize.Measure(Path.Combine(temp.Path, "real"), new HashSet<string>()));
    }

    [Fact]
    public void A_measured_size_survives_scans_until_the_program_changes()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        var entry = new AppEntry { Source = AppSource.MicrosoftStore, SourceId = "Notas", Name = "Notas", InstallPath = @"C:\Apps\Notas_1", Version = "1" };
        repo.ApplyScan([entry], Now);
        repo.SetMeasuredSize(entry.Key, 500, Now);
        repo.ApplyScan([entry], Now);
        var item = Assert.Single(repo.GetAll());
        Assert.Equal((500, Now), (item.SizeBytes, item.MeasuredAt));

        repo.ApplyScan([entry with { InstallPath = @"C:\Apps\Notas_2", Version = "2" }], Now);
        item = Assert.Single(repo.GetAll());
        Assert.Equal((500, (DateTimeOffset?)null), (item.SizeBytes, item.MeasuredAt)); // mostra o antigo até calcular

        repo.ApplyScan([entry with { SizeBytes = 900 }], Now);
        Assert.Equal(900, Assert.Single(repo.GetAll()).SizeBytes); // o que a origem informa vale mais
    }

    [Fact]
    public void Windows_use_only_moves_forward_and_does_not_touch_recents()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        var entry = new AppEntry { Source = AppSource.Registry, SourceId = "a", Name = "A" };
        repo.ApplyScan([entry], Now);

        Assert.True(repo.SetWindowsUse(new Dictionary<string, DateTimeOffset> { [entry.Key] = Now.AddDays(-2) }));
        Assert.False(repo.SetWindowsUse(new Dictionary<string, DateTimeOffset> { [entry.Key] = Now.AddDays(-9) }));
        Assert.False(repo.SetWindowsUse(new Dictionary<string, DateTimeOffset> { [entry.Key] = Now.AddDays(-2) }));
        var item = Assert.Single(repo.GetAll());
        Assert.Equal(Now.AddDays(-2), item.LastUse);
        Assert.Null(item.LastPlayed);

        repo.RecordPlay(entry.Key, Now, TimeSpan.Zero);
        Assert.Equal(Now, Assert.Single(repo.GetAll()).LastUse);
    }

    [Fact]
    public void Unused_needs_a_record_except_for_games()
    {
        var limit = Now.AddMonths(-6);
        var oldInstall = Now.AddYears(-1);
        var game = new LibraryItem { Entry = new AppEntry { Source = AppSource.Steam, SourceId = "1", Name = "J", Kind = AppKind.Game, InstalledAt = oldInstall } };
        var app = new LibraryItem { Entry = new AppEntry { Source = AppSource.Registry, SourceId = "2", Name = "A", InstalledAt = oldInstall } };

        Assert.True(game.IsUnusedSince(limit));
        Assert.False(app.IsUnusedSince(limit));
        Assert.True((app with { WindowsUsedAt = oldInstall }).IsUnusedSince(limit));
        Assert.False((game with { WindowsUsedAt = Now }).IsUnusedSince(limit));
        Assert.False((game with { PlayTime = TimeSpan.FromHours(1) }).IsUnusedSince(limit)); // já foi jogado, não se sabe quando
    }

    [Fact]
    public void Drives_split_into_library_other_files_and_free()
    {
        LibraryItem[] items =
        [
            Item("a", folder: @"C:\Apps\A", size: 30), Item("b", exe: @"C:\Apps\B\b.exe") with { MeasuredBytes = 10 },
            Item("c", folder: @"D:\Jogos\C", size: 500), Item("d", folder: @"C:\Apps\D", size: 7) with { Missing = true },
        ];
        var drives = DriveSpace.Of(items, [(@"D:\", 1000, 900), (@"C:\", 200, 50), (@"E:\", 10, 5)]);

        // No D os itens dizem ocupar mais do que o disco tem ocupado: a barra não passa do total.
        Assert.Equal([new DriveSpace(@"C:\", 40, 110, 50), new DriveSpace(@"D:\", 100, 0, 900)], drives);
        Assert.Equal([200L, 1000L], drives.Select(d => d.Total));
    }

    private static void Write(TempDir temp, string relative, int size)
    {
        var file = Path.Combine(temp.Path, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, new byte[size]);
    }
}
