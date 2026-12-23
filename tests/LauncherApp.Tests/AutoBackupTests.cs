using LauncherApp.Core.Models;
using LauncherApp.Data;

namespace LauncherApp.Tests;

public class AutoBackupTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 20, 0, 0, TimeSpan.Zero);

    private static LibraryRepository Library(string dir, string name = "Jogo")
    {
        var repo = new LibraryRepository(Path.Combine(dir, "library.db"));
        repo.Initialize();
        repo.ApplyScan([new AppEntry { Source = AppSource.Steam, SourceId = "1", Name = name, Kind = AppKind.Game }], Now);
        return repo;
    }

    private static void Damage(string dir)
    {
        // Como fica depois de uma queda de energia: o arquivo existe, com o tamanho certo, cheio de zeros.
        var file = Path.Combine(dir, "library.db");
        File.WriteAllBytes(file, new byte[new FileInfo(file).Length]);
    }

    [Fact]
    public void Damaged_library_gets_its_data_back_and_the_bad_file_is_kept()
    {
        using var temp = new TempDir();
        var repo = Library(temp.Path);
        repo.SetFavorite("steam:1", true);
        repo.RecordPlay("steam:1", Now, TimeSpan.FromHours(3));
        repo.AddToCollection(repo.CreateCollection("Zerados"), "steam:1");
        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{\"Language\":\"pt-BR\"}");
        var auto = new AutoBackup(temp.Path);
        Assert.True(auto.Run("1.9.0", Now));

        File.WriteAllText(Path.Combine(temp.Path, "settings.json"), "{\"Language\":\"en\"}");
        Damage(temp.Path);
        Assert.Equal(LibraryHealth.Damaged, repo.Check());

        var latest = auto.FindLatest()!;
        Assert.Equal(1, latest.Info.Items);
        auto.Restore(latest.File, Now.AddDays(1));

        Assert.Equal(LibraryHealth.Ok, repo.Check());
        repo.Initialize();
        var item = repo.GetAll().Single();
        Assert.Equal(("Jogo", true, TimeSpan.FromHours(3)), (item.DisplayName, item.Favorite, item.PlayTime));
        Assert.Equal("Zerados", repo.GetCollections().Single().Name);
        Assert.Contains("en", File.ReadAllText(Path.Combine(temp.Path, "settings.json"))); // as preferências não estavam danificadas
        Assert.Single(Directory.GetFiles(temp.Path, "library-danificada-*.db"));
    }

    [Fact]
    public void Health_tells_a_new_install_from_a_damaged_library()
    {
        using var temp = new TempDir();
        var file = Path.Combine(temp.Path, "library.db");
        var repo = new LibraryRepository(file);
        Assert.Equal(LibraryHealth.Missing, repo.Check());
        Assert.False(File.Exists(file)); // só olhar não cria o banco

        File.WriteAllBytes(file, []);
        Assert.Equal(LibraryHealth.Missing, repo.Check());
        File.WriteAllText(file, new string('x', 5000));
        Assert.Equal(LibraryHealth.Damaged, repo.Check());
    }

    [Fact]
    public void Damage_in_the_middle_of_the_file_is_noticed()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan(Enumerable.Range(0, 400).Select(i => new AppEntry { Source = AppSource.Steam, SourceId = $"{i}", Name = $"Jogo {i}" }).ToList(), Now);
        var file = Path.Combine(temp.Path, "library.db");
        var bytes = File.ReadAllBytes(file);
        Random.Shared.NextBytes(bytes.AsSpan(bytes.Length / 2, 12000));
        File.WriteAllBytes(file, bytes);

        Assert.Equal(LibraryHealth.Damaged, repo.Check());
    }

    [Fact]
    public void Library_in_use_is_not_damaged()
    {
        using var temp = new TempDir();
        var repo = Library(temp.Path);
        using var other = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={Path.Combine(temp.Path, "library.db")};Pooling=False");
        other.Open();
        using var command = other.CreateCommand();
        command.CommandText = "BEGIN EXCLUSIVE";
        command.ExecuteNonQuery();

        Assert.Equal(LibraryHealth.Ok, repo.Check());
    }

    [Fact]
    public void Runs_once_a_day_and_not_for_an_empty_library()
    {
        using var temp = new TempDir();
        var auto = new AutoBackup(temp.Path);
        new LibraryRepository(Path.Combine(temp.Path, "library.db")).Initialize();
        Assert.False(auto.Run("1.9.0", Now));

        Library(temp.Path);
        Assert.True(auto.Run("1.9.0", Now));
        Assert.False(auto.Run("1.9.0", Now.AddHours(20)));
        Assert.True(auto.Run("1.9.0", Now.AddHours(24)));
        Assert.True(auto.Run("1.9.0", Now.AddDays(-30))); // o relógio do PC voltou: um backup "do futuro" não impede os próximos
    }

    [Fact]
    public void Damaged_library_never_becomes_a_backup()
    {
        using var temp = new TempDir();
        Library(temp.Path);
        Damage(temp.Path);

        Assert.ThrowsAny<Exception>(() => new AutoBackup(temp.Path).Run("1.9.0", Now));
        Assert.Empty(Directory.GetFiles(Path.Combine(temp.Path, "backups")));
    }

    [Fact]
    public void Keeps_the_last_week_and_one_a_week_for_a_month()
    {
        using var temp = new TempDir();
        Library(temp.Path);
        var folder = temp.Create("backups");
        File.WriteAllText(Path.Combine(folder, "antes-de-restaurar-2026-01-01-000000.zip"), "do usuário");
        File.WriteAllText(Path.Combine(folder, "automatico-meu.zip"), "do usuário");
        var auto = new AutoBackup(temp.Path);
        for (var day = 0; day < 60; day++)
        {
            auto.Run("1.9.0", Now.AddDays(day));
        }

        var kept = Directory.GetFiles(folder, "automatico-2*.zip").Order().ToList();
        Assert.InRange(kept.Count, 10, 12);
        Assert.EndsWith("automatico-2027-02-20-200000.zip", kept[^1]);
        Assert.EndsWith("automatico-2027-02-14-200000.zip", kept[^7]);
        Assert.True(File.Exists(Path.Combine(folder, "antes-de-restaurar-2026-01-01-000000.zip")));
        Assert.True(File.Exists(Path.Combine(folder, "automatico-meu.zip")));
    }

    [Fact]
    public void Latest_skips_files_that_do_not_open()
    {
        using var temp = new TempDir();
        Library(temp.Path);
        var auto = new AutoBackup(temp.Path);
        Assert.Null(auto.FindLatest());
        auto.Run("1.9.0", Now);
        File.WriteAllText(Path.Combine(temp.Path, "backups", "automatico-2027-01-01-000000.zip"), "metade");

        Assert.Equal(Now, auto.FindLatest()!.Info.CreatedAt);
    }

    [Fact]
    public void Starting_over_keeps_the_damaged_file()
    {
        using var temp = new TempDir();
        var repo = Library(temp.Path);
        Damage(temp.Path);

        var kept = new AutoBackup(temp.Path).SetAside(Now);

        Assert.True(File.Exists(kept));
        repo.Initialize();
        Assert.Empty(repo.GetAll());
    }
}
