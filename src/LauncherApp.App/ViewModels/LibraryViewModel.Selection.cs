using LauncherApp.App.Services;

namespace LauncherApp.App.ViewModels;

/// <summary>
/// A seleção de vários itens: enquanto ela dura, um clique marca o item em vez de escolhê-lo. As marcas ficam mesmo quando a
/// busca ou um filtro tiram o item da tela.
/// </summary>
public sealed partial class LibraryViewModel
{
    private bool _isSelecting;

    /// <summary>De onde parte o intervalo do Shift+clique.</summary>
    private AppItemViewModel? _anchor;

    public bool IsSelecting
    {
        get => _isSelecting;
        private set => SetProperty(ref _isSelecting, value);
    }

    public IReadOnlyList<AppItemViewModel> Marked => _store.Items.Where(i => i.IsMarked).ToList();

    public bool HasMarks => _store.Items.Any(i => i.IsMarked);

    public string MarkedText => Marked.Count is var count && count == 1 ? LocalizationService.Get("Select_One") : LocalizationService.Format("Select_Count", count);

    /// <summary>Todos os marcados já são favoritos: o botão passa a tirar.</summary>
    public bool AllMarkedAreFavorites => HasMarks && Marked.All(i => i.IsFavorite);

    public string MarkFavoriteLabel => LocalizationService.Get(AllMarkedAreFavorites ? "Action_Unfavorite" : "Action_Favorite");

    /// <param name="first">Já começa marcado; null começa sem nenhum.</param>
    public void StartSelecting(AppItemViewModel? first = null)
    {
        IsSelecting = true;
        _anchor = first;
        first?.IsMarked = true;
        OnMarksChanged();
    }

    public void StopSelecting()
    {
        IsSelecting = false;
        _anchor = null;
        foreach (var item in _store.Items.Concat(_store.HiddenItems))
        {
            item.IsMarked = false;
        }

        OnMarksChanged();
    }

    public void ToggleMark(AppItemViewModel item)
    {
        IsSelecting = true;
        _anchor = item;
        item.IsMarked = !item.IsMarked;
        OnMarksChanged();
    }

    /// <summary>Marca tudo entre o último item marcado (ou o da vitrine) e este.</summary>
    /// <param name="row">A fileira em que ele foi clicado: o mesmo item pode estar em mais de uma estante.</param>
    public void MarkRange(AppItemViewModel item, CoverRow? row)
    {
        var anchor = _anchor ?? Selected ?? item;
        var shelf = _rowsByPlace.FirstOrDefault(p => row is not null && ReferenceEquals(p.Value, row)).Key.Shelf;
        var list = IsStage ? StageItems
            : IsList ? ListItems
            : _shelves.OrderByDescending(s => s.Id == shelf).Select(s => s.Items).FirstOrDefault(i => i.Contains(item) && i.Contains(anchor))
                ?? [item];
        var (from, to) = (IndexIn(anchor), IndexIn(item));
        IsSelecting = true;
        _anchor = anchor;
        for (var i = Math.Min(from, to); i <= Math.Max(from, to); i++)
        {
            list[i].IsMarked = true;
        }

        OnMarksChanged();

        // O item clicado está sempre na lista; o de partida pode ter saído dela com a busca.
        int IndexIn(AppItemViewModel wanted) => list.Contains(wanted) ? list.ToList().IndexOf(wanted) : list.ToList().IndexOf(item);
    }

    /// <summary>Marca todos os que a busca e os filtros mostram; se já estão todos marcados, desmarca.</summary>
    public void MarkAll()
    {
        IsSelecting = true;
        var mark = ListItems.Any(i => !i.IsMarked);
        foreach (var item in ListItems)
        {
            item.IsMarked = mark;
        }

        OnMarksChanged();
    }

    private void OnMarksChanged()
    {
        foreach (var name in new[] { nameof(HasMarks), nameof(MarkedText), nameof(MarkFavoriteLabel) })
        {
            OnPropertyChanged(name);
        }
    }
}
