using System.Windows;
using LauncherApp.App.Services;

namespace LauncherApp.App;

public partial class App : Application
{
    private SingleInstance? _instance;

    public App()
    {
        // Antes de carregar qualquer XAML: um erro na abertura vira log e mensagem, não um fechamento mudo.
        CrashLog.Install(this);
    }

    public static SettingsStore Settings { get; } = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Já aberto: a outra cópia aparece e esta fecha.
        _instance = SingleInstance.TryStart();
        if (_instance is null)
        {
            Shutdown();
            return;
        }

        var settings = Settings.Load();
        LocalizationService.Apply(settings.Language);

        // Tema principal no app inteiro (janela e diálogos); as regiões recebem o seu ao abrir.
        ThemeManager.ApplyAll();

        var window = new MainWindow();
        MainWindow = window;
        _instance.OnShowRequested(window.ShowFromBackground);

        // "Iniciar com o Windows" abre direto na bandeja.
        if (e.Args.Contains(StartupRegistration.TrayArgument, StringComparer.OrdinalIgnoreCase))
        {
            window.StartInTray();
        }
        else
        {
            window.Show();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        PlayTracker.SaveProgress();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
