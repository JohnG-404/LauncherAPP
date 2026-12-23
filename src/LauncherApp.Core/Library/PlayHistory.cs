namespace LauncherApp.Core.Library;

/// <summary>Uma partida que já terminou.</summary>
/// <param name="Name">O nome na biblioteca ou, se o jogo já saiu dela, o que ele tinha na época.</param>
public sealed record PlayRecord(string AppKey, string Name, DateTimeOffset StartedAt, TimeSpan Duration);

/// <summary>Contas do histórico de partidas, sempre em dias do relógio de quem usa.</summary>
public static class PlayHistory
{
    /// <summary>Quanto foi jogado em cada um dos últimos dias, do mais antigo até hoje. Uma partida que passa da meia-noite conta nos dois.</summary>
    public static IReadOnlyList<(DateOnly Day, TimeSpan Time)> PerDay(IEnumerable<PlayRecord> records, DateOnly today, int days)
    {
        var first = today.AddDays(1 - days);
        var totals = new TimeSpan[days];
        foreach (var record in records)
        {
            var start = record.StartedAt.LocalDateTime;
            var end = start + record.Duration;
            while (start < end)
            {
                var next = start.Date.AddDays(1);
                var index = DateOnly.FromDateTime(start).DayNumber - first.DayNumber;
                if (index >= 0 && index < days)
                {
                    totals[index] += (next < end ? next : end) - start;
                }

                start = next;
            }
        }

        return totals.Select((time, i) => (first.AddDays(i), time)).ToList();
    }

    /// <summary>O total de cada jogo nas partidas, do mais jogado para o menos.</summary>
    public static IReadOnlyList<(string Name, TimeSpan Time)> PerGame(IEnumerable<PlayRecord> records) =>
        records.GroupBy(r => r.AppKey, StringComparer.Ordinal)
            .Select(g => (g.First().Name, Time: g.Aggregate(TimeSpan.Zero, (sum, r) => sum + r.Duration)))
            .OrderByDescending(g => g.Time)
            .ToList();
}
