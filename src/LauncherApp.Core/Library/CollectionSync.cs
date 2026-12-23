using System.Collections.ObjectModel;

namespace LauncherApp.Core.Library;

/// <summary>
/// Deixa uma coleção da tela igual à lista pedida mexendo só no que mudou: o que já estava lá continua com o mesmo
/// card, sem piscar nem perder a posição da rolagem.
/// </summary>
public static class CollectionSync
{
    public static void Apply<T>(ObservableCollection<T> target, IReadOnlyList<T> wanted)
        where T : class
    {
        var keep = new HashSet<T>(wanted, ReferenceEqualityComparer.Instance);
        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!keep.Contains(target[i]))
            {
                target.RemoveAt(i);
            }
        }

        for (var i = 0; i < wanted.Count; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], wanted[i]))
            {
                continue;
            }

            var from = IndexOf(target, wanted[i], i + 1);
            if (from >= 0)
            {
                target.Move(from, i);
            }
            else
            {
                target.Insert(i, wanted[i]);
            }
        }

        while (target.Count > wanted.Count)
        {
            target.RemoveAt(target.Count - 1);
        }
    }

    private static int IndexOf<T>(ObservableCollection<T> items, T item, int start)
        where T : class
    {
        for (var i = start; i < items.Count; i++)
        {
            if (ReferenceEquals(items[i], item))
            {
                return i;
            }
        }

        return -1;
    }
}
