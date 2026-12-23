namespace LauncherApp.Core.Library;

/// <summary>Os usados por último, do mais novo para o mais antigo, sem os que o usuário tirou da lista.</summary>
public static class Recents
{
    public static IReadOnlyList<T> Of<T>(IEnumerable<T> items, Func<T, LibraryItem> item, int count) =>
        items.Where(i => item(i).IsRecent).OrderByDescending(i => item(i).LastPlayed).Take(count).ToList();
}
