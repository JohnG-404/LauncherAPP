using LauncherApp.App.Views;
using Wpf.Ui.Controls;

namespace LauncherApp.App;

public partial class MainWindow : FluentWindow
{
    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => RootNavigation.Navigate(typeof(AllAppsPage));
    }
}
