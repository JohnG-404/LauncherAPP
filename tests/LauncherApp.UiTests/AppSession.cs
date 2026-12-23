using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using LauncherApp.Core;
using LauncherApp.Core.Models;
using LauncherApp.Data;

namespace LauncherApp.UiTests;

/// <summary>O app aberto com uma pasta de dados só do teste: nada toca na biblioteca de quem roda, nem na internet.</summary>
public sealed class AppSession : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    private readonly UIA3Automation _automation = new();
    private Application? _app;

    /// <param name="sources">Origens ligadas; as outras não são escaneadas.</param>
    public AppSession(params AppSource[] sources)
    {
        Directory.CreateDirectory(DataDir);
        File.WriteAllText(Path.Combine(DataDir, "settings.json"), JsonSerializer.Serialize(new
        {
            Language = "pt-BR",
            DownloadCovers = false,
            DownloadIcons = false,
            CheckUpdates = false,
            CloseToTray = false,
            Hotkey = "",
            DisabledSources = Enum.GetValues<AppSource>().Except(sources).Select(s => s.ToString()),
        }));
        Library = new LibraryRepository(Path.Combine(DataDir, "library.db"));
    }

    public string DataDir { get; } = Path.Combine(Path.GetTempPath(), "LauncherAPP-ui-" + Guid.NewGuid().ToString("N"));

    public LibraryRepository Library { get; }

    public Window Main { get; private set; } = null!;

    public void Seed(params string[] names)
    {
        Library.Initialize();
        foreach (var name in names)
        {
            Library.AddManual(new AppEntry { Source = AppSource.Manual, SourceId = name, Name = name, ExePath = $@"C:\Teste\{name}.exe" }, null, DateTimeOffset.Now);
        }
    }

    public void Start()
    {
        var info = new ProcessStartInfo(AppExe()) { UseShellExecute = false };
        info.Environment[AppPaths.DataDirVariable] = DataDir;
        _app = Application.Launch(info);
        Main = _app.GetMainWindow(_automation, Timeout) ?? throw new InvalidOperationException("A janela não abriu. " + CrashLog());
    }

    /// <summary>Fecha pela janela, como o usuário, e espera o processo sair.</summary>
    public void CloseApp()
    {
        Main.Close();
        Until(() => _app!.HasExited, "o app fechar");
        _app!.Dispose();
        _app = null;
    }

    public AutomationElement Find(string automationId, AutomationElement? inside = null) =>
        Wait(() => (inside ?? Main).FindFirstDescendant(automationId), automationId);

    public AutomationElement FindByName(string name) => Wait(() => Main.FindFirstDescendant(c => c.ByName(name)), name);

    /// <summary>Uma janela do app que não é a principal: diálogo ou seletor de arquivos.</summary>
    public AutomationElement FindInDialogs(string automationId) => Wait(
        () => _automation.GetDesktop()
            .FindAllDescendants(c => c.ByAutomationId(automationId).And(c.ByProcessId(_app!.ProcessId)))
            .FirstOrDefault(e => e.IsEnabled),
        automationId);

    public void Until(Func<bool> condition, string what)
    {
        if (!Retry.WhileFalse(condition, Timeout, TimeSpan.FromMilliseconds(200), ignoreException: true).Success)
        {
            throw new TimeoutException($"Esperando {what}. {CrashLog()}");
        }
    }

    public void Dispose()
    {
        if (_app is { HasExited: false })
        {
            _app.Kill();
            _app.WaitWhileMainHandleIsMissing(TimeSpan.FromSeconds(1));
        }

        _app?.Dispose();
        _automation.Dispose();
        try
        {
            Directory.Delete(DataDir, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // arquivo ainda preso pelo app que acabou de fechar: fica na pasta temporária
        }
    }

    private AutomationElement Wait(Func<AutomationElement?> find, string what) =>
        Retry.WhileNull(find, Timeout, TimeSpan.FromMilliseconds(200), ignoreException: true).Result
            ?? throw new TimeoutException($"Não apareceu: {what}. {CrashLog()}");

    private string CrashLog()
    {
        var log = Path.Combine(DataDir, "crash.log");
        return File.Exists(log) ? File.ReadAllText(log) : "(sem crash.log)";
    }

    private static string AppExe([CallerFilePath] string thisFile = "")
    {
#if DEBUG
        const string configuration = "Debug";
#else
        const string configuration = "Release";
#endif
        return Path.GetFullPath(Path.Combine(
            Path.GetDirectoryName(thisFile)!, "..", "..", "src", "LauncherApp.App", "bin", configuration, "net10.0-windows10.0.19041.0", "LauncherAPP.exe"));
    }
}
