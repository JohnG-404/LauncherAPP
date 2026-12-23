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
