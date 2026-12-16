using System.Windows;
using System.Windows.Navigation;
using LauncherApp.App.Services;
using LauncherApp.App.Views;
using Wpf.Ui.Controls;

namespace LauncherApp.App;

/// <summary>Janela principal: lateral com as seções, a página atual, a tela de primeira execução e os avisos.</summary>
public partial class MainWindow : FluentWindow
{
    private LibraryPage? _library;
    private CollectionsPage? _collections;
    private SettingsPage? _settings;
    private CustomizePage? _customize;

    public MainWindow()
    {
        InitializeComponent();

        // Sem histórico: a lateral é a única navegação (Backspace e botão "voltar" do mouse não trocam de página).
        ContentFrame.Navigated += (_, _) =>
        {
            while (ContentFrame.CanGoBack)
            {
                ContentFrame.RemoveBackEntry();
            }
        };
        ContentFrame.Navigating += (_, e) =>
        {
            if (e.NavigationMode is NavigationMode.Back or NavigationMode.Forward)
            {
                e.Cancel = true;
            }
        };

        // Desinstalação entregue a um launcher (Steam, Epic...): reescaneia quando o usuário volta para cá.
        StateChanged += (_, _) => MediaService.Instance.SetMinimized(WindowState == WindowState.Minimized);

        Activated += async (_, _) =>
        {
            MediaService.Instance.WindowActivated();
            if (LibraryStore.Instance.PendingRescan)
            {
                await LibraryStore.Instance.RescanAsync();
            }
        };

        Loaded += async (_, _) =>
        {
            LibraryNav.IsChecked = true;
            await LibraryStore.Instance.StartAsync();
        };
    }

    private void OnNavigate(object sender, RoutedEventArgs e)
    {
        object page = sender == CollectionsNav ? _collections ??= new CollectionsPage()
            : sender == SettingsNav ? _settings ??= new SettingsPage()
            : sender == CustomizeNav ? _customize ??= new CustomizePage()
            : _library ??= new LibraryPage();
        ContentFrame.Navigate(page);
    }

    private void OnFinishFirstRun(object sender, RoutedEventArgs e) => LibraryStore.Instance.IsFirstRun = false;
}
