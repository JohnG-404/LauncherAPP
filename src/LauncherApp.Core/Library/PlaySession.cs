namespace LauncherApp.Core.Library;

/// <summary>
/// Uma partida em andamento, guardada no banco enquanto o jogo roda: se o app fechar no meio, o tempo até
/// <paramref name="LastSeenAt"/> não se perde.
/// </summary>
public sealed record PlaySession(string AppKey, DateTimeOffset StartedAt, DateTimeOffset LastSeenAt)
{
    /// <summary>
    /// O jogo que está rodando agora é o mesmo de quando o app fechou, e não uma partida aberta depois.
    /// </summary>
    /// <param name="processStart">Quando o processo mais antigo do jogo começou; null se ele não está rodando.</param>
    public bool ContinuesIn(DateTimeOffset? processStart) => processStart <= LastSeenAt;
}
