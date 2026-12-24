using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;

namespace LauncherApp.App.Views;

/// <summary>Vários itens de uma vez: marcar com o mouse, o teclado ou o controle, e a barra com o que fazer com eles.</summary>
public partial class LibraryPage
{
    /// <summary>Começa a seleção por este item.</summary>
    public void StartSelecting(AppItemViewModel item) => ViewModel.StartSelecting(item);

    /// <summary>O menu do que dá para fazer com os marcados.</summary>
    public void OpenMarkedMenu(FrameworkElement anchor) => ItemActions.ShowMenu(anchor, BuildMarkedMenu());

    /// <summary>Ctrl+clique marca, Shift+clique marca até ali; com a seleção aberta, o clique sozinho também marca.</summary>
    private void OnItemMouseDown(object sender, MouseButtonEventArgs e)
    {
        var modifiers = Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift);
        if (sender is not FrameworkElement { DataContext: AppItemViewModel item } element || (!ViewModel.IsSelecting && modifiers == ModifierKeys.None))
        {
            return;
        }

        e.Handled = true;
        element.Focus();
        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            ViewModel.MarkRange(item, PlaceOf(element) is { } place ? ViewModel.Rows[place.Row] as CoverRow : null);
        }
        else
        {
            ViewModel.ToggleMark(item);
        }
    }

    /// <summary>As teclas da seleção num item. Fora dela, só Ctrl+Espaço, que a começa.</summary>
    /// <returns>True se a tecla já foi usada.</returns>
    private bool RunSelectionKey(AppItemViewModel item, KeyEventArgs e)
    {
        if (ViewModel.IsSelecting ? e.Key is Key.Space or Key.Enter : e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (!e.IsRepeat)
            {
                ViewModel.ToggleMark(item);
            }

            return true;
        }

        if (ViewModel.IsSelecting && e.Key == Key.Delete)
        {
            if (!e.IsRepeat)
            {
                HideMarked();
            }

            return true;
        }

        return false;
    }

    /// <summary>Esc sai da seleção e Ctrl+A marca tudo o que está na tela, de qualquer lugar da página.</summary>
    private bool RunSelectionWindowKey(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && ViewModel.IsSelecting)
        {
            ViewModel.StopSelecting();
            return true;
        }

        if (e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control && e.OriginalSource is not TextBoxBase)
        {
            ViewModel.MarkAll();
            return true;
        }

        return false;
    }

    private ContextMenu BuildMarkedMenu()
    {
        var items = ViewModel.Marked;
        var any = items.Count > 0;
        var menu = new ContextMenu();
        ItemActions.Enlarge(menu);
        menu.Items.Add(ItemActions.Entry(ViewModel.MarkFavoriteLabel, FavoriteMarked, any));
        var collections = new MenuItem { Header = LocalizationService.Get("Action_AddToCollection"), IsEnabled = any };
        AddCollections(collections, items);
        menu.Items.Add(collections);
        var games = items.Where(i => i.IsGame).ToList();
        var status = new MenuItem { Header = LocalizationService.Get("Status_Menu"), IsEnabled = games.Count > 0 };
        ItemActions.AddStatuses(status, games, chosen => SetStatus(games, chosen));
        menu.Items.Add(status);
        menu.Items.Add(ItemActions.Entry(LocalizationService.Get("Action_Hide"), HideMarked, any));
        menu.Items.Add(new Separator());
        menu.Items.Add(ItemActions.Entry(LocalizationService.Get("Select_All"), ViewModel.MarkAll));
        menu.Items.Add(ItemActions.Entry(LocalizationService.Get("Select_Stop"), ViewModel.StopSelecting));
        return menu;
    }

    /// <summary>Troca a situação dos jogos marcados; "Desfazer" devolve a que cada um tinha.</summary>
    private void SetStatus(List<AppItemViewModel> games, Core.Library.GameStatus? status)
    {
        var store = LibraryStore.Instance;
        var before = games.GroupBy(i => i.Item.Status, i => i.Key).Select(g => (Status: g.Key, Keys: g.ToList())).ToList();
        store.ShowNotice(LocalizationService.Format("Notice_StatusSet", games.Count), LocalizationService.Get("Action_Undo"), () => _ = UndoAsync());
        _ = store.SetStatusAsync([.. games.Select(i => i.Key)], status);
        ViewModel.StopSelecting();

        async Task UndoAsync()
        {
            foreach (var (old, keys) in before)
            {
                await store.SetStatusAsync(keys, old);
            }
        }
    }

    private void AddCollections(ItemsControl menu, IReadOnlyList<AppItemViewModel> items) =>
        ItemActions.AddCollections(menu, items, collection => AddMarkedTo(collection, items), () => _ = AddMarkedToNewAsync(items));

    private void OnSelectMany(object sender, RoutedEventArgs e)
    {
        if (ViewModel.IsSelecting)
        {
            ViewModel.StopSelecting();
        }
        else
        {
            ViewModel.StartSelecting();
        }
    }

    private void OnMarkAll(object sender, RoutedEventArgs e) => ViewModel.MarkAll();

    private void OnFavoriteMarked(object sender, RoutedEventArgs e) => FavoriteMarked();

    private void OnCollectMarked(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        ItemActions.Enlarge(menu);
        AddCollections(menu, ViewModel.Marked);
        ItemActions.ShowMenu((FrameworkElement)sender, menu);
    }

    private void OnHideMarked(object sender, RoutedEventArgs e) => HideMarked();

    private void OnStopSelecting(object sender, RoutedEventArgs e) => ViewModel.StopSelecting();

    private void FavoriteMarked()
    {
        var favorite = !ViewModel.AllMarkedAreFavorites;
        Run(ViewModel.Marked.Where(i => i.IsFavorite != favorite).ToList(), favorite ? "Notice_ManyFavorited" : "Notice_ManyUnfavorited", null,
            (keys, apply) => LibraryStore.Instance.SetFavoriteAsync(keys, favorite == apply));
    }

    private void HideMarked() => Run(ViewModel.Marked, "Notice_ManyHidden", null, (keys, apply) => LibraryStore.Instance.SetHiddenAsync(keys, apply));

    private void AddMarkedTo(CollectionViewModel collection, IReadOnlyList<AppItemViewModel> items) =>
        Run(items.Except(collection.Items).ToList(), "Notice_ManyCollected", collection.Name, (keys, apply) => apply
            ? LibraryStore.Instance.AddToCollectionAsync(collection.Id, keys)
            : LibraryStore.Instance.RemoveFromCollectionAsync(collection.Id, keys));

    private async Task AddMarkedToNewAsync(IReadOnlyList<AppItemViewModel> items)
    {
        if (await ItemActions.NewCollectionAsync(items))
        {
            ViewModel.StopSelecting();
        }
    }

    /// <summary>Faz a mudança nos itens que ainda precisam dela, que são os que o "Desfazer" devolve, e sai da seleção.</summary>
    private async void Run(IReadOnlyList<AppItemViewModel> items, string notice, string? name, Func<IReadOnlyCollection<string>, bool, Task> set)
    {
        if (items.Count == 0)
        {
            return;
        }

        ViewModel.StopSelecting();
        await ItemActions.ChangeManyAsync(items, LocalizationService.Format(notice, items.Count, name ?? ""), set);
        GamepadNavigator.WhenReady(FocusSelected); // o botão da barra, que tinha o foco, saiu da tela
    }
}
