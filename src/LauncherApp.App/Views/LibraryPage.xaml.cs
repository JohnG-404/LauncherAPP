using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.App.Views.Dialogs;
using LauncherApp.Core.Library;

namespace LauncherApp.App.Views;

/// <summary>
/// A biblioteca: topo com filtros e uma das três telas (Prateleira, Palco ou Painel) ou a lista. A arte do Palco fica em
/// <see cref="MainWindow"/>, porque ocupa a janela inteira.
/// </summary>
public partial class LibraryPage : Page
{
    public LibraryPage()
    {
        InitializeComponent();
        SizeChanged += OnPageSizeChanged;
        DataContext = ViewModel;
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(LibraryViewModel.IsShelf) or nameof(LibraryViewModel.HasSelection))
            {
                UpdateTopBar();
            }
        };
        UpdateTopBar();

        // Sempre no Palco: escolher entre capas e lista não teria efeito.
        ControllerMode.Changed += (_, _) => ShowGridButton.Visibility = ShowListButton.Visibility = ControllerMode.IsOn ? Visibility.Collapsed : Visibility.Visible;

        // Na janela, e não na página: valem também quando o foco está na lateral, como logo ao abrir.
        Window? window = null;
        Loaded += (_, _) =>
        {
            window?.KeyDown -= OnWindowKeyDown;
            window = Window.GetWindow(this);
            window?.KeyDown += OnWindowKeyDown;
        };
        Unloaded += (_, _) =>
        {
            window?.KeyDown -= OnWindowKeyDown;
            window = null;
            ViewModel.StopSelecting(); // em outra página não há o que marcar
        };
    }

    public LibraryViewModel ViewModel { get; } = new();

    internal static void OpenContextMenu(FrameworkElement element, AppItemViewModel item, ContextMenuEventArgs e, long? collectionId = null) =>
        OpenContextMenu(element, ItemActions.BuildMenu(item, collectionId), e);

    private static void OpenContextMenu(FrameworkElement element, ContextMenu menu, ContextMenuEventArgs e)
    {
        e.Handled = true;
        menu.PlacementTarget = element;
        menu.Placement = e.CursorLeft >= 0
            ? System.Windows.Controls.Primitives.PlacementMode.MousePoint
            : System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <summary>Abaixo desta largura o texto do último escaneamento não cabe junto com os filtros e os botões.</summary>
    private const double ScanStatusMinWidth = 1264;

    /// <summary>Abaixo desta largura a lista de origens encolhe para os últimos botões não saírem da tela.</summary>
    private const double WideFilterMinWidth = 880;

    /// <summary>Abaixo desta largura não cabe o botão de selecionar vários; o menu de um item e o Ctrl+clique continuam.</summary>
    private const double SelectButtonMinWidth = 930;

    /// <summary>Abaixo desta largura não cabe o botão do sorteio; o Ctrl+J continua.</summary>
    private const double SurpriseButtonMinWidth = 970;

    /// <summary>Página mais estreita que isto: no Painel, os detalhes descem e a barra de cima usa a largura toda.</summary>
    private const double SideBySideMinWidth = 1160;

    private void OnTopBarSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ScanStatus.Visibility = e.NewSize.Width < ScanStatusMinWidth ? Visibility.Collapsed : Visibility.Visible;
        SelectButton.Visibility = e.NewSize.Width < SelectButtonMinWidth ? Visibility.Collapsed : Visibility.Visible;
        SurpriseButton.Visibility = e.NewSize.Width < SurpriseButtonMinWidth ? Visibility.Collapsed : Visibility.Visible;
        SourceFilter.Width = e.NewSize.Width < WideFilterMinWidth ? 132 : 176;
    }

    /// <summary>A barra da seleção empurra a lista para baixo: ela rola o mesmo tanto, e o item clicado fica embaixo do mouse.</summary>
    private void OnTopBarHeightChanged(object sender, SizeChangedEventArgs e)
    {
        ItemsControl? list = ViewModel.IsList ? List : ViewModel.IsPanel ? Shelves : null;
        if (e.HeightChanged && e.PreviousSize.Height > 0 && list is not null && FindChild<ScrollViewer>(list) is { } scroll)
        {
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset + e.NewSize.Height - e.PreviousSize.Height);
        }
    }

    private void OnPageSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var sideBySide = e.NewSize.Width >= SideBySideMinWidth;
        Grid.SetColumnSpan(TopBar, sideBySide ? 1 : 2);
        Grid.SetRow(PanelArea, sideBySide ? 0 : 1);
        Grid.SetRowSpan(PanelArea, sideBySide ? 2 : 1);
        PanelArea.Width = sideBySide ? 330 : 280;
    }

    private void OnItemContextMenu(object sender, ContextMenuEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AppItemViewModel item } element)
        {
            if (ViewModel.IsSelecting)
            {
                if (!item.IsMarked)
                {
                    ViewModel.ToggleMark(item);
                }

                OpenContextMenu(element, BuildMarkedMenu(), e);
                return;
            }

            ViewModel.Selected = item;
            OpenContextMenu(element, ItemActions.BuildMenu(item, select: () => StartSelecting(item)), e);
        }
    }

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AppItemViewModel item } && e.ChangedButton == MouseButton.Left)
        {
            e.Handled = true;
            if (!ViewModel.IsSelecting) // dois cliques seguidos marcam e desmarcam
            {
                ActionRunner.Open(item);
            }
        }
    }

    /// <summary>Ctrl+F leva à busca, Ctrl+J sorteia um jogo e F5 reescaneia.</summary>
    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (RunSelectionWindowKey(e))
        {
            e.Handled = true;
        }
        else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            FocusSearch();
        }
        else if (e.Key == Key.J && Keyboard.Modifiers == ModifierKeys.Control && !e.IsRepeat)
        {
            e.Handled = true;
            Surprise();
        }
        else if (e.Key == Key.F5)
        {
            e.Handled = true;
            _ = LibraryStore.Instance.RescanAsync();
        }
    }

    /// <summary>Com o texto antigo selecionado: digitar já troca a busca.</summary>
    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    /// <summary>Da busca, a seta para baixo entra nos resultados e Enter abre o que está em destaque.</summary>
    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            SearchBox.GetBindingExpression(TextBox.TextProperty)?.UpdateSource(); // a busca espera um pouco depois da última letra
            if (!e.IsRepeat && ViewModel.IsSearching && ViewModel.HasSelection && !ViewModel.IsSelecting)
            {
                ViewModel.OpenCommand.Execute(null);
            }

            return;
        }

        if (e.Key != Key.Down)
        {
            return;
        }

        e.Handled = true;
        if (ViewModel.HasRows)
        {
            FocusCover(ViewModel.Rows.ToList().FindIndex(r => r is CoverRow), 0);
        }
        else
        {
            FocusSelected();
        }
    }

    /// <summary>Foca o item escolhido, na tela que estiver em uso.</summary>
    public void FocusSelected()
    {
        if (ViewModel.IsList)
        {
            if (ViewModel.Selected is { } item)
            {
                List.ScrollIntoView(item);
                List.UpdateLayout();
                (List.ItemContainerGenerator.ContainerFromItem(item) as UIElement)?.Focus();
            }
        }
        else if (ViewModel.IsStage)
        {
            FocusStage(ViewModel.Selected is { } chosen ? ViewModel.StageItems.IndexOf(chosen) : 0);
        }
        else
        {
            var rows = ViewModel.Rows.ToList();
            var row = rows.FindIndex(r => r is CoverRow covers && covers.Items.Contains(ViewModel.Selected!));
            FocusCover(row >= 0 ? row : rows.FindIndex(r => r is CoverRow), row >= 0 ? ((CoverRow)rows[row]).Items.IndexOf(ViewModel.Selected!) : 0);
        }
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AppItemViewModel item })
        {
            e.Handled = RunSelectionKey(item, e) || RunItemKey(item, e);
        }
    }

    /// <summary>Enter abre, Alt+Enter mostra as propriedades e Delete esconde (com "Desfazer" no aviso).</summary>
    private static bool RunItemKey(AppItemViewModel item, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter when !e.IsRepeat:
                ActionRunner.Open(item);
                return true;
            case Key.System when e.SystemKey == Key.Enter:
                ItemActions.ShowProperties(item);
                return true;
            case Key.Delete when !e.IsRepeat:
                _ = ItemActions.HideAsync(item);
                return true;
            default:
                return false;
        }
    }

    /// <summary>As setas andam pelas capas e levam a escolhida para a vitrine, como no modo lista.</summary>
    private async void OnCoverKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: AppItemViewModel item } cover)
        {
            return;
        }

        if (RunSelectionKey(item, e))
        {
            e.Handled = true;
            return;
        }

        if (ViewModel.IsStage)
        {
            await OnStageKeyAsync(item, e);
            return;
        }

        if (PlaceOf(cover) is not { } place)
        {
            return;
        }

        if (e.Key == Key.Delete)
        {
            // A capa some: o foco fica na que ocupar o lugar dela.
            e.Handled = true;
            if (!e.IsRepeat)
            {
                await ItemActions.HideAsync(item);
                await Dispatcher.InvokeAsync(() => FocusCover(NearestCovers(place.Row), place.Column), DispatcherPriority.Loaded);
            }

            return;
        }

        if (RunItemKey(item, e))
        {
            e.Handled = true;
            return;
        }

        GridMove? move = Keyboard.Modifiers != ModifierKeys.None ? null : e.Key switch
        {
            Key.Left => GridMove.Left,
            Key.Right => GridMove.Right,
            Key.Up => GridMove.Up,
            Key.Down => GridMove.Down,
            Key.Home => GridMove.RowStart,
            Key.End => GridMove.RowEnd,
            _ => null,
        };
        if (move is not { } direction)
        {
            return;
        }

        e.Handled = true;
        if (CoverGrid.Move(RowLengths(), place.Row, place.Column, direction) is { } target)
        {
            FocusCover(target.Row, target.Column);
        }
        else if (direction == GridMove.Up)
        {
            FindChild<ScrollViewer>(Shelves)?.ScrollToTop(); // da primeira fileira, sobe até a vitrine
        }
    }

    /// <summary>No Palco há uma fileira só: as setas para os lados, Home e End andam por ela.</summary>
    private async Task OnStageKeyAsync(AppItemViewModel item, KeyEventArgs e)
    {
        var index = ViewModel.StageItems.IndexOf(item);
        if (e.Key == Key.Delete)
        {
            e.Handled = true;
            if (!e.IsRepeat)
            {
                await ItemActions.HideAsync(item);
                await Dispatcher.InvokeAsync(() => FocusStage(index), DispatcherPriority.Loaded);
            }

            return;
        }

        if (RunItemKey(item, e))
        {
            e.Handled = true;
            return;
        }

        int? target = Keyboard.Modifiers != ModifierKeys.None ? null : e.Key switch
        {
            Key.Left => index - 1,
            Key.Right => index + 1,
            Key.Home => 0,
            Key.End => ViewModel.StageItems.Count - 1,
            _ => null,
        };
        if (target is { } next)
        {
            e.Handled = true;
            FocusStage(next);
        }
    }

    private void FocusStage(int index)
    {
        if (ViewModel.StageItems.Count == 0)
        {
            return;
        }

        index = Math.Clamp(index, 0, ViewModel.StageItems.Count - 1);
        if (Stage.ItemContainerGenerator.ContainerFromIndex(index) is null)
        {
            FindChild<VirtualizingStackPanel>(Stage)?.BringIndexIntoViewPublic(index);
        }

        ViewModel.Selected = ViewModel.StageItems[index];
        Stage.UpdateLayout(); // o escolhido cresce: só depois disso dá para saber se ele cabe na tela
        if (Stage.ItemContainerGenerator.ContainerFromIndex(index) is { } container && FindChild<Button>(container) is { } button)
        {
            button.Focus();
            button.BringIntoView();
        }
    }

    /// <summary>A roda do mouse anda para os lados na fileira do Palco.</summary>
    private void OnStageWheel(object sender, MouseWheelEventArgs e)
    {
        if (FindChild<ScrollViewer>(Stage) is { } scroll)
        {
            e.Handled = true;
            scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta);
        }
    }

    private List<int> RowLengths() => ViewModel.Rows.Select(r => (r as CoverRow)?.Items.Count ?? 0).ToList();

    private (int Row, int Column)? PlaceOf(FrameworkElement cover)
    {
        for (DependencyObject? parent = cover; parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is ItemsControl { DataContext: CoverRow row })
            {
                return (ViewModel.Rows.IndexOf(row), row.Items.IndexOf((AppItemViewModel)cover.DataContext));
            }
        }

        return null;
    }

    /// <summary>A própria fileira ou, se ela acabou (era a última capa), a de capas mais perto acima dela; -1 sem nenhuma.</summary>
    private int NearestCovers(int row) => ViewModel.Rows.Take(row + 1).ToList().FindLastIndex(r => r is CoverRow);

    /// <summary>Foca uma capa e a leva para a vitrine; se a fileira não está desenhada, rola até ela antes.</summary>
    private void FocusCover(int row, int column)
    {
        if (row < 0 || row >= ViewModel.Rows.Count || ViewModel.Rows[row] is not CoverRow { Items.Count: > 0 } covers)
        {
            return;
        }

        column = Math.Clamp(column, 0, covers.Items.Count - 1);
        if (Shelves.ItemContainerGenerator.ContainerFromIndex(row) is null)
        {
            FindChild<VirtualizingStackPanel>(Shelves)?.BringIndexIntoViewPublic(row);
        }

        Shelves.UpdateLayout();
        if (Shelves.ItemContainerGenerator.ContainerFromIndex(row) is { } container
            && FindChild<ItemsControl>(container)?.ItemContainerGenerator.ContainerFromIndex(column) is { } cell
            && FindChild<Button>(cell) is { } button)
        {
            button.Focus();
            button.BringIntoView();
            KeepBelowTopBar(button);
            ViewModel.Selected = covers.Items[column];
        }
    }

    private static T? FindChild<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as T ?? FindChild<T>(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Na Prateleira a barra de cima cobre o começo da lista: a capa com o foco não pode parar embaixo dela.</summary>
    private void KeepBelowTopBar(FrameworkElement cover)
    {
        if (!ViewModel.IsShelf || FindChild<ScrollViewer>(Shelves) is not { } scroll)
        {
            return;
        }

        Shelves.UpdateLayout();
        var hidden = TopBar.ActualHeight + 12 - cover.TranslatePoint(new Point(0, 0), scroll).Y;
        if (hidden > 0)
        {
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset - hidden);
        }
    }

    private (ItemsControl List, int First, int Last, int Count) _nearby;

    private void OnShelvesScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ViewportWidthChange != 0 && e.ViewportWidth > 0)
        {
            ViewModel.ShelvesWidth = e.ViewportWidth;
        }

        if (e.VerticalChange != 0)
        {
            UpdateTopBar();
        }

        _ = WarmNearbyAsync(Shelves);
    }

    private void OnStageScrollChanged(object sender, ScrollChangedEventArgs e) => _ = WarmNearbyAsync(Stage);

    /// <summary>
    /// Lê as capas logo depois e logo antes das que já têm card: a rolagem não espera o disco, sem a biblioteca inteira na
    /// memória. A soma das duas fica bem abaixo de <see cref="CoverMemory.Limit"/>, para uma não expulsar a outra.
    /// </summary>
    private async Task WarmNearbyAsync(ItemsControl list)
    {
        const int After = 40;
        const int Before = 20;
        var made = Enumerable.Range(0, list.Items.Count).Where(i => list.ItemContainerGenerator.ContainerFromIndex(i) is not null).ToList();
        if (made.Count == 0 || _nearby == (list, made[0], made[^1], list.Items.Count))
        {
            return;
        }

        // A vitrine fica pronta mesmo longe: o começo é o da última sequência de fileiras prontas.
        var last = made[^1];
        var first = last;
        while (first > 0 && list.ItemContainerGenerator.ContainerFromIndex(first - 1) is not null)
        {
            first--;
        }

        var turn = _nearby = (list, made[0], last, list.Items.Count);
        var rows = list.Items.Cast<object>().ToList();
        var near = rows.Skip(last + 1).SelectMany(Covers).Take(After).Concat(rows.Take(first).Reverse().SelectMany(Covers).Take(Before)).ToList();
        foreach (var item in near)
        {
            if (turn != _nearby)
            {
                return; // rolou de novo: outras capas são as próximas
            }

            await item.WarmArtAsync(withCover: true);
        }

        static IEnumerable<AppItemViewModel> Covers(object row) => row switch
        {
            AppItemViewModel item => [item],
            AppListRow => [], // só mostram o ícone
            CoverRow covers => covers.Items,
            _ => [],
        };
    }

    /// <summary>
    /// Na Prateleira a lista começa atrás da barra de cima, que ganha fundo conforme a vitrine sai da tela. No Palco a barra
    /// fica direto sobre a arte. Nas outras telas ela é uma faixa normal.
    /// </summary>
    private void UpdateTopBar()
    {
        var overHero = ViewModel.IsShelf && ViewModel.HasSelection;
        Grid.SetRow(ShelvesArea, overHero ? 0 : 1);
        Grid.SetRowSpan(ShelvesArea, overHero ? 2 : 1);
        TopBackdrop.Opacity = ViewModel.IsStage ? 0
            : overHero ? Math.Clamp(((FindChild<ScrollViewer>(Shelves)?.VerticalOffset ?? 0) - 40) / 70, 0, 1)
            : 1;
    }

    /// <summary>A vitrine fica pronta mesmo fora da tela: a imagem ou o vídeo dela não recomeça a cada rolagem.</summary>
    private void OnCleanUpRow(object sender, CleanUpVirtualizedItemEventArgs e) => e.Cancel = e.Value is HeroRow;

    private void OnSort(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = SortButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        menu.Items.Add(new MenuItem { Header = LocalizationService.Get("Sort_Header"), IsEnabled = false });
        foreach (var sort in Enum.GetValues<LibrarySort>())
        {
            var entry = new MenuItem { Header = LocalizationService.Get("Sort_" + sort), IsCheckable = true, IsChecked = sort == ViewModel.Sort };
            entry.Click += (_, _) => ViewModel.Sort = sort;
            menu.Items.Add(entry);
        }

        menu.Items.Add(new Separator());
        menu.Items.Add(new MenuItem { Header = LocalizationService.Get("Status_Menu"), IsEnabled = false });
        foreach (var status in Enum.GetValues<StatusFilter>())
        {
            var entry = new MenuItem { Header = LocalizationService.Get("Status_" + status), IsCheckable = true, IsChecked = status == ViewModel.Status };
            entry.Click += (_, _) => ViewModel.Status = status;
            menu.Items.Add(entry);
        }

        ItemActions.Enlarge(menu);
        menu.IsOpen = true;
    }

    private void OnClearStatus(object sender, RoutedEventArgs e) => ViewModel.Status = StatusFilter.Any;

    private void OnSurprise(object sender, RoutedEventArgs e) => Surprise();

    /// <summary>Leva um jogo sorteado para a vitrine. Quem abre é o usuário, pelo aviso ou pela vitrine: sortear de novo é só repetir.</summary>
    private void Surprise()
    {
        var store = LibraryStore.Instance;
        if (ViewModel.PickRandom() is not { } item)
        {
            store.ShowNotice(LocalizationService.Get("Surprise_None"));
            return;
        }

        FocusSelected();
        store.ShowNotice(LocalizationService.Format("Surprise_Notice", item.Name), LocalizationService.Get("Surprise_Play"), () => ActionRunner.Open(item));
    }

    private void OnHeroMenu(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement anchor && ViewModel.Selected is { } item)
        {
            ItemActions.ShowMenu(anchor, item, select: () => StartSelecting(item));
        }
    }

    private void OnUninstall(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Selected is { } item)
        {
            _ = ItemActions.ConfirmUninstallAsync(item);
        }
    }

    private void OnHistory(object sender, RoutedEventArgs e) => _ = HistoryDialog.ShowAsync();

    private void OnAddManual(object sender, RoutedEventArgs e) => _ = AddManualDialog.ShowAsync();
}
