using LauncherApp.Core.Models;
using LauncherApp.Data;

namespace LauncherApp.Tests;

public class RepositoryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static AppEntry Game(string id, string name, string? icon = null) =>
        new() { Source = AppSource.Steam, SourceId = id, Name = name, Kind = AppKind.Game, IconSource = icon, InstalledAt = Now };

    [Fact]
    public void Scan_adds_then_updates()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();

        Assert.Equal(new ApplyScanResult(2, 0, 0, 0), repo.ApplyScan([Game("1", "A"), Game("2", "B")], Now));
        Assert.Equal(new ApplyScanResult(0, 2, 0, 0), repo.ApplyScan([Game("1", "A2"), Game("2", "B")], Now));

        var items = repo.GetAll();
        Assert.Equal(["A2", "B"], items.Select(i => i.DisplayName));
        Assert.Equal(Now, items[0].Entry.InstalledAt);
    }

    [Fact]
    public void Missing_item_is_kept_one_scan_then_removed()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Game("1", "A"), Game("2", "B")], Now);

        Assert.Equal(1, repo.ApplyScan([Game("1", "A")], Now).MarkedMissing);
        Assert.True(repo.GetAll().Single(i => i.Entry.SourceId == "2").Missing);

        Assert.Equal(1, repo.ApplyScan([Game("1", "A")], Now).Removed);
        Assert.Single(repo.GetAll());
    }

    [Fact]
    public void Favorites_survive_rescans_and_icon_resets_when_source_changes()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Game("1", "A", icon: "a.exe")], Now);
        repo.SetFavorite("steam:1", true);
        repo.SetIconPath("steam:1", "cache/a.png");

        repo.ApplyScan([Game("1", "A", icon: "a.exe")], Now);
        Assert.Equal("cache/a.png", repo.GetAll()[0].Entry.IconPath);
        Assert.True(repo.GetAll()[0].Favorite);

        repo.ApplyScan([Game("1", "A", icon: "b.exe")], Now);
        Assert.Null(repo.GetAll()[0].Entry.IconPath);
    }

    [Fact]
    public void Initialize_is_idempotent()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "sub", "library.db"));
        repo.Initialize();
        repo.Initialize();
        Assert.Empty(repo.GetAll());
    }

    [Fact]
    public void Personal_touches_and_play_time_are_kept()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Game("1", "A")], Now);

        repo.SetCustomName("steam:1", "  Meu jogo ");
        repo.SetCustomIcon("steam:1", "icons/custom.png");
        repo.SetCover("steam:1", "covers/1.jpg");
        repo.SetRunAsAdmin("steam:1", true);
        repo.RecordPlay("steam:1", Now, TimeSpan.FromMinutes(30));
        repo.RecordPlay("steam:1", Now.AddDays(1), TimeSpan.FromMinutes(15));
        repo.ApplyScan([Game("1", "A")], Now);

        var item = repo.GetAll().Single();
        Assert.Equal("Meu jogo", item.DisplayName);
        Assert.Equal("icons/custom.png", item.CustomIcon);
        Assert.Equal("covers/1.jpg", item.CoverPath);
        Assert.True(item.RunAsAdmin);
        Assert.Equal(TimeSpan.FromMinutes(45), item.PlayTime);
        Assert.Equal(Now.AddDays(1), item.LastPlayed);

        repo.SetCustomName("steam:1", " ");
        Assert.Equal("A", repo.GetAll().Single().DisplayName);
    }

    [Fact]
    public void Version_1_database_is_upgraded_without_losing_favorites()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "library.db");
        var repo = new LibraryRepository(path);
        repo.Initialize();
        repo.ApplyScan([Game("1", "A")], Now);
        repo.SetFavorite("steam:1", true);

        // volta o banco para o formato da versão 1.x
        using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False"))
        {
            db.Open();
            using var cmd = db.CreateCommand();
            cmd.CommandText = """
                ALTER TABLE app_prefs DROP COLUMN run_as_admin;
                ALTER TABLE app_prefs DROP COLUMN cover_path;
                ALTER TABLE app_prefs DROP COLUMN play_seconds;
                ALTER TABLE app_prefs DROP COLUMN last_played;
                ALTER TABLE app_prefs DROP COLUMN web_icon;
                DROP TABLE web_art;
                PRAGMA user_version = 1;
                """;
            cmd.ExecuteNonQuery();
        }

        repo.Initialize();
        var item = repo.GetAll().Single();
        Assert.True(item.Favorite);
        Assert.Equal(TimeSpan.Zero, item.PlayTime);
        repo.RecordPlay("steam:1", Now, TimeSpan.FromSeconds(90));
        Assert.Equal(90, repo.GetAll().Single().PlayTime.TotalSeconds);
    }
}
