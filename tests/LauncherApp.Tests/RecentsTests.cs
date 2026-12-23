using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Data;

namespace LauncherApp.Tests;

public class RecentsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 20, 0, 0, TimeSpan.Zero);

    private static AppEntry Game(string id, DateTimeOffset? lastUsed = null) =>
        new() { Source = AppSource.Steam, SourceId = id, Name = "Jogo " + id, Kind = AppKind.Game, LastUsed = lastUsed };

    private static LibraryRepository Library(TempDir temp, params AppEntry[] entries)
    {
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan(entries, Now);
        return repo;
    }

    private static IEnumerable<string> Recent(LibraryRepository repo) => Recents.Of(repo.GetAll(), i => i, 8).Select(i => i.Entry.SourceId);

    [Fact]
    public void Removed_item_leaves_recents_until_it_is_opened_again()
    {
        using var temp = new TempDir();
        var repo = Library(temp, Game("1"), Game("2"));
        repo.RecordPlay("steam:1", Now, TimeSpan.FromHours(1));
        repo.RecordPlay("steam:2", Now.AddMinutes(-5), TimeSpan.Zero);
        Assert.Equal(["1", "2"], Recent(repo));

        repo.SetRemovedFromRecents("steam:1", Now.AddMinutes(1));
        Assert.Equal(["2"], Recent(repo));
        Assert.Equal((Now, TimeSpan.FromHours(1)), (repo.GetAll()[0].LastPlayed, repo.GetAll()[0].PlayTime)); // nada se perde

        repo.RecordPlay("steam:1", Now.AddHours(1), TimeSpan.Zero);
        Assert.Equal(["1", "2"], Recent(repo));
    }

    [Fact]
    public void Removing_can_be_undone()
    {
        using var temp = new TempDir();
        var repo = Library(temp, Game("1"));
        repo.RecordPlay("steam:1", Now, TimeSpan.Zero);
        repo.SetRemovedFromRecents("steam:1", Now);
        Assert.Empty(Recent(repo));

        repo.SetRemovedFromRecents("steam:1", null);
        Assert.Equal(["1"], Recent(repo));
    }

    [Fact]
    public void The_last_use_is_the_newest_between_steam_and_the_app()
    {
        using var temp = new TempDir();
        var repo = Library(temp, Game("1", Now.AddDays(-3)), Game("2", Now.AddDays(-1)), Game("3"));
        repo.RecordPlay("steam:1", Now, TimeSpan.Zero);
        repo.RecordPlay("steam:2", Now.AddDays(-9), TimeSpan.Zero);

        Assert.Equal([Now, Now.AddDays(-1), null], repo.GetAll().Select(i => i.LastPlayed));
        Assert.Equal(["1", "2"], Recent(repo));
    }

    [Fact]
    public void A_scan_that_cannot_read_the_date_keeps_the_known_one()
    {
        using var temp = new TempDir();
        var repo = Library(temp, Game("1", Now));

        repo.ApplyScan([Game("1")], Now.AddDays(1));

        Assert.Equal(Now, repo.GetAll().Single().LastPlayed);
    }
}
