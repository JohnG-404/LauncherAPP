using LauncherApp.Core.Updates;

namespace LauncherApp.Tests;

public class UpdateScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 0, 7, 0, TimeSpan.Zero);

    [Fact]
    public void Checks_right_away_and_then_at_most_once_an_hour()
    {
        var schedule = new UpdateSchedule();
        Assert.True(schedule.IsDue(Now));
        schedule.Checked(Now, failed: false);
        Assert.False(schedule.IsDue(Now.AddMinutes(59)));
        Assert.True(schedule.IsDue(Now.AddMinutes(60)));
        Assert.True(schedule.IsDue(Now.AddHours(-2))); // o relógio andou para trás
    }

    [Fact]
    public void A_failure_is_tried_again_sooner_but_not_at_once()
    {
        var schedule = new UpdateSchedule();
        schedule.Checked(Now, failed: true);
        Assert.False(schedule.IsDue(Now.AddMinutes(5)));
        Assert.True(schedule.IsDue(Now.AddMinutes(15)));
    }

    /// <summary>O caso que motivou a regra: o app aberto às 00:07 e a versão publicada às 00:37.</summary>
    [Fact]
    public void A_release_published_with_the_app_open_is_found_in_about_an_hour()
    {
        var schedule = new UpdateSchedule();
        schedule.Checked(Now, failed: false);
        var published = Now.AddMinutes(30);
        var time = Now;
        while (time < published || !schedule.IsDue(time))
        {
            time += UpdateSchedule.Tick;
        }

        Assert.True(time - published <= TimeSpan.FromHours(1));
    }
}
