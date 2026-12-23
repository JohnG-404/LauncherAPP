using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Data;

namespace LauncherApp.Tests;

public class PlaySessionTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Minimum = TimeSpan.FromSeconds(30);

    private static LibraryRepository Library(TempDir temp)
    {
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([new AppEntry { Source = AppSource.Steam, SourceId = "1", Name = "A", Kind = AppKind.Game }], Start);
        return repo;
    }

    [Fact]
    public void Session_survives_the_app_closing_in_the_middle_of_the_game()
    {
        using var temp = new TempDir();
        var repo = Library(temp);
        repo.StartSession("steam:1", Start);
        repo.TouchSessions(["steam:1"], Start.AddMinutes(40));

        // o app fechou; outra abertura lê do disco
        var open = new LibraryRepository(Path.Combine(temp.Path, "library.db")).GetOpenSessions().Single();

        Assert.Equal(new PlaySession("steam:1", Start, Start.AddMinutes(40)), open);
    }

    [Fact]
    public void Ending_a_session_adds_its_time_once()
    {
        using var temp = new TempDir();
        var repo = Library(temp);
        repo.StartSession("steam:1", Start);

        repo.EndSession("steam:1", Start, Start.AddMinutes(25), Minimum);

        Assert.Empty(repo.GetOpenSessions());
        var item = repo.GetAll().Single();
        Assert.Equal(TimeSpan.FromMinutes(25), item.PlayTime);
        Assert.Equal(Start, item.LastPlayed);
    }

    [Fact]
    public void Session_shorter_than_the_minimum_is_dropped()
    {
        using var temp = new TempDir();
        var repo = Library(temp);
        repo.StartSession("steam:1", Start);

        repo.EndSession("steam:1", Start, Start.AddSeconds(10), Minimum);

        Assert.Empty(repo.GetOpenSessions());
        Assert.Equal(TimeSpan.Zero, repo.GetAll().Single().PlayTime);
    }

    [Fact]
    public void Time_with_the_pc_asleep_does_not_count()
    {
        using var temp = new TempDir();
        var repo = Library(temp);
        repo.StartSession("steam:1", Start);
        var clock = new PlayClock(Start, Start);
        var now = Start;
        for (var i = 0; i < 60; i++) // 10 minutos de jogo
        {
            Assert.False(clock.Tick(now += TimeSpan.FromSeconds(10)));
        }

        Assert.True(clock.Tick(now += TimeSpan.FromHours(8)));
        repo.MoveSession("steam:1", clock.StartedAt, now);
        Assert.Equal(new PlaySession("steam:1", Start.AddHours(8), now), repo.GetOpenSessions().Single());

        Assert.False(clock.Tick(now += TimeSpan.FromSeconds(20)));
        repo.EndSession("steam:1", clock.StartedAt, now, Minimum);
        Assert.Equal(new TimeSpan(0, 10, 20), repo.GetAll().Single().PlayTime);
    }

    [Fact]
    public void Clock_set_back_does_not_lose_time()
    {
        var clock = new PlayClock(Start, Start.AddMinutes(5));

        Assert.True(clock.Tick(Start.AddMinutes(5).AddHours(-1)));

        Assert.Equal(TimeSpan.FromMinutes(5), Start.AddMinutes(5).AddHours(-1) - clock.StartedAt);
    }

    [Theory]
    [InlineData(-5, true)] // já rodava quando o app fechou: é a mesma partida
    [InlineData(40, false)] // o jogo foi aberto de novo depois: é outra
    [InlineData(null, false)] // não está rodando
    public void Game_still_running_continues_the_same_session(int? processStartMinute, bool continues)
    {
        var session = new PlaySession("steam:1", Start, Start.AddMinutes(30));
        DateTimeOffset? processStart = processStartMinute is { } m ? Start.AddMinutes(m) : null;

        Assert.Equal(continues, session.ContinuesIn(processStart));
    }
}
