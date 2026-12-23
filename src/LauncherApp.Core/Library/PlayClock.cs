namespace LauncherApp.Core.Library;

/// <summary>
/// Conta uma partida descontando o tempo em que o PC ficou suspenso. Quem mede chama <see cref="Tick"/> a cada poucos
/// segundos; se passou muito mais do que isso, o PC dormiu (ou o relógio mudou) e o intervalo não é tempo de jogo.
/// </summary>
/// <param name="startedAt">Quando a partida começou.</param>
/// <param name="now">Agora: a partida pode ter começado antes, se o app fechou no meio dela.</param>
public sealed class PlayClock(DateTimeOffset startedAt, DateTimeOffset now)
{
    /// <summary>Bem acima do intervalo entre duas chamadas, para um PC ocupado não perder tempo de jogo.</summary>
    public static readonly TimeSpan MaxGap = TimeSpan.FromMinutes(1);

    private DateTimeOffset _last = now;

    /// <summary>O começo da partida, adiantado pelo tempo suspenso: do começo até agora é só o que foi jogado.</summary>
    public DateTimeOffset StartedAt { get; private set; } = startedAt;

    /// <returns>True quando descontou um intervalo, e o começo da partida mudou.</returns>
    public bool Tick(DateTimeOffset now)
    {
        var gap = now - _last;
        _last = now;
        if (gap >= TimeSpan.Zero && gap <= MaxGap)
        {
            return false;
        }

        StartedAt += gap;
        return true;
    }
}
