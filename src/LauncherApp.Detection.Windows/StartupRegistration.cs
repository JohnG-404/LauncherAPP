namespace LauncherApp.Detection.Windows;

/// <summary>"Iniciar com o Windows": uma entrada em HKCU\...\Run que abre o app direto na bandeja.</summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>Onde o Gerenciador de Tarefas e as Configurações do Windows guardam o que o usuário desligou, sem mexer na entrada.</summary>
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string AppName = "LauncherAPP";
    public const string TrayArgument = "--tray";

    /// <summary>Se o Windows vai mesmo abrir o app: a entrada existe e não foi desligada por fora.</summary>
    public static bool IsEnabled(string name = AppName)
    {
        using var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey);
        using var approved = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ApprovedKey);

        // O primeiro byte é par quando está ligado (2, 6) e ímpar quando está desligado (3, 7). Sem o valor, vale ligado.
        return run?.GetValue(name) is string && !(approved?.GetValue(name) is byte[] { Length: > 0 } state && (state[0] & 1) == 1);
    }

    public static void Set(bool enabled, string name = AppName)
    {
        using var run = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
        if (!enabled)
        {
            run.DeleteValue(name, throwOnMissingValue: false);
            return;
        }

        if (Environment.ProcessPath is { } exe)
        {
            run.SetValue(name, $"\"{exe}\" {TrayArgument}");
            using var approved = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            approved?.DeleteValue(name, throwOnMissingValue: false); // senão continuaria desligado pelo Windows
        }
    }
}
