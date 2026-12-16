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
}
