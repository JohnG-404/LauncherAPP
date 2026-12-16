using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.App.Views.Dialogs;

namespace LauncherApp.App.Views;

/// <summary>A estante: topo com filtros, vitrine do item selecionado e estantes de capas (ou lista).</summary>
public partial class LibraryPage : Page
{
    public LibraryPage()
    {
        InitializeComponent();
        DataContext = ViewModel;

        // Ctrl+F leva à busca, como no protótipo.
        InputBindings.Add(new KeyBinding(new FocusCommand(SearchBox), Key.F, ModifierKeys.Control));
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

    private void OnListKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is FrameworkElement { DataContext: AppItemViewModel item })
        {
            e.Handled = true;
            ActionRunner.Open(item);
        }
    }

    private void OnHeroMenu(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement anchor && ViewModel.Selected is { } item)
        {
            ItemActions.ShowMenu(anchor, item);
        }
    }

    private void OnAddManual(object sender, RoutedEventArgs e) => _ = AddManualDialog.ShowAsync();

    private sealed class FocusCommand(IInputElement target) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => Keyboard.Focus(target);
    }
}
