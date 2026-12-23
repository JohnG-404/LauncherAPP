using LauncherApp.Core.Library;

namespace LauncherApp.Core.Updates;

/// <summary>Quando perguntar ao GitHub se há versão nova: no máximo uma vez por hora e, depois de uma falha, com 15 minutos de espera.</summary>
public sealed class UpdateSchedule
{
    /// <summary>De quanto em quanto tempo o app olha se já é hora. Menor que as esperas, para uma batida adiantada não custar outra hora.</summary>
    public static readonly TimeSpan Tick = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan AfterCheck = TimeSpan.FromHours(1);
    private static readonly TimeSpan AfterFailure = TimeSpan.FromMinutes(15);

    private DateTimeOffset? _last;
    private bool _failed;

    public bool IsDue(DateTimeOffset now) => _last is not { } last || RescanSchedule.IsOlder(last, now, _failed ? AfterFailure : AfterCheck);

    public void Checked(DateTimeOffset now, bool failed)
    {
        _last = now;
        _failed = failed;
    }
}
