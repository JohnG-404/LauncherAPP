using System.Collections.ObjectModel;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.Tests;

public class LibraryViewTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("abcd", "abcd", 0)]
    [InlineData("abcd", "acd", 1)]
    [InlineData("acd", "abcd", 1)]
    [InlineData("abcd", "dabc", 1)]
    [InlineData("abcd", "", 4)]
    [InlineData("", "ab", 2)]
    [InlineData("abc", "cxa", 3)]
    public void Sync_reaches_the_wanted_list_touching_only_what_changed(string from, string to, int changes)
    {
        var letters = "abcdx".ToDictionary(c => c, c => new object());
        var target = new ObservableCollection<object>(from.Select(c => letters[c]));
        var count = 0;
        target.CollectionChanged += (_, _) => count++;

        CollectionSync.Apply(target, to.Select(c => letters[c]).ToList());

        Assert.Equal(to.Select(c => letters[c]), target);
        Assert.Equal(changes, count);
    }

    [Theory]
    [InlineData(LibrarySort.Name, "Ábaco,Bola,Casa")]
    [InlineData(LibrarySort.LastPlayed, "Casa,Bola,Ábaco")]
    [InlineData(LibrarySort.PlayTime, "Bola,Ábaco,Casa")]
    [InlineData(LibrarySort.InstalledAt, "Bola,Casa,Ábaco")]
    [InlineData(LibrarySort.Size, "Casa,Ábaco,Bola")]
    public void Sort_puts_the_biggest_first_and_unknown_last(LibrarySort sort, string expected)
    {
        LibraryItem[] items =
        [
            Item("Bola", size: null, installed: Now, played: Now.AddDays(-2), time: 5),
            Item("Ábaco", size: 10, installed: null, played: null, time: 0),
            Item("Casa", size: 20, installed: Now.AddDays(-1), played: Now, time: 0),
        ];

        Assert.Equal(expected, string.Join(",", LibraryOrder.Apply(items, i => i, sort).Select(i => i.DisplayName)));
    }

    [Theory]
    [InlineData(151, 1)]
    [InlineData(304, 2)]
    [InlineData(455.999, 3)]
    [InlineData(10, 1)]
    public void Columns_fit_the_width(double width, int expected) => Assert.Equal(expected, CoverGrid.Columns(width, 152));

    // Linhas: vitrine, título, 3 capas, 1 capa, título, 2 capas.
    [Theory]
    [InlineData(2, 0, GridMove.Right, 2, 1)]
    [InlineData(2, 2, GridMove.Right, 3, 0)]
    [InlineData(3, 0, GridMove.Right, 5, 0)]
    [InlineData(5, 0, GridMove.Left, 3, 0)]
    [InlineData(3, 0, GridMove.Left, 2, 2)]
    [InlineData(2, 2, GridMove.Down, 3, 0)]
    [InlineData(5, 1, GridMove.Up, 3, 0)]
    [InlineData(2, 1, GridMove.RowEnd, 2, 2)]
    [InlineData(2, 1, GridMove.RowStart, 2, 0)]
    public void Arrows_go_to_the_neighbour_cover(int row, int column, GridMove move, int toRow, int toColumn) =>
        Assert.Equal((toRow, toColumn), CoverGrid.Move([0, 0, 3, 1, 0, 2], row, column, move));

    [Theory]
    [InlineData(2, 0, GridMove.Left)]
    [InlineData(2, 1, GridMove.Up)]
    [InlineData(5, 1, GridMove.Right)]
    [InlineData(5, 0, GridMove.Down)]
    public void Arrows_stop_at_the_ends(int row, int column, GridMove move) =>
        Assert.Null(CoverGrid.Move([0, 0, 3, 1, 0, 2], row, column, move));

    [Fact]
    public void Rescan_waits_for_the_installation_to_settle()
    {
        var schedule = new RescanSchedule();
        var last = Now.AddHours(-1);
        Assert.False(schedule.IsDue(Now, last, onScreen: true));

        schedule.Changed(Now);
        Assert.False(schedule.IsDue(Now.AddSeconds(5), last, onScreen: true));
        schedule.Changed(Now.AddSeconds(15));
        Assert.False(schedule.IsDue(Now.AddSeconds(25), last, onScreen: true));
        Assert.True(schedule.IsDue(Now.AddSeconds(40), last, onScreen: true));

        // Escaneou agora há pouco: espera o intervalo, maior na bandeja.
        Assert.False(schedule.IsDue(Now.AddSeconds(40), Now, onScreen: true));
        Assert.True(schedule.IsDue(Now.AddMinutes(2), Now, onScreen: true));
        Assert.False(schedule.IsDue(Now.AddMinutes(2), Now, onScreen: false));
        Assert.True(schedule.IsDue(Now.AddMinutes(11), Now, onScreen: false));

        schedule.Scanned();
        Assert.False(schedule.IsDue(Now.AddMinutes(11), Now, onScreen: true));
    }

    [Fact]
    public void Rescan_runs_from_time_to_time_but_not_before_the_first()
    {
        var schedule = new RescanSchedule();
        Assert.False(schedule.IsDue(Now, null, onScreen: false));
        Assert.False(schedule.IsDue(Now, Now.AddHours(-5), onScreen: false));
        Assert.True(schedule.IsDue(Now, Now.AddHours(-7), onScreen: false));
        Assert.True(schedule.IsDue(Now, Now.AddHours(2), onScreen: false)); // o relógio andou para trás
    }

    [Fact]
    public void Coming_back_to_the_window_rescans_when_something_changed_or_it_has_been_a_while()
    {
        var schedule = new RescanSchedule();
        Assert.False(schedule.IsDueOnFocus(Now, null));
        Assert.False(schedule.IsDueOnFocus(Now, Now.AddMinutes(-20)));
        Assert.True(schedule.IsDueOnFocus(Now, Now.AddMinutes(-31)));
        schedule.Changed(Now);
        Assert.True(schedule.IsDueOnFocus(Now, Now.AddMinutes(-20)));
    }

    private static LibraryItem Item(string name, long? size, DateTimeOffset? installed, DateTimeOffset? played, int time) => new()
    {
        Entry = new AppEntry { Source = AppSource.Manual, SourceId = name, Name = name, SizeBytes = size, InstalledAt = installed },
        LastPlayed = played,
        PlayTime = TimeSpan.FromHours(time),
    };
}
