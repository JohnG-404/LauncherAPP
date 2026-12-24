using System.Text.Json;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.Tests;

public class MeasuredPlaysTests
{
    private const string File = """
        [
          { "id": "a", "jogoId": "steam.570", "jogoNome": "Dota 2", "inicio": "2026-12-20T20:00:00-03:00", "fpsMedio": 100.4, "umPorCentoBaixo": 61.2, "fpsPorSegundo": [1, 2] },
          { "id": "b", "jogoId": "steam.570", "jogoNome": "Dota 2", "inicio": "2026-12-23T20:00:00-03:00", "fpsMedio": 142.3, "umPorCentoBaixo": 98.1 },
          { "id": "c", "jogoId": "epic.Fortnite", "jogoNome": "Fortnite", "inicio": "2026-12-22T20:00:00-03:00", "fpsMedio": 200 },
          { "id": "d", "jogoId": "manual.0a1b2c", "jogoNome": "Pokémon™  Clone", "inicio": "2026-12-21T20:00:00-03:00", "fpsMedio": 60, "umPorCentoBaixo": 0 },
          { "id": "e", "jogoId": "steam.1", "jogoNome": "Sem medida", "inicio": "2026-12-21T20:00:00-03:00", "fpsMedio": 0 },
          { "id": "f", "jogoId": 7, "jogoNome": null, "inicio": "ontem", "fpsMedio": "60" },
          null, 3
        ]
        """;

    [Fact]
    public void Shows_the_newest_play_of_the_same_store_game()
    {
        var play = MeasuredPlays.Parse(File).Latest(Item(AppSource.Steam, "570", "Outro nome"));

        Assert.Equal(new MeasuredPlay(new DateTimeOffset(2026, 12, 23, 20, 0, 0, TimeSpan.FromHours(-3)), 142.3, 98.1), play);
    }

    [Fact]
    public void Falls_back_to_the_same_name()
    {
        var plays = MeasuredPlays.Parse(File);

        Assert.Equal(200, plays.Latest(Item(AppSource.Registry, "x", "FORTNITE"))!.AverageFps);
        Assert.Null(plays.Latest(Item(AppSource.Registry, "x", "Fortnite 2")));
        var renamed = Item(AppSource.Folder, "y", "game.exe") with { CustomName = "Pokemon Clone" };
        Assert.Equal((60, null), (plays.Latest(renamed)!.AverageFps, plays.Latest(renamed)!.OnePercentLow));
    }

    [Fact]
    public void Ignores_apps_and_what_it_does_not_understand()
    {
        var plays = MeasuredPlays.Parse(File);

        Assert.Null(plays.Latest(Item(AppSource.Steam, "570", "Dota 2") with { KindOverride = AppKind.App }));
        Assert.Null(plays.Latest(Item(AppSource.Steam, "1", "Sem medida")));
        Assert.Null(plays.Latest(Item(AppSource.Manual, "z", "™")));
        Assert.Null(MeasuredPlays.Parse("{}").Latest(Item(AppSource.Steam, "570", "Dota 2")));
        Assert.ThrowsAny<JsonException>(() => MeasuredPlays.Parse("[ {"));
    }

    private static LibraryItem Item(AppSource source, string id, string name) =>
        new() { Entry = new AppEntry { Source = source, SourceId = id, Name = name, Kind = AppKind.Game } };
}
