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

/// <summary>A estante: topo com filtros, vitrine do item selecionado e estantes de capas (ou lista).</summary>
public partial class LibraryPage : Page
{
    public LibraryPage()
    {
        InitializeComponent();
        DataContext = ViewModel;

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
        };
    }

    public LibraryViewModel ViewModel { get; } = new();

    internal static void OpenContextMenu(FrameworkElement element, AppItemViewModel item, ContextMenuEventArgs e, long? collectionId = null)
    {
        e.Handled = true;
        var menu = ItemActions.BuildMenu(item, collectionId);
        menu.PlacementTarget = element;
        menu.Placement = e.CursorLeft >= 0
            ? System.Windows.Controls.Primitives.PlacementMode.MousePoint
            : System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <summary>Abaixo desta largura o texto do último escaneamento não cabe junto com os filtros e os botões.</summary>
    private const double ScanStatusMinWidth = 1060;

    private void OnTopBarSizeChanged(object sender, SizeChangedEventArgs e) =>
        ScanStatus.Visibility = e.NewSize.Width < ScanStatusMinWidth ? Visibility.Collapsed : Visibility.Visible;

    private void OnItemContextMenu(object sender, ContextMenuEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AppItemViewModel item } element)
        {
            ViewModel.Selected = item;
            OpenContextMenu(element, item, e);
        }
    }

    private void OnItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AppItemViewModel item } && e.ChangedButton == MouseButton.Left)
        {
            e.Handled = true;
            ActionRunner.Open(item);
        }
    }

    /// <summary>Ctrl+F leva à busca e F5 reescaneia, como no protótipo.</summary>
    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
        else if (e.Key == Key.F5)
        {
            e.Handled = true;
            _ = LibraryStore.Instance.RescanAsync();
        }
    }

    /// <summary>Da busca, a seta para baixo entra nos resultados.</summary>
    private void OnSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Down)
        {
            return;
        }

        e.Handled = true;
        if (ViewModel.IsList)
        {
            if (ViewModel.Selected is { } item)
            {
                List.ScrollIntoView(item);
                List.UpdateLayout();
                (List.ItemContainerGenerator.ContainerFromItem(item) as UIElement)?.Focus();
            }
        }
        else if (ViewModel.Rows.ToList().FindIndex(r => r is CoverRow) is >= 0 and var row)
        {
            FocusCover(row, 0);
        }
    }

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AppItemViewModel item })
        {
            e.Handled = RunItemKey(item, e);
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
        if (sender is not FrameworkElement { DataContext: AppItemViewModel item } cover || PlaceOf(cover) is not { } place)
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

    /// <summary>Largura de uma capa com a margem dela (138 + 14), igual em todos os temas.</summary>
    private const double CoverSlot = 152;

    private void OnShelvesScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.ViewportWidthChange != 0 && e.ViewportWidth > 0)
        {
            ViewModel.Columns = CoverGrid.Columns(e.ViewportWidth, CoverSlot);
        }
    }

    /// <summary>A vitrine fica pronta mesmo fora da tela: a imagem ou o vídeo dela não recomeça a cada rolagem.</summary>
    private void OnCleanUpRow(object sender, CleanUpVirtualizedItemEventArgs e) => e.Cancel = e.Value is HeroRow;

    private void OnSort(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = SortButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var sort in Enum.GetValues<LibrarySort>())
        {
            var entry = new MenuItem { Header = LocalizationService.Get("Sort_" + sort), IsCheckable = true, IsChecked = sort == ViewModel.Sort };
            entry.Click += (_, _) => ViewModel.Sort = sort;
            menu.Items.Add(entry);
        }

        menu.IsOpen = true;
    }

    private void OnHeroMenu(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement anchor && ViewModel.Selected is { } item)
        {
            ItemActions.ShowMenu(anchor, item);
        }
    }

    private void OnAddManual(object sender, RoutedEventArgs e) => _ = AddManualDialog.ShowAsync();
}
