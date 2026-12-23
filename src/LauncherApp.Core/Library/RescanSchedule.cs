namespace LauncherApp.Core.Library;

/// <summary>
/// Quando escanear de novo sozinho: depois que um launcher instala ou remove algo, ao voltar para a janela e, com o app
/// parado na bandeja, de tempos em tempos.
/// </summary>
public sealed class RescanSchedule
{
    /// <summary>Uma instalação mexe em vários arquivos: espera ela sossegar.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Um download longo mexe nos arquivos o tempo todo: este é o intervalo mínimo entre escaneamentos por causa dele,
    /// menor com a janela à vista.
    /// </summary>
    public static readonly TimeSpan GapInBackground = TimeSpan.FromMinutes(10);

    public static readonly TimeSpan GapOnScreen = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan OnFocus = TimeSpan.FromMinutes(30);

    public static readonly TimeSpan Every = TimeSpan.FromHours(6);

    private DateTimeOffset? _changedAt;

    /// <summary>Algo foi instalado ou removido.</summary>
    public void Changed(DateTimeOffset now) => _changedAt = now;

    /// <summary>Um escaneamento começou: ele já vê o que mudou até aqui.</summary>
    public void Scanned() => _changedAt = null;

    /// <param name="lastScan">Início do último escaneamento; null = ainda não houve nesta abertura.</param>
    /// <param name="onScreen">A janela está à vista.</param>
    public bool IsDue(DateTimeOffset now, DateTimeOffset? lastScan, bool onScreen)
    {
        if (lastScan is not { } last)
        {
            return false; // o da abertura ainda vai rodar
        }

        return IsOlder(last, now, Every) || (_changedAt is { } changed && IsOlder(changed, now, Quiet) && IsOlder(last, now, onScreen ? GapOnScreen : GapInBackground));
    }

    /// <summary>O usuário voltou para a janela: o que mudou aparece já, sem esperar os intervalos.</summary>
    public bool IsDueOnFocus(DateTimeOffset now, DateTimeOffset? lastScan) =>
        lastScan is { } last && (_changedAt is not null || IsOlder(last, now, OnFocus));

    /// <summary>Passou o tempo, ou o relógio do computador andou para trás.</summary>
    public static bool IsOlder(DateTimeOffset since, DateTimeOffset now, TimeSpan time) => now - since >= time || now < since;
}
