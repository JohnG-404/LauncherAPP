using LauncherApp.Core.Models;
using LauncherApp.Core.Text;

namespace LauncherApp.Core.Library;

/// <summary>Como reconhecer um item da biblioteca entre os jogos do Otimizador.</summary>
internal static class OtimizadorIds
{
    /// <summary>Os jogos das lojas têm no Otimizador o mesmo número que aqui, com o nome da loja na frente.</summary>
    private static readonly Dictionary<AppSource, string> Stores = new()
    {
        [AppSource.Steam] = "steam",
        [AppSource.Epic] = "epic",
        [AppSource.Gog] = "gog",
        [AppSource.Ubisoft] = "ubisoft",
        [AppSource.BattleNet] = "battlenet",
        [AppSource.Riot] = "riot",
    };

    /// <summary>O id de um jogo de loja; null quando a origem não tem um número em comum.</summary>
    public static string? OfStore(AppEntry entry) => Stores.TryGetValue(entry.Source, out var store) ? $"{store}.{entry.SourceId}" : null;

    /// <summary>Maiúsculas, acentos, espaços e sinais como ™ não diferenciam.</summary>
    public static string SameName(string name) => string.Concat(SearchText.Words(name));
}
