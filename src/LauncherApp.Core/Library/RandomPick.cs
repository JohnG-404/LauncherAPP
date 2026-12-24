namespace LauncherApp.Core.Library;

/// <summary>O sorteio do "Surpreenda-me".</summary>
public static class RandomPick
{
    /// <summary>
    /// Um jogo ao acaso entre os que dá para abrir, sem repetir <paramref name="current"/> se houver outro.
    /// </summary>
    public static LibraryItem? Game(IEnumerable<LibraryItem> items, string? current, Random random)
    {
        var games = items.Where(i => i is { Kind: Models.AppKind.Game, Missing: false } && Actions.LaunchPlan.Open(i.Entry) is not null).ToList();
        var others = games.Where(i => i.Entry.Key != current).ToList();
        return others.Count > 0 ? others[random.Next(others.Count)] : games.FirstOrDefault();
    }
}
