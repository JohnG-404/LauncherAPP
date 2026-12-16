namespace LauncherApp.Core.Models;

public static class AppSourceExtensions
{
    /// <summary>Origens que só distribuem jogos; itens delas entram como jogo por padrão.</summary>
    public static bool IsGameStore(this AppSource source) =>
        source is AppSource.Steam or AppSource.Epic or AppSource.Gog;

    public static AppKind DefaultKind(this AppSource source) =>
        source.IsGameStore() ? AppKind.Game : AppKind.App;
}
