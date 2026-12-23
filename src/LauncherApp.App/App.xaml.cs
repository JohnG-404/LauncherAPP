using System.Diagnostics;
using System.IO;
using System.Windows;
using LauncherApp.App.Services;
using LauncherApp.Data;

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

    /// <summary>Fecha e abre de novo, esperando este processo sair: só uma cópia do app roda por vez.</summary>
    public static void Restart()
    {
        if (Environment.ProcessPath is { } exe)
        {
            Process.Start(new ProcessStartInfo(exe, RestartArgument + Environment.ProcessId) { UseShellExecute = false });
        }

        (Current.MainWindow as MainWindow)?.ExitApp();
    }

    private const string RestartArgument = "--apos=";

    private static void WaitForPrevious(IEnumerable<string> args)
    {
        if (args.FirstOrDefault(a => a.StartsWith(RestartArgument, StringComparison.Ordinal)) is not { } arg || !int.TryParse(arg[RestartArgument.Length..], out var id))
        {
            return;
        }

        try
        {
            using var previous = Process.GetProcessById(id);
            previous.WaitForExit(TimeSpan.FromSeconds(20));
        }
        catch (ArgumentException)
        {
            // já fechou
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        WaitForPrevious(e.Args);

        // Já aberto: a outra cópia aparece e esta fecha.
        _instance = SingleInstance.TryStart();
        if (_instance is null)
        {
            Shutdown();
            return;
        }

        // Antes de ler qualquer arquivo: um backup escolhido na abertura anterior toma o lugar deles.
        var (restored, restoreError) = ApplyRestore();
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

        if (restored)
        {
            LibraryStore.Instance.ShowNotice(LocalizationService.Get("Restore_Done"));
        }
        else if (restoreError is not null)
        {
            LibraryStore.Instance.ShowNotice(LocalizationService.Format("Restore_Failed", restoreError));
        }
    }

    private static (bool Done, string? Error) ApplyRestore()
    {
        try
        {
            return (LibraryBackup.ApplyPending(Core.AppPaths.DataDir), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (false, ex.Message); // fica preparada: a próxima abertura tenta de novo
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        PlayTracker.SaveProgress();
        _instance?.Dispose();
        base.OnExit(e);
    }
}
