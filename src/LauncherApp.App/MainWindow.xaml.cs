using System.ComponentModel;
using System.Windows;
using System.Windows.Navigation;
using LauncherApp.App.Services;
using LauncherApp.App.Views;
using LauncherApp.Core.Windowing;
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

    /// <summary>Normal ou maximizada: para onde a janela volta depois de minimizada ou escondida.</summary>
    private WindowState _openState = WindowState.Normal;

    public MainWindow()
    {
        InitializeComponent();
        RestorePlacement();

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

        StateChanged += (_, _) =>
        {
            if (WindowState != WindowState.Minimized)
            {
                _openState = WindowState;
            }

            UpdatePaused();
        };
        IsVisibleChanged += (_, _) => UpdatePaused();

        SourceInitialized += (_, _) =>
        {
            _tray = new TrayIcon(ShowFromBackground, ExitApp);
            _hotkey = new GlobalHotkey(this, ToggleFromHotkey);
            ApplyHotkey();
            App.Settings.Changed += (_, _) => ApplyHotkey();
        };

        // Desinstalação entregue a um launcher (Steam, Epic...): reescaneia quando o usuário volta para cá.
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
        var openState = _openState;
        WindowState = WindowState.Minimized;
        ShowInTaskbar = false;
        Show();
        Hide();
        ShowInTaskbar = true;
        WindowState = openState;
    }

    /// <summary>Traz a janela para a frente (bandeja, atalho global ou outra cópia aberta).</summary>
    public void ShowFromBackground()
    {
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = _openState;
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

    /// <summary>
    /// Abre onde a janela foi deixada. Sem posição guardada, ou se ela ficou num monitor que não existe mais, abre no
    /// centro do principal.
    /// </summary>
    private void RestorePlacement()
    {
        if (App.Settings.Current.Window is not { } saved)
        {
            return;
        }

        // A janela usa unidades do WPF; os monitores vêm em pixels.
        var primary = System.Windows.Forms.Screen.PrimaryScreen?.Bounds.Width ?? 0;
        var scale = primary > 0 && SystemParameters.PrimaryScreenWidth > 0 ? primary / SystemParameters.PrimaryScreenWidth : 1;
        var monitors = System.Windows.Forms.Screen.AllScreens.Select(s => s.WorkingArea)
            .Select(a => new WindowBounds(a.Left / scale, a.Top / scale, a.Width / scale, a.Height / scale));
        if (saved.Bounds?.FitTo(monitors, MinWidth, MinHeight) is { } bounds)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = bounds.Left;
            Top = bounds.Top;
            Width = bounds.Width;
            Height = bounds.Height;
        }

        if (saved.Maximized)
        {
            _openState = WindowState.Maximized;
            WindowState = WindowState.Maximized;
        }
    }

    /// <summary>Guarda a posição antes de esconder ou fechar. Já escondida, vale a que foi guardada ao esconder.</summary>
    private void SavePlacement()
    {
        if (!IsVisible || RestoreBounds is not { IsEmpty: false } r)
        {
            return;
        }

        var window = new WindowSettings(new WindowBounds(r.Left, r.Top, r.Width, r.Height), _openState == WindowState.Maximized);
        App.Settings.TrySave(App.Settings.Current with { Window = window });
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        SavePlacement();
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
            SavePlacement();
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
        if (!App.Settings.Current.CheckUpdates || (await Updater.CheckAsync()).Update is not { } update)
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
