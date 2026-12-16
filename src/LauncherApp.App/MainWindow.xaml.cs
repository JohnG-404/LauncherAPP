using LauncherApp.App.Services;
using LauncherApp.App.Views;
using Wpf.Ui.Controls;

namespace LauncherApp.App;

public partial class MainWindow : FluentWindow
{
    public MainWindow()
    {
        InitializeComponent();
        Loaded += async (_, _) =>
        {
            RootNavigation.Navigate(typeof(AllAppsPage));
            await LibraryStore.Instance.StartAsync();
        };
    }
}
