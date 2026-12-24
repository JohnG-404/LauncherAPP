using System.Diagnostics;
using System.IO;
using System.Windows;
using LauncherApp.App.Services;
using LauncherApp.Core.Actions;
using LauncherApp.Data;
using LauncherApp.Detection.Windows;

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
        var openKey = OpenRequests.KeyFrom(e.Args);
        _instance = SingleInstance.TryStart(openKey);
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

        var recovery = RecoverLibrary();

        var window = new MainWindow();
        MainWindow = window;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        _instance.OnShowRequested(window.HandleRequests);
        TaskbarList.Start();

        // Um atalho só quer abrir o jogo: o app fica na bandeja, contando o tempo.
        if (openKey is not null)
        {
            window.StartInTray();
            _ = window.OpenRequestedAsync(openKey);
        }

        // "Iniciar com o Windows" também abre direto na bandeja.
        else if (e.Args.Contains(StartupRegistration.TrayArgument, StringComparer.OrdinalIgnoreCase))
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
            LibraryStore.Instance.ShowError(LocalizationService.Format("Restore_Failed", restoreError));
        }
        else if (recovery is { Failed: true })
        {
            LibraryStore.Instance.ShowError(recovery.Text);
        }
        else if (recovery is not null)
        {
            LibraryStore.Instance.ShowNotice(recovery.Text);
        }
    }

    private sealed record Recovery(string Text, bool Failed);

    /// <summary>
    /// Se a biblioteca não abre mais, ou sumiu, oferece o backup mais novo. Precisa acontecer antes da janela principal,
    /// que já lê o banco.
    /// </summary>
    /// <returns>O que dizer ao usuário depois; null se estava tudo bem.</returns>
    private Recovery? RecoverLibrary()
    {
        try
        {
            var health = new LibraryRepository(LibraryRepository.DefaultPath).Check();
            var auto = new AutoBackup(Core.AppPaths.DataDir);
            if (health == LibraryHealth.Ok || (auto.FindLatest() is var backup && backup is null && health == LibraryHealth.Missing))
            {
                return null; // tudo certo, ou é a primeira vez
            }

            if (backup is not null && AskRestore(health, backup.Info))
            {
                auto.Restore(backup.File, DateTimeOffset.Now);
                return new Recovery(LocalizationService.Get("Restore_Done"), Failed: false);
            }

            return health == LibraryHealth.Missing
                ? null
                : new Recovery(LocalizationService.Format("Damaged_Started", Path.GetFileName(auto.SetAside(DateTimeOffset.Now))), Failed: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BackupException or Microsoft.Data.Sqlite.SqliteException)
        {
            return new Recovery(LocalizationService.Format("Restore_Failed", ex.Message), Failed: true);
        }
    }

    private bool AskRestore(LibraryHealth health, BackupInfo backup)
    {
        // Fechar o diálogo não pode encerrar o app: enquanto não há janela principal, ele é a única.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var body = new System.Windows.Controls.TextBlock
        {
            Text = LocalizationService.Format("Damaged_Body", backup.CreatedAt.LocalDateTime.ToString("g"), backup.Items),
            TextWrapping = TextWrapping.Wrap,
        };
        body.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "Theme.Ink2");
        return Views.Dialogs.DialogWindow.Show(
            LocalizationService.Get(health == LibraryHealth.Missing ? "Damaged_MissingTitle" : "Damaged_Title"),
            body,
            LocalizationService.Get("Damaged_Restore"),
            LocalizationService.Get("Damaged_StartOver"));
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
