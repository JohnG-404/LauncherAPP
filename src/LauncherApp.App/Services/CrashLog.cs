using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;

namespace LauncherApp.App.Services;

/// <summary>
/// Erros não tratados vão para %LocalAppData%\LauncherAPP\crash.log, com versão do app e do Windows,
/// e aparecem numa mensagem em vez de o app sumir sem aviso.
/// </summary>
public static class CrashLog
{
    private static int _shown;

    public static string Path => System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LauncherAPP", "crash.log");

    /// <summary>Registra os ganchos. Chamado antes de qualquer XAML ser carregado.</summary>
    public static void Install(Application app)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Report(e.ExceptionObject as Exception, "AppDomain", fatal: true);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Write(e.Exception, "Task");
            e.SetObserved();
        };
        app.DispatcherUnhandledException += (_, e) =>
        {
            // Durante a abertura não há como seguir: fecha de vez (senão fica um processo invisível segurando a instância única).
            var starting = app.MainWindow is not { IsLoaded: true };
            Report(e.Exception, starting ? "Dispatcher (abertura)" : "Dispatcher", fatal: starting);
            e.Handled = true;
            if (starting)
            {
                app.Shutdown(1);
            }
        };
    }

    public static void Write(Exception? ex, string where)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            var text = new StringBuilder()
                .AppendLine("==== " + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz") + " [" + where + "]")
                .AppendLine("LauncherAPP " + (typeof(CrashLog).Assembly.GetName().Version?.ToString(3) ?? "?")
                    + " | " + Environment.OSVersion.VersionString + " | " + (Environment.Is64BitProcess ? "x64" : "x86"))
                .AppendLine(ex?.ToString() ?? "(sem detalhes)")
                .AppendLine();
            File.AppendAllText(Path, text.ToString());
        }
        catch (Exception logError) when (logError is IOException or UnauthorizedAccessException)
        {
            // sem onde gravar: segue para a mensagem
        }
    }

    private static void Report(Exception? ex, string where, bool fatal)
    {
        Write(ex, where);
        if (Interlocked.Exchange(ref _shown, 1) == 1)
        {
            return; // uma mensagem só, mesmo com erros em cascata
        }

        var message = "O LauncherAPP encontrou um erro" + (fatal ? " e vai fechar" : "") + ".\n\n"
            + (ex?.GetBaseException().Message ?? "") + "\n\nDetalhes em:\n" + Path;
        try
        {
            MessageBox.Show(message, "LauncherAPP", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception boxError) when (boxError is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // sem interface disponível
        }
        finally
        {
            if (!fatal)
            {
                Interlocked.Exchange(ref _shown, 0);
            }
        }
    }
}
