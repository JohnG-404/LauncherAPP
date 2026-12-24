using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Data;

namespace LauncherApp.Tests;

public class AutomaticCollectionTests
{
    private const long Gb = 1024L * 1024 * 1024;
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);

    private static LibraryItem Item(string name, AppKind kind = AppKind.Game, int? usedMonthsAgo = null, int installedMonthsAgo = 24, long? size = null) => new()
    {
        Entry = new AppEntry { Source = AppSource.Steam, SourceId = name, Name = name, Kind = kind, InstalledAt = Now.AddMonths(-installedMonthsAgo), SizeBytes = size },
        LastPlayed = usedMonthsAgo is { } months ? Now.AddMonths(-months) : null,
    };

    private static readonly LibraryItem[] Items =
    [
        Item("Nunca"), Item("Antigo", usedMonthsAgo: 9), Item("Atual", usedMonthsAgo: 1, size: 60 * Gb), Item("Novo", installedMonthsAgo: 0, size: 5 * Gb),
        Item("Programa", AppKind.App), Item("Driver", AppKind.Component), Item("Escondido") with { Hidden = true },
    ];

    private static string Names(CollectionRule rule) => string.Join(", ", rule.Apply(Items, Now).Select(i => i.DisplayName));

    [Fact]
    public void Rules_choose_items_in_a_useful_order()
    {
        Assert.Equal("Novo, Nunca", Names(new(CollectionRuleKind.NeverUsed, Only: AppKind.Game)));
        Assert.Equal("Novo, Nunca, Programa", Names(new(CollectionRuleKind.NeverUsed)));
        Assert.Equal("Nunca, Antigo", Names(new(CollectionRuleKind.UnusedFor, 6)));
        Assert.Equal("Atual", Names(new(CollectionRuleKind.UsedWithin, 3)));
        Assert.Equal("Novo", Names(new(CollectionRuleKind.InstalledWithin, 1)));
        Assert.Equal("Atual, Novo", Names(new(CollectionRuleKind.LargerThan, 5)));
        Assert.Equal("", Names(new(CollectionRuleKind.LargerThan, 5, AppKind.App)));
    }

    [Fact]
    public void Rules_are_written_and_read_back()
    {
        foreach (var rule in new CollectionRule[] { new(CollectionRuleKind.NeverUsed), new(CollectionRuleKind.UnusedFor, 6, AppKind.Game), new(CollectionRuleKind.LargerThan, 50, AppKind.App) })
        {
            Assert.Equal(rule, CollectionRule.Parse(rule.Serialize()));
        }

        Assert.Equal("UnusedFor:6:Game", new CollectionRule(CollectionRuleKind.UnusedFor, 6, AppKind.Game).Serialize());
        foreach (var unknown in new[] { null, "", "UnusedFor", "Outra:1:", "UnusedFor:x:", "UnusedFor:-1:", "UnusedFor:1:Outro", "99:1:" })
        {
            Assert.Null(CollectionRule.Parse(unknown));
        }
    }

    [Fact]
    public void The_library_keeps_automatic_collections_apart()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        var manual = repo.CreateCollection("Manual");
        var rule = new CollectionRule(CollectionRuleKind.NeverUsed, 0, AppKind.Game);
        var auto = repo.CreateCollection("Nunca jogados", rule);

        var changed = new CollectionRule(CollectionRuleKind.UnusedFor, 12);
        repo.UpdateCollection(auto, " Parados ", changed);
        repo.UpdateCollection(manual, "Não muda", changed); // uma coleção comum não vira automática

        var collections = repo.GetCollections();
        Assert.Equal(["Manual", "Parados"], collections.Select(c => c.Name));
        Assert.Equal([false, true], collections.Select(c => c.IsAutomatic));
        Assert.Equal([null, changed], collections.Select(c => c.Rule));
    }

    [Fact]
    public void Many_items_change_at_once()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        var entries = new[] { "a", "b", "c" }.Select(n => new AppEntry { Source = AppSource.Steam, SourceId = n, Name = n }).ToList();
        repo.ApplyScan(entries, Now);
        string[] two = [entries[2].Key, entries[0].Key];

        repo.SetFavorite(two, true);
        repo.SetHidden(two, true);
        Assert.Equal([true, false, true], repo.GetAll().OrderBy(i => i.DisplayName).Select(i => i.Favorite && i.Hidden));
        repo.SetHidden(two, false);
        Assert.DoesNotContain(repo.GetAll(), i => i.Hidden);

        var id = repo.CreateCollection("Juntos");
        repo.AddToCollection(id, two);
        repo.AddToCollection(id, entries.Select(e => e.Key));
        Assert.Equal([two[0], two[1], entries[1].Key], repo.GetCollections()[0].AppKeys);
        repo.RemoveFromCollection(id, two);
        Assert.Equal([entries[1].Key], repo.GetCollections()[0].AppKeys);
    }
}
