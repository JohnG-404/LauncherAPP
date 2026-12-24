namespace LauncherApp.Core.Library;

public enum LibrarySort
{
    Name,
    LastPlayed,
    PlayTime,
    InstalledAt,
    Size,
    Rating,
}

/// <summary>A ordem dos itens na biblioteca. Fora o nome, o maior ou mais novo vem antes e quem não tem o dado fica no fim.</summary>
public static class LibraryOrder
{
    public static IEnumerable<T> Apply<T>(IEnumerable<T> items, Func<T, LibraryItem> item, LibrarySort sort)
    {
        var byName = StringComparer.CurrentCultureIgnoreCase;
        return sort == LibrarySort.Name
            ? items.OrderBy(i => item(i).DisplayName, byName)
            : items.OrderByDescending(i => Value(item(i), sort) ?? long.MinValue).ThenBy(i => item(i).DisplayName, byName);
    }

    private static long? Value(LibraryItem item, LibrarySort sort) => sort switch
    {
        LibrarySort.LastPlayed => item.LastPlayed?.UtcTicks,
        LibrarySort.PlayTime => item.PlayTime > TimeSpan.Zero ? item.PlayTime.Ticks : null,
        LibrarySort.InstalledAt => item.Entry.InstalledAt?.UtcTicks,
        LibrarySort.Size => item.SizeBytes,
        LibrarySort.Rating => item.Rating,
        _ => null,
    };
}
