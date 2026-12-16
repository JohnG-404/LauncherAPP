using System.Windows;
using LauncherApp.App.Services;

namespace LauncherApp.App;

public partial class App : Application
{
    public static SettingsStore Settings { get; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var settings = Settings.Load();
        LocalizationService.Apply(settings.Language);
        ThemeService.Apply(settings.Theme);

        MainWindow = new MainWindow();
        MainWindow.Show();
    }
}
