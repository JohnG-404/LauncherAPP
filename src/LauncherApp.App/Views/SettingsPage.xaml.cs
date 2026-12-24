using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Data;
using LauncherApp.Detection.Windows;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LauncherApp.App.Views;

/// <summary>Idioma, origens, reescanear, capas, bandeja/atalho/início/atualizações, itens escondidos e informações do app.</summary>
public partial class SettingsPage : Page
{
    private readonly LibraryStore _store = LibraryStore.Instance;
    private bool _ready;

    public SettingsPage()
    {
        InitializeComponent();

        var settings = App.Settings.Current;
        LanguageBox.SelectedItem = LanguageBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == settings.Language) ?? LanguageBox.Items[0];
        VersionRun.Text = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";
        DataPathText.Text = DataFolder;
        HiddenList.ItemsSource = _store.HiddenItems;
        DownloadCovers.IsChecked = settings.DownloadCovers;
        DownloadIcons.IsChecked = settings.DownloadIcons;
        SteamGridKey.Password = settings.SteamGridDbKey ?? "";
        CollectionShelves.IsChecked = settings.CollectionShelves;
        ShowRecents.IsChecked = settings.ShowRecents;
        CloseToTray.IsChecked = settings.CloseToTray;
        StartWithWindows.IsChecked = StartupRegistration.IsEnabled();
        TrackOutside.IsChecked = settings.TrackOutside;
        HotkeyBox.Text = settings.Hotkey;
        CheckUpdates.IsChecked = settings.CheckUpdates;
        UseGamepad.IsChecked = settings.UseGamepad;
        StartInControllerMode.IsChecked = settings.StartInControllerMode;

        _store.Reloaded += (_, _) => Refresh();
        _store.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(LibraryStore.IsScanning) or nameof(LibraryStore.LastScan))
            {
                Refresh();
            }
        };
        LocalizationService.LanguageChanged += (_, _) => Refresh();
        Refresh();
        _ready = true;

        // O Gerenciador de Tarefas ou outro programa pode ter ligado ou desligado com o app aberto.
        IsVisibleChanged += (_, _) => ShowStartup();
        Application.Current.Activated += (_, _) => ShowStartup();
    }

    /// <summary>Marca "Iniciar com o Windows" como está no Windows agora, sem gravar nada.</summary>
    private void ShowStartup()
    {
        if (IsVisible)
        {
            _ready = false;
            StartWithWindows.IsChecked = StartupRegistration.IsEnabled();
            _ready = true;
        }
    }

    private static string DataFolder => Path.GetDirectoryName(LibraryRepository.DefaultPath)!;

    private void Refresh()
    {
        HiddenEmpty.Visibility = _store.HiddenItems.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ScanText.Text = _store.IsScanning ? LocalizationService.Get("Status_Scanning")
            : _store.LastScan is { } at ? LocalizationService.Format("Status_LastScan", at.LocalDateTime.ToShortTimeString())
            : "";
        BuildSources();
        BuildFolders();
    }

    private void BuildFolders()
    {
        FoldersPanel.Children.Clear();
        foreach (var folder in App.Settings.Current.GameFolders)
        {
            var remove = new Wpf.Ui.Controls.Button { Content = LocalizationService.Get("Settings_FolderRemove"), Tag = folder };
            System.Windows.Automation.AutomationProperties.SetName(remove, LocalizationService.Format("Settings_FolderRemoveNamed", folder));
            remove.Click += OnRemoveFolder;
            var path = new TextBlock { Text = folder, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = folder };
            path.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink");
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            DockPanel.SetDock(remove, Dock.Right);
            row.Children.Add(remove);
            row.Children.Add(path);
            FoldersPanel.Children.Add(row);
        }
    }

    private void OnAddFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = LocalizationService.Get("Settings_FolderAdd") };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        var folders = App.Settings.Current.GameFolders;
        if (!PortableFolders.CanUse(dialog.FolderName, Environment.GetFolderPath(Environment.SpecialFolder.Windows)))
        {
            _store.ShowError(LocalizationService.Get("Settings_FolderRefused"));
        }
        else if (!folders.Contains(dialog.FolderName, StringComparer.OrdinalIgnoreCase))
        {
            _ = _store.SetGameFoldersAsync([.. folders, dialog.FolderName]);
            BuildFolders();
        }
    }

    private void OnRemoveFolder(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string folder })
        {
            _ = _store.SetGameFoldersAsync(App.Settings.Current.GameFolders.Where(f => f != folder).ToList());
            BuildFolders();
        }
    }

    /// <summary>Uma chave por origem, com quantos itens ela achou no último escaneamento.</summary>
    private void BuildSources()
    {
        SourcesPanel.Children.Clear();
        var disabled = App.Settings.Current.DisabledSources;
        foreach (var source in Enum.GetValues<AppSource>().Where(s => s != AppSource.Manual))
        {
            var report = _store.LastReports.FirstOrDefault(r => r.Source == source);
            var detail = disabled.Contains(source) ? LocalizationService.Get("Settings_SourceOff")
                : report is null ? ""
                : report.Error is not null ? LocalizationService.Get("FirstRun_Failed")
                : LocalizationService.Format("Status_Items", report.Count);

            var toggle = new ToggleSwitch { IsChecked = !disabled.Contains(source), Tag = source };
            System.Windows.Automation.AutomationProperties.SetName(toggle, LocalizationService.Get("Source_" + source));
            toggle.Checked += OnSourceToggled;
            toggle.Unchecked += OnSourceToggled;

            var dot = new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = SourceBrushes.For(source), Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            var name = new TextBlock { Text = LocalizationService.Get("Source_" + source), VerticalAlignment = VerticalAlignment.Center };
            name.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink");
            var count = new TextBlock { Text = detail, Margin = new Thickness(10, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            count.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");

            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 6) };
            DockPanel.SetDock(toggle, Dock.Right);
            row.Children.Add(toggle);
            row.Children.Add(dot);
            row.Children.Add(name);
            row.Children.Add(count);
            SourcesPanel.Children.Add(row);
        }
    }

    private void OnSourceToggled(object sender, RoutedEventArgs e)
    {
        if (!_ready || sender is not ToggleSwitch { Tag: AppSource source } toggle)
        {
            return;
        }

        var disabled = new HashSet<AppSource>(App.Settings.Current.DisabledSources);
        if (toggle.IsChecked == true)
        {
            disabled.Remove(source);
        }
        else
        {
            disabled.Add(source);
        }

        App.Settings.Save(App.Settings.Current with { DisabledSources = disabled });
        _ = _store.RescanAsync();
    }

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || (LanguageBox.SelectedItem as ComboBoxItem)?.Tag is not string language)
        {
            return;
        }

        LocalizationService.Apply(language);
        App.Settings.Save(App.Settings.Current with { Language = language });
    }

    private void OnSystemOption(object sender, RoutedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }

        if (sender == StartWithWindows)
        {
            try
            {
                StartupRegistration.Set(StartWithWindows.IsChecked == true);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                _store.ShowError(LocalizationService.Format("Status_Error", ex.Message));
            }

            ShowStartup();
        }

        App.Settings.Save(App.Settings.Current with
        {
            DownloadCovers = DownloadCovers.IsChecked == true,
            DownloadIcons = DownloadIcons.IsChecked == true,
            CollectionShelves = CollectionShelves.IsChecked == true,
            ShowRecents = ShowRecents.IsChecked == true,
            CloseToTray = CloseToTray.IsChecked == true,
            StartWithWindows = StartWithWindows.IsChecked == true,
            TrackOutside = TrackOutside.IsChecked == true,
            CheckUpdates = CheckUpdates.IsChecked == true,
            UseGamepad = UseGamepad.IsChecked == true,
            StartInControllerMode = StartInControllerMode.IsChecked == true,
        });
    }

    private void OnControllerMode(object sender, RoutedEventArgs e) => (Window.GetWindow(this) as MainWindow)?.ToggleControllerMode();

    private void OnSteamGridKey(object sender, RoutedEventArgs e)
    {
        var key = SteamGridKey.Password.Trim();
        if (key != (App.Settings.Current.SteamGridDbKey ?? ""))
        {
            App.Settings.Save(App.Settings.Current with { SteamGridDbKey = key.Length == 0 ? null : key });
        }
    }

    private void OnGetSteamGridKey(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("https://www.steamgriddb.com/profile/preferences/api") { UseShellExecute = true });

    private void OnHotkeyKey(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            OnHotkeyCommit(sender, e);
        }
    }

    private void OnHotkeyCommit(object sender, RoutedEventArgs e)
    {
        var text = HotkeyBox.Text.Trim();
        var parsed = Core.Text.HotkeyText.Parse(text);
        if (text.Length > 0 && parsed is null)
        {
            HotkeyHint.Text = LocalizationService.Get("Settings_HotkeyInvalid");
            return;
        }

        HotkeyHint.Text = LocalizationService.Get("Settings_HotkeyHint");
        var value = parsed?.ToString() ?? "";
        HotkeyBox.Text = value;
        if (value != App.Settings.Current.Hotkey)
        {
            App.Settings.Save(App.Settings.Current with { Hotkey = value });
        }
    }

    private async void OnCheckNow(object sender, RoutedEventArgs e)
    {
        UpdateText.Text = LocalizationService.Get("Update_Checking");
        var (update, failed) = await Updater.CheckAsync();
        UpdateText.Text = failed ? LocalizationService.Get("Update_CheckFailed")
            : update is null ? LocalizationService.Format("Update_UpToDate", Updater.Current.ToString(3))
            : LocalizationService.Format("Update_Available", update.Version.ToString(3));
        if (update is not null && Window.GetWindow(this) is MainWindow main)
        {
            main.OfferUpdate(update);
        }
    }

    private void OnRescan(object sender, RoutedEventArgs e) => _ = _store.RescanAsync();

    private void OnUnhide(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AppItemViewModel item })
        {
            _ = _store.SetHiddenAsync(item.Key, false);
        }
    }

    private void OnOpenDataFolder(object sender, RoutedEventArgs e)
    {
        if (Directory.Exists(DataFolder))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{DataFolder}\"") { UseShellExecute = false });
        }
    }
}
