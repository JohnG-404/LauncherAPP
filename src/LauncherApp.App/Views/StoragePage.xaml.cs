using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;

namespace LauncherApp.App.Views;

/// <summary>O que mais ocupa os discos, com o último uso ao lado, para achar o que dá para desinstalar.</summary>
public partial class StoragePage : Page
{
    private readonly StorageViewModel _viewModel = new();

    public StoragePage()
    {
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += (_, _) => Refresh();
        LibraryStore.Instance.Reloaded += (_, _) => Refresh();
        LibraryStore.Instance.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LibraryStore.IsMeasuring))
            {
                Refresh();
            }
        };
    }

    /// <summary>Fora da tela não há por que consultar os discos: ao voltar para ela, tudo é lido de novo.</summary>
    private void Refresh()
    {
        if (IsLoaded)
        {
            _ = _viewModel.RefreshAsync();
        }
    }

    private void OnPeriod(object sender, RoutedEventArgs e)
    {
        // Ao montar a página, "Tudo" é marcado antes de ter o Tag; já é o valor inicial.
        if (sender is FrameworkElement { Tag: string months })
        {
            _viewModel.UnusedMonths = int.Parse(months, CultureInfo.InvariantCulture);
        }
    }

    private void OnUninstall(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: StorageRow row })
        {
            _ = ItemActions.ConfirmUninstallAsync(row.App);
        }
    }

    private void OnMenu(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: StorageRow row } anchor)
        {
            ItemActions.ShowMenu(anchor, row.App);
        }
    }
}
