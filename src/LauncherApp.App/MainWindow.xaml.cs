using System.ComponentModel;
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
    private TrayIcon? _tray;
    private GlobalHotkey? _hotkey;
    private bool _exiting;
    private bool _toldAboutTray;
    private Core.Updates.UpdateInfo? _pendingUpdate;
    private string? _appliedHotkey;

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
        StateChanged += (_, _) => UpdatePaused();
        IsVisibleChanged += (_, _) => UpdatePaused();

        SourceInitialized += (_, _) =>
        {
            _tray = new TrayIcon(ShowFromBackground, ExitApp);
            _hotkey = new GlobalHotkey(this, ToggleFromHotkey);
            ApplyHotkey();
            App.Settings.Changed += (_, _) => ApplyHotkey();
        };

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
            _ = CheckUpdatesAsync();
            await LibraryStore.Instance.StartAsync();
        };
    }

    /// <summary>Aberto pelo "Iniciar com o Windows": cria a janela sem mostrar, só o ícone na bandeja.</summary>
    public void StartInTray()
    {
        WindowState = WindowState.Minimized;
        ShowInTaskbar = false;
        Show();
        Hide();
        ShowInTaskbar = true;
        WindowState = WindowState.Normal;
    }

    /// <summary>Traz a janela para a frente (bandeja, atalho global ou outra cópia aberta).</summary>
    public void ShowFromBackground()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = WindowState.Normal;
        }

        Activate();
        Topmost = true; // garante a frente mesmo com outro programa em foco
        Topmost = false;
        Focus();
        if (_pendingUpdate is { } update)
        {
            _pendingUpdate = null;
            OfferUpdate(update);
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_exiting && App.Settings.Current.CloseToTray && _tray is not null)
        {
            e.Cancel = true;
            Hide();
            if (!_toldAboutTray)
            {
                _toldAboutTray = true;
                _tray.Notify(LocalizationService.Get("Tray_StillRunning"));
            }

            return;
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _hotkey?.Dispose();
        _tray?.Dispose();
        base.OnClosed(e);
        Application.Current.Shutdown();
    }

    private void ExitApp()
    {
        _exiting = true;
        Close();
    }

    private void ToggleFromHotkey()
    {
        if (IsVisible && IsActive && WindowState != WindowState.Minimized)
        {
            Hide();
        }
        else
        {
            ShowFromBackground();
        }
    }

    private void ApplyHotkey()
    {
        var text = App.Settings.Current.Hotkey;
        if (_hotkey is null || text == _appliedHotkey)
        {
            return;
        }

        _appliedHotkey = text;
        if (!_hotkey.Set(text))
        {
            LibraryStore.Instance.ShowNotice(LocalizationService.Format("Notice_HotkeyFailed", App.Settings.Current.Hotkey));
        }
    }

    private void UpdatePaused() => MediaService.Instance.SetMinimized(!IsVisible || WindowState == WindowState.Minimized);

    private async Task CheckUpdatesAsync()
    {
        if (!App.Settings.Current.CheckUpdates || await Updater.CheckAsync() is not { } update)
        {
            return;
        }

        if (IsVisible)
        {
            OfferUpdate(update);
        }
        else
        {
            _pendingUpdate = update;
            _tray?.Notify(LocalizationService.Format("Update_Available", update.Version.ToString(3)));
        }
    }

    /// <summary>Pergunta se quer atualizar; sim baixa, roda o instalador e fecha o app.</summary>
    public async void OfferUpdate(Core.Updates.UpdateInfo update)
    {
        var body = new System.Windows.Controls.TextBlock
        {
            Text = LocalizationService.Format("Update_Body", update.Version.ToString(3), Updater.Current.ToString(3)),
            TextWrapping = TextWrapping.Wrap,
        };
        if (!Views.Dialogs.DialogWindow.Show(LocalizationService.Get("Update_Title"), body, LocalizationService.Get("Update_Install"), closeText: LocalizationService.Get("Update_Later")))
        {
            return;
        }

        LibraryStore.Instance.ShowNotice(LocalizationService.Get("Update_Downloading"));
        if (await Updater.InstallAsync(update))
        {
            ExitApp();
        }
        else
        {
            LibraryStore.Instance.ShowNotice(LocalizationService.Get("Update_Failed"));
        }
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
