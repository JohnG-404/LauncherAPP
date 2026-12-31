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
    private StoragePage? _storage;
    private RunningPage? _running;
    private UpdatesPage? _updates;
    private SettingsPage? _settings;
    private CustomizePage? _customize;
    private TrayIcon? _tray;
    private GlobalHotkey? _hotkey;
    private readonly LibraryWatcher _watcher = new();
    private readonly PlayDetector _detector = new();
    private readonly System.Windows.Threading.DispatcherTimer _updateTimer = new() { Interval = Core.Updates.UpdateSchedule.Tick };
    private readonly Core.Updates.UpdateSchedule _updateSchedule = new();

    /// <summary>Versão que já abriu a pergunta nesta abertura do app: quem escolheu "Depois" não é avisado de novo.</summary>
    private Version? _offeredUpdate;

    /// <summary>Versão já avisada pelo balão da bandeja.</summary>
    private Version? _trayUpdate;
    private bool _checkingUpdates;
    private bool _updating;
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
        ThemeManager.Changed += (_, _) => ApplyLayout();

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
            if (WindowState != WindowState.Minimized && !ControllerMode.IsOn)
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
            _ = MeasuredFps.Instance.RefreshAsync();
            _ = OtimizadorLink.Instance.RefreshAsync();
            if (LibraryStore.Instance.PendingRescan)
            {
                await LibraryStore.Instance.RescanAsync();
            }
            else
            {
                _watcher.WindowActivated();
            }

            // Achada com a janela minimizada, ou publicada enquanto o app estava aberto.
            if (_pendingUpdate is { } update)
            {
                _pendingUpdate = null;
                AnnounceUpdate(update);
            }
            else if (IsLoaded)
            {
                _ = CheckUpdatesAsync(opening: false); // a consulta da abertura é a do Loaded
            }
        };

        Loaded += async (_, _) =>
        {
            LibraryNav.IsChecked = true;
            _ = CheckUpdatesAsync(opening: true);
            _updateTimer.Tick += (_, _) =>
            {
                _ = CheckUpdatesAsync(opening: false);
                _ = LibraryStore.Instance.BackupAsync();
            };
            _updateTimer.Start();
            StartGamepad();
            _watcher.Start(() => IsVisible && WindowState != WindowState.Minimized);
            await LibraryStore.Instance.StartAsync();
            _detector.Start();

            // Aberto na bandeja, a janela não foi ativada.
            _ = MeasuredFps.Instance.RefreshAsync();
            _ = OtimizadorLink.Instance.RefreshAsync();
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
        // Antes de a janela ser ativada: aqui a pergunta aparece na hora, no lugar do aviso do rodapé.
        var pending = _pendingUpdate;
        _pendingUpdate = null;
        Show();
        if (WindowState == WindowState.Minimized)
        {
            WindowState = ControllerMode.IsOn ? WindowState.Maximized : _openState;
        }

        Activate();
        Topmost = true; // garante a frente mesmo com outro programa em foco
        Topmost = false;
        Focus();
        if (pending is { } update)
        {
            OfferUpdate(update);
        }
    }

    /// <summary>Outra cópia do app foi aberta: por um atalho, abre o item dele; sozinha, traz esta janela.</summary>
    public void HandleRequests()
    {
        var keys = SingleInstance.Requests.Take(DateTimeOffset.Now);
        if (keys.Count == 0)
        {
            ShowFromBackground();
        }

        foreach (var key in keys)
        {
            _ = OpenRequestedAsync(key);
        }
    }

    /// <summary>Abre o item de um atalho sem mostrar a janela; ela só aparece se algo deu errado.</summary>
    public async Task OpenRequestedAsync(string key)
    {
        var store = LibraryStore.Instance;
        await store.Loaded;
        if (store.Find(key) is not { } item)
        {
            store.ShowError(LocalizationService.Get("Notice_ShortcutGone"));
            ShowFromBackground();
        }
        else if (!ActionRunner.Open(item) && store.IsErrorNotice)
        {
            ShowFromBackground();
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
        if (!IsVisible || ControllerMode.IsOn || RestoreBounds is not { IsEmpty: false } r)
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
        _updateTimer.Stop();
        _watcher.Dispose();
        _detector.Dispose();
        _hotkey?.Dispose();
        _tray?.Dispose();
        base.OnClosed(e);
        Application.Current.Shutdown();
    }

    public void ExitApp()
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
            if (!ControllerMode.IsOn && !LibraryStore.Instance.IsFirstRun)
            {
                LibraryNav.IsChecked = true;
                GamepadNavigator.WhenReady(() => _library?.FocusSearch());
            }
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
            LibraryStore.Instance.ShowError(LocalizationService.Format("Notice_HotkeyFailed", App.Settings.Current.Hotkey));
        }
    }

    private void UpdatePaused() => MediaService.Instance.SetMinimized(!IsVisible || WindowState == WindowState.Minimized);

    /// <summary>
    /// Ao abrir, de hora em hora e ao voltar para a janela (no máximo uma consulta por hora). Fora da abertura o aviso é
    /// o do rodapé: uma pergunta no meio da tela atrapalharia quem está usando.
    /// </summary>
    private async Task CheckUpdatesAsync(bool opening)
    {
        var now = DateTimeOffset.Now;
        if (_checkingUpdates || _updating || !App.Settings.Current.CheckUpdates || !_updateSchedule.IsDue(now))
        {
            return;
        }

        _checkingUpdates = true;
        var result = new UpdateCheckResult(null, Failed: true);
        try
        {
            result = await Updater.CheckAsync();
        }
        finally
        {
            _checkingUpdates = false;
            _updateSchedule.Checked(now, result.Failed);
        }

        if (result.Update is not { } update || update.Version == _offeredUpdate)
        {
            return;
        }

        if (IsVisible && opening)
        {
            OfferUpdate(update);
        }
        else if (IsVisible && WindowState != WindowState.Minimized)
        {
            AnnounceUpdate(update);
        }
        else
        {
            _pendingUpdate = update;
            if (_trayUpdate != update.Version)
            {
                _trayUpdate = update.Version;
                _tray?.Notify(LocalizationService.Format("Update_Available", update.Version.ToString(3)));
            }
        }
    }

    /// <summary>Aviso no rodapé com o botão que abre a pergunta. Volta a cada consulta até a pergunta ser aberta.</summary>
    private void AnnounceUpdate(Core.Updates.UpdateInfo update) => LibraryStore.Instance.ShowNotice(
        LocalizationService.Format("Update_Available", update.Version.ToString(3)),
        LocalizationService.Get("Update_See"),
        () => OfferUpdate(update),
        TimeSpan.FromSeconds(30));

    /// <summary>Pergunta se quer atualizar; sim baixa, roda o instalador e fecha o app.</summary>
    public async void OfferUpdate(Core.Updates.UpdateInfo update)
    {
        if (_updating)
        {
            return; // já está baixando
        }

        _offeredUpdate = update.Version;

        var body = new System.Windows.Controls.StackPanel();
        body.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = LocalizationService.Format("Update_Body", update.Version.ToString(3), Updater.Current.ToString(3)),
            TextWrapping = TextWrapping.Wrap,
        });

        // As notas das releases são escritas em português.
        if (update.Notes is { } notes && System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt")
        {
            body.Children.Add(new System.Windows.Controls.ScrollViewer
            {
                MaxHeight = 260,
                Margin = new Thickness(0, 16, 0, 0),
                VerticalScrollBarVisibility = System.Windows.Controls.ScrollBarVisibility.Auto,
                Content = new System.Windows.Controls.TextBlock { Text = notes, TextWrapping = TextWrapping.Wrap },
            });
        }

        if (!Views.Dialogs.DialogWindow.Show(LocalizationService.Get("Update_Title"), body, LocalizationService.Get("Update_Install"), closeText: LocalizationService.Get("Update_Later")))
        {
            return;
        }

        _updating = true;
        LibraryStore.Instance.ShowDownload(LocalizationService.Get("Update_Downloading"));
        var progress = new Progress<(long Done, long? Total)>(p =>
        {
            if (_updating && p.Total is > 0 and var total)
            {
                const double Mb = 1024 * 1024;
                LibraryStore.Instance.ShowDownload(
                    LocalizationService.Format("Update_Progress", (p.Done / Mb).ToString("0"), (total / Mb).ToString("0")),
                    (int)(100 * p.Done / total));
            }
        });
        var installing = await Updater.InstallAsync(update, progress);
        _updating = false;
        LibraryStore.Instance.ShowDownload(null);
        if (installing)
        {
            ExitApp();
        }
        else
        {
            LibraryStore.Instance.ShowError(LocalizationService.Get("Update_Failed"));
        }
    }

    private void OnNavigate(object sender, RoutedEventArgs e)
    {
        object page = sender == CollectionsNav ? _collections ??= new CollectionsPage()
            : sender == RunningNav ? _running ??= new RunningPage()
            : sender == UpdatesNav ? _updates ??= new UpdatesPage()
            : sender == SpaceNav ? _storage ??= new StoragePage()
            : sender == SettingsNav ? _settings ??= new SettingsPage()
            : sender == CustomizeNav ? _customize ??= new CustomizePage()
            : _library ??= CreateLibrary();
        ContentFrame.Navigate(page);
        ApplyLayout();
        BuildHints();
    }

    private LibraryPage CreateLibrary()
    {
        var page = new LibraryPage();
        StageBackdrop.DataContext = page.ViewModel;
        page.ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(ViewModels.LibraryViewModel.IsStage) or nameof(ViewModels.LibraryViewModel.HasSelection))
            {
                ApplyLayout();
            }
            else if (e.PropertyName == nameof(ViewModels.LibraryViewModel.IsSelecting))
            {
                BuildHints();
            }
        };
        return page;
    }

    /// <summary>
    /// Com o Palco escolhido a navegação vai para uma faixa no alto, em todas as páginas; na biblioteca, a arte do item fica
    /// atrás da janela inteira e a faixa e o título ficam direto sobre ela.
    /// </summary>
    private void ApplyLayout()
    {
        var onTop = ControllerMode.Layout == Core.Library.LibraryLayout.Palco;
        var overArt = LibraryNav.IsChecked == true && _library?.ViewModel is { IsStage: true, HasSelection: true };
        StageBackdrop.Visibility = overArt ? Visibility.Visible : Visibility.Collapsed;
        TitleBackdrop.Opacity = RailBackdrop.Opacity = overArt ? 0 : 1;

        // Sobre a arte, o texto da navegação é o da vitrine; na lateral normal, o do tema da lateral.
        Rail.Resources.Remove("Theme.RailItemInk");
        Rail.Resources.Remove("Theme.RailItemActiveInk");
        if (overArt)
        {
            Rail.Resources["Theme.RailItemInk"] = Rail.Resources["Theme.RailItemActiveInk"] = StageBackdrop.FindResource("Theme.HeroInk");
        }

        System.Windows.Controls.Grid.SetRowSpan(Rail, onTop ? 1 : 2);
        System.Windows.Controls.Grid.SetColumnSpan(Rail, onTop ? 2 : 1);
        System.Windows.Controls.Grid.SetRow(ContentFrame, onTop ? 2 : 1);
        System.Windows.Controls.Grid.SetRowSpan(ContentFrame, onTop ? 1 : 2);
        RailEdge.Visibility = onTop ? Visibility.Collapsed : Visibility.Visible;
        RailBackdrop.BorderThickness = onTop ? new Thickness(0) : new Thickness(0, 0, 1, 0);
        RailItems.Width = onTop ? double.NaN : 104;
        RailItems.Margin = onTop ? new Thickness(28, 6, 28, 6) : new Thickness(0, 8, 0, 12);
        RailLogo.Margin = onTop ? new Thickness(0, 0, 18, 0) : new Thickness(0, 0, 0, 18);
        System.Windows.Controls.DockPanel.SetDock(RailLogo, onTop ? System.Windows.Controls.Dock.Left : System.Windows.Controls.Dock.Top);
        System.Windows.Controls.DockPanel.SetDock(SettingsNav, onTop ? System.Windows.Controls.Dock.Right : System.Windows.Controls.Dock.Bottom);
        RailPages.Orientation = onTop ? System.Windows.Controls.Orientation.Horizontal : System.Windows.Controls.Orientation.Vertical;
        RailPages.HorizontalAlignment = onTop ? HorizontalAlignment.Left : HorizontalAlignment.Center;
        var style = (Style)FindResource(onTop ? "StageNavButton" : "RailButton");
        foreach (var button in Sections)
        {
            button.Style = style;
        }
    }

    private void OnFinishFirstRun(object sender, RoutedEventArgs e) => LibraryStore.Instance.IsFirstRun = false;
}
