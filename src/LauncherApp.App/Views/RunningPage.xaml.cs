using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.App.Views.Dialogs;

namespace LauncherApp.App.Views;

/// <summary>O que da biblioteca está aberto agora, com a opção de fechar.</summary>
public partial class RunningPage : Page
{
    private readonly RunningViewModel _viewModel = new();

    public RunningPage()
    {
        InitializeComponent();
        DataContext = _viewModel;

        // Só com a tela aberta: fora dela, ninguém olha a lista.
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        timer.Tick += (_, _) => _ = _viewModel.RefreshAsync();
        Loaded += (_, _) =>
        {
            _ = _viewModel.RefreshAsync();
            timer.Start();
        };
        Unloaded += (_, _) => timer.Stop();
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: RunningRow row })
        {
            _ = _viewModel.CloseAsync(row);
        }
    }

    private void OnKill(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: RunningRow row })
        {
            return;
        }

        var body = new TextBlock { Text = LocalizationService.Get("Running_KillBody"), TextWrapping = TextWrapping.Wrap };
        body.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        if (DialogWindow.Show(LocalizationService.Format("Running_KillTitle", row.App.Name), body, LocalizationService.Get("Running_Kill"), danger: true))
        {
            _ = _viewModel.KillAsync(row);
        }
    }
}
