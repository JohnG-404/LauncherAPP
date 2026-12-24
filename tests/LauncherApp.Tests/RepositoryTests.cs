using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Data;
using Microsoft.Data.Sqlite;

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
    public void Uninstalled_item_leaves_in_the_first_scan_without_it()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Game("1", "A"), Game("2", "B"), Game("3", "C")], Now);
        var uninstalled = new HashSet<string> { "steam:1", "steam:2" };

        // O "1" ainda aparece (desinstalação cancelada ou no meio): fica. O "3" sumiu sozinho: só é marcado.
        Assert.Equal(new ApplyScanResult(0, 1, 1, 1), repo.ApplyScan([Game("1", "A")], Now, uninstalled: uninstalled));
        Assert.Equal([("1", false), ("3", true)], repo.GetAll().Select(i => (i.Entry.SourceId, i.Missing)));
    }

    [Fact]
    public void Uninstalled_item_stays_when_its_source_could_not_be_read()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Game("1", "A")], Now);

        repo.ApplyScan([], Now, (_, _) => true, new HashSet<string> { "steam:1" });
        Assert.False(repo.GetAll().Single().Missing);
    }

    [Fact]
    public void Automatic_art_never_replaces_what_the_user_chose_meanwhile()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Game("1", "A"), Game("2", "B"), Game("3", "C")], Now);
        repo.SetCover("steam:1", "minha.png");
        repo.SetCover("steam:2", "", removedByUser: true);
        repo.SetWebIcon("steam:1", "meu.png", byUser: true);

        Assert.False(repo.FillCover("steam:1", "auto.png"));
        Assert.False(repo.FillCover("steam:2", "auto.png"));
        Assert.True(repo.FillCover("steam:3", ""));
        Assert.True(repo.FillCover("steam:3", "auto.png"));
        Assert.False(repo.FillWebIcon("steam:1", "auto.png"));
        Assert.True(repo.FillWebIcon("steam:3", "auto.png"));

        var items = repo.GetAll();
        Assert.Equal(["minha.png", "", "auto.png"], items.Select(i => i.CoverPath));
        Assert.Equal(["meu.png", null, "auto.png"], items.Select(i => i.WebIcon));
        Assert.False(items[2].NeedsIconCheck);
    }

    [Fact]
    public void Shortcut_folder_is_stored()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.AddManual(new AppEntry { Source = AppSource.Manual, SourceId = "x", Name = "X", ExePath = @"C:\X\x.exe", WorkingDirectory = @"D:\Dados" }, "-a", Now);

        Assert.Equal(@"D:\Dados", repo.GetAll().Single().Entry.WorkingDirectory);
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
    public void Opening_counts_as_use_and_an_older_session_does_not_take_its_place()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Game("1", "A")], Now);

        repo.RecordPlay("steam:1", Now, TimeSpan.Zero); // só abriu: já é recente, sem tempo de uso
        var item = repo.GetAll().Single();
        Assert.Equal(Now, item.LastPlayed);
        Assert.Equal(TimeSpan.Zero, item.PlayTime);

        // A sessão termina depois de outra abertura, mas começou antes: soma o tempo e a data mais nova fica.
        repo.RecordPlay("steam:1", Now.AddHours(-3), TimeSpan.FromMinutes(20));
        item = repo.GetAll().Single();
        Assert.Equal(Now, item.LastPlayed);
        Assert.Equal(TimeSpan.FromMinutes(20), item.PlayTime);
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
                ALTER TABLE app_prefs DROP COLUMN status;
                ALTER TABLE app_prefs DROP COLUMN rating;
                ALTER TABLE app_prefs DROP COLUMN notes;
                ALTER TABLE apps DROP COLUMN measured_bytes;
                ALTER TABLE apps DROP COLUMN measured_at;
                ALTER TABLE apps DROP COLUMN windows_used;
                ALTER TABLE collections DROP COLUMN rule;
                ALTER TABLE apps DROP COLUMN last_used;
                ALTER TABLE apps DROP COLUMN working_dir;
                ALTER TABLE app_prefs DROP COLUMN recent_removed_at;
                ALTER TABLE app_prefs DROP COLUMN run_as_admin;
                ALTER TABLE app_prefs DROP COLUMN cover_path;
                ALTER TABLE app_prefs DROP COLUMN play_seconds;
                ALTER TABLE app_prefs DROP COLUMN last_played;
                ALTER TABLE app_prefs DROP COLUMN web_icon;
                ALTER TABLE app_prefs DROP COLUMN web_icon_by_user;
                ALTER TABLE app_prefs DROP COLUMN icon_rules;
                ALTER TABLE app_prefs DROP COLUMN cover_removed;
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

    [Fact]
    public void Unseen_items_that_should_be_kept_are_not_marked_nor_removed()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Game("1", "A") with { InstallPath = @"D:\Steam\A" }, Game("2", "B") with { InstallPath = @"C:\Steam\B" }], Now);

        // Disco D: desconectado: o jogo 1 fica como estava, por quantos escaneamentos for preciso.
        bool Keep(AppSource source, string? path) => path?.StartsWith(@"D:\", StringComparison.Ordinal) == true;
        for (var i = 0; i < 3; i++)
        {
            repo.ApplyScan([Game("2", "B")], Now, Keep);
        }

        var a = repo.GetAll().Single(x => x.Entry.SourceId == "1");
        Assert.False(a.Missing);

        // Sem a proteção, segue a regra normal: marca e depois remove.
        repo.ApplyScan([Game("2", "B")], Now);
        repo.ApplyScan([Game("2", "B")], Now);
        Assert.Single(repo.GetAll());
    }

    [Fact]
    public void Kind_override_and_launch_args_are_saved()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Game("1", "A")], Now);

        repo.SetKindOverride("steam:1", AppKind.App);
        repo.SetLaunchArgs("steam:1", "  -windowed ");
        var item = repo.GetAll().Single();
        Assert.Equal(AppKind.App, item.Kind);
        Assert.Equal("-windowed", item.LaunchArgs);

        repo.SetKindOverride("steam:1", null);
        repo.SetLaunchArgs("steam:1", "");
        item = repo.GetAll().Single();
        Assert.Equal(AppKind.Game, item.Kind);
        Assert.Null(item.LaunchArgs);
    }

    [Fact]
    public void Status_rating_and_notes_survive_a_scan()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Game("1", "A"), Game("2", "B")], Now);
        var item = repo.GetAll()[0];
        Assert.Equal((null, null, null), (item.Status, item.Rating, item.Notes));

        repo.SetStatus(["steam:1", "steam:2"], GameStatus.Finished);
        repo.SetStatus(["steam:2"], null);
        repo.SetRating("steam:1", 9);
        repo.SetNotes("steam:1", "  Falta o final secreto.\r\n ");
        repo.ApplyScan([Game("1", "A"), Game("2", "B")], Now);
        item = repo.GetAll()[0];
        Assert.Equal((GameStatus.Finished, 5, "Falta o final secreto."), (item.Status, item.Rating, item.Notes));
        Assert.Null(repo.GetAll()[1].Status);

        repo.SetRating("steam:1", null);
        repo.SetNotes("steam:1", " ");
        item = repo.GetAll()[0];
        Assert.Null(item.Rating);
        Assert.Null(item.Notes);
    }

    [Fact]
    public void Collections_keep_the_order_chosen_by_the_user()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        var ids = new[] { "A", "B", "C" }.Select(n => repo.CreateCollection(n)).ToList();
        repo.SetCollectionOrder([ids[2], ids[0], ids[1]]);
        Assert.Equal(["C", "A", "B"], repo.GetCollections().Select(c => c.Name));

        repo.CreateCollection("D");
        repo.SetCollectionOrder([ids[1]]);
        Assert.Equal(["B", "C", "A", "D"], repo.GetCollections().Select(c => c.Name));
    }

    [Fact]
    public void Upgrades_a_v2_database_once()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "library.db");
        var repo = new LibraryRepository(path);
        repo.Initialize();
        repo.ApplyScan([Game("1", "A")], Now);
        repo.SetFavorite("steam:1", true);

        // Volta o banco para como ele era na v2.
        Execute(path, V3 + "ALTER TABLE app_prefs DROP COLUMN web_icon; DROP TABLE web_art; PRAGMA user_version = 2;");

        repo.Initialize();
        repo.Initialize();
        repo.SetWebIcon("steam:1", "web/a.png");
        var item = repo.GetAll().Single();
        Assert.True(item.Favorite);
        Assert.Equal("web/a.png", item.WebIcon);
    }

    [Fact]
    public void Failed_upgrade_leaves_the_database_as_it_was()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "library.db");
        var repo = new LibraryRepository(path);
        repo.Initialize();
        repo.ApplyScan([Game("1", "A")], Now);

        // Diz que é v2 mas já tem a coluna da v3: o passo da v3 falha no meio.
        Execute(path, "DROP TABLE web_art; PRAGMA user_version = 2;");
        Assert.Throws<SqliteException>(repo.Initialize);

        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "PRAGMA user_version";
        Assert.Equal(2L, (long)cmd.ExecuteScalar()!);
        Assert.Single(repo.GetAll());
    }

    /// <summary>Tira o que a v4, a v5, a v8, a v9 e a v10 acrescentaram.</summary>
    private const string V3 = "ALTER TABLE app_prefs DROP COLUMN status; ALTER TABLE app_prefs DROP COLUMN rating; ALTER TABLE app_prefs DROP COLUMN notes; ALTER TABLE apps DROP COLUMN measured_bytes; ALTER TABLE apps DROP COLUMN measured_at; ALTER TABLE apps DROP COLUMN windows_used; ALTER TABLE collections DROP COLUMN rule; ALTER TABLE apps DROP COLUMN last_used; ALTER TABLE app_prefs DROP COLUMN recent_removed_at; ALTER TABLE apps DROP COLUMN working_dir; ALTER TABLE app_prefs DROP COLUMN web_icon_by_user; ALTER TABLE app_prefs DROP COLUMN icon_rules; ALTER TABLE app_prefs DROP COLUMN cover_removed; ";

    [Fact]
    public void Upgrade_to_v4_rechecks_icons_but_keeps_the_current_one()
    {
        using var temp = new TempDir();
        var path = Path.Combine(temp.Path, "library.db");
        var repo = new LibraryRepository(path);
        repo.Initialize();
        repo.ApplyScan([Game("1", "A")], Now);
        repo.SetWebIcon("steam:1", "web/a.png");
        repo.SaveWebArt(new WebArtRecord("a", "icon", null, null, null, Now));
        Execute(path, V3 + "PRAGMA user_version = 3;");

        repo.Initialize();

        var item = repo.GetAll().Single();
        Assert.Equal("web/a.png", item.DisplayIcon);
        Assert.True(item.NeedsIconCheck);
        Assert.Null(repo.GetWebArt("a", "icon"));
    }

    [Fact]
    public void Icon_check_runs_once_and_never_overrides_the_user()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Game("1", "A")], Now);
        Assert.True(repo.GetAll().Single().NeedsIconCheck);

        repo.SetWebIcon("steam:1", "");
        Assert.False(repo.GetAll().Single().NeedsIconCheck);

        repo.ResetIconCheck("steam:1");
        Assert.True(repo.GetAll().Single().NeedsIconCheck);

        repo.SetWebIcon("steam:1", "", byUser: true);
        repo.ResetIconCheck("steam:1");
        Assert.False(repo.GetAll().Single().NeedsIconCheck);
    }

    [Fact]
    public void Cover_removed_by_the_user_is_remembered_until_another_is_set()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([Game("1", "A")], Now);

        repo.SetCover("steam:1", "", removedByUser: true);
        Assert.True(repo.GetAll().Single().CoverRemovedByUser);

        repo.SetCover("steam:1", "covers/1.jpg");
        Assert.False(repo.GetAll().Single().CoverRemovedByUser);
    }

    [Fact]
    public void Miss_expires_after_30_days_or_when_a_key_is_added()
    {
        var plain = new WebArtRecord("a", "cover", null, null, null, Now);
        var withKey = plain with { Source = ArtMiss.WithSteamGridDb };
        Assert.True(ArtMiss.StillValid(plain, hasSteamGridKey: false, Now.AddDays(29)));
        Assert.False(ArtMiss.StillValid(plain, hasSteamGridKey: false, Now.AddDays(31)));
        Assert.False(ArtMiss.StillValid(plain, hasSteamGridKey: true, Now.AddDays(1)));
        Assert.True(ArtMiss.StillValid(withKey, hasSteamGridKey: true, Now.AddDays(1)));
    }

    private static void Execute(string path, string sql)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }
}
