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

        // Tema principal no app inteiro (janela e diálogos); as regiões recebem o seu ao abrir.
        ThemeManager.ApplyAll();

        MainWindow = new MainWindow();
        MainWindow.Show();
    }
}
