using LauncherApp.Core.Models;
using LauncherApp.Data;

namespace LauncherApp.Tests;

public class CollectionsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static LibraryRepository NewRepo(TempDir temp)
    {
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        return repo;
    }

    [Fact]
    public void Collections_keep_order_and_ignore_duplicates()
    {
        using var temp = new TempDir();
        var repo = NewRepo(temp);
        var id = repo.CreateCollection(" Para jogar ");
        repo.AddToCollection(id, "steam:730");
        repo.AddToCollection(id, "epic:fortnite");
        repo.AddToCollection(id, "steam:730");

        var collection = Assert.Single(repo.GetCollections());
        Assert.Equal("Para jogar", collection.Name);
        Assert.Equal(["steam:730", "epic:fortnite"], collection.AppKeys);

        repo.RemoveFromCollection(id, "steam:730");
        repo.RenameCollection(id, "Fim de semana");
        Assert.Equal(("Fim de semana", 1), (repo.GetCollections()[0].Name, repo.GetCollections()[0].AppKeys.Count));

        repo.DeleteCollection(id);
        Assert.Empty(repo.GetCollections());
    }

    [Fact]
    public void Manual_items_survive_scans_and_keep_launch_args()
    {
        using var temp = new TempDir();
        var repo = NewRepo(temp);
        var manual = new AppEntry { Source = AppSource.Manual, SourceId = @"d:\jogos\retro\retro.exe", Name = "Retro", Kind = AppKind.Game, ExePath = @"D:\Jogos\Retro\retro.exe" };
        repo.AddManual(manual, "-fullscreen", Now);

        repo.ApplyScan([], Now);
        repo.ApplyScan([], Now);

        var item = Assert.Single(repo.GetAll());
        Assert.False(item.Missing);
        Assert.Equal("-fullscreen", item.LaunchArgs);

        repo.RemoveManual(manual.Key);
        Assert.Empty(repo.GetAll());
    }

    [Fact]
    public void Only_manual_items_go_through_add_manual()
    {
        using var temp = new TempDir();
        var repo = NewRepo(temp);
        Assert.Throws<ArgumentException>(() => repo.AddManual(new AppEntry { Source = AppSource.Steam, SourceId = "1", Name = "A" }, null, Now));
    }

    [Fact]
    public void Hidden_flag_is_stored()
    {
        using var temp = new TempDir();
        var repo = NewRepo(temp);
        repo.ApplyScan([new AppEntry { Source = AppSource.Steam, SourceId = "1", Name = "A" }], Now);
        repo.SetHidden("steam:1", true);
        Assert.True(repo.GetAll()[0].Hidden);
        repo.SetHidden("steam:1", false);
        Assert.False(repo.GetAll()[0].Hidden);
    }
}
