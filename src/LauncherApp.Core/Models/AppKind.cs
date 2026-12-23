namespace LauncherApp.Core.Models;

/// <summary>Classificação usada nos filtros da biblioteca.</summary>
public enum AppKind
{
    App,
    Game,

    /// <summary>Driver, biblioteca ou outra parte que não se abre: fica fora da lista principal, mas dá para desinstalar.</summary>
    Component,
}
