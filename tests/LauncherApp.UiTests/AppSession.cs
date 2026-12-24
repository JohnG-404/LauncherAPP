using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Tools;
using FlaUI.UIA3;
using LauncherApp.Core;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Core.Themes;
using LauncherApp.Data;

// O app só abre uma vez por usuário: dois testes ao mesmo tempo disputariam a mesma janela.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace LauncherApp.UiTests;

/// <summary>O app aberto com uma pasta de dados só do teste: nada toca na biblioteca de quem roda, nem na internet.</summary>
public sealed class AppSession : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);
    private readonly UIA3Automation _automation = new();
    private readonly AppSource[] _sources;
    private Application? _app;

    /// <param name="sources">Origens ligadas; as outras não são escaneadas.</param>
    public AppSession(params AppSource[] sources)
    {
        Directory.CreateDirectory(DataDir);
        _sources = sources;
        Library = new LibraryRepository(Path.Combine(DataDir, "library.db"));
    }

    /// <summary>Na pasta temporária, pelo nome inteiro: a variável TEMP pode trazer o curto (RUNNER~1), e o Windows informa os processos pelo inteiro.</summary>
    public string DataDir { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp", "LauncherAPP-ui-" + Guid.NewGuid().ToString("N"));

    public LibraryRepository Library { get; }

    /// <summary>Tema com que o app abre pela primeira vez; null deixa o padrão.</summary>
    public string? Theme { get; init; }

    /// <summary>Tela principal com que o app abre pela primeira vez; null deixa a Prateleira.</summary>
    public string? Layout { get; init; }

    /// <summary>Outras preferências da primeira abertura, pelo nome no settings.json.</summary>
    public Dictionary<string, object> Settings { get; } = [];

    public Window Main { get; private set; } = null!;

    public int ProcessId => _app!.ProcessId;

    public void Seed(params string[] names) => Seed(AppKind.App, names);

    public void Seed(AppKind kind, params string[] names)
    {
        Library.Initialize();
        foreach (var name in names)
        {
            Library.AddManual(new AppEntry { Source = AppSource.Manual, SourceId = name, Name = name, Kind = kind, ExePath = $@"C:\Teste\{name}.exe" }, null, DateTimeOffset.Now);
        }
    }

    /// <summary>Abre outra cópia do app, como um atalho faz, e espera ela passar o pedido e fechar.</summary>
    public void RunSecondCopy(string arguments)
    {
        using var process = Process.Start(StartInfo(arguments))!;
        Assert.True(process.WaitForExit(Timeout), "a segunda cópia não fechou");
    }

    /// <summary>Abre o app sem esperar a janela, que pode ficar escondida.</summary>
    public void StartInBackground(string arguments)
    {
        WriteFirstSettings();
        _app = Application.Launch(StartInfo(arguments));
    }

    /// <summary>Se há uma janela do app na tela.</summary>
    public bool HasWindow() => _automation.GetDesktop().FindFirstChild(c => c.ByProcessId(_app!.ProcessId)) is not null;

    /// <summary>Depois de um diálogo da abertura, passa a olhar para a janela principal.</summary>
    public void WaitForMainWindow() => Until(
        () =>
        {
            Main = _app!.GetMainWindow(_automation, TimeSpan.FromSeconds(2))!;
            return Main.FindFirstDescendant("LibraryNav") is not null;
        },
        "a janela principal");

    private ProcessStartInfo StartInfo(string arguments = "")
    {
        var info = new ProcessStartInfo(AppExe(), arguments) { UseShellExecute = false };
        info.Environment[AppPaths.DataDirVariable] = DataDir;
        return info;
    }

    public void Start()
    {
        WriteFirstSettings();
        _app = Application.Launch(StartInfo());
        Main = _app.GetMainWindow(_automation, Timeout) ?? throw new InvalidOperationException("A janela não abriu. " + CrashLog());
    }

    /// <summary>
    /// Maximiza e confere. Um pedido que chega enquanto a janela ainda está aparecendo se perde: na tela da CI, menor que a
    /// janela, ela ficava centralizada com a barra lateral para fora, e os testes que leem as cores mediam o vazio.
    /// </summary>
    public void Maximize()
    {
        Until(
            () =>
            {
                if (IsMaximized())
                {
                    Thread.Sleep(300);
                    return IsMaximized(); // continuou assim
                }

                Main.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);
                return false;
            },
            "a janela maximizar");

        // Maximizada, a moldura passa só alguns pixels da tela.
        bool IsMaximized() => Main.Patterns.Window.Pattern.WindowVisualState.Value == WindowVisualState.Maximized && Main.BoundingRectangle.Left > -30;
    }

    /// <summary>Só na primeira abertura: depois vale o que o próprio app salvou.</summary>
    private void WriteFirstSettings()
    {
        var file = Path.Combine(DataDir, "settings.json");
        if (File.Exists(file))
        {
            return;
        }

        var settings = new Dictionary<string, object>
        {
            ["Language"] = "pt-BR",
            ["DownloadCovers"] = false,
            ["DownloadIcons"] = false,
            ["CheckUpdates"] = false,
            ["CloseToTray"] = false,
            ["Hotkey"] = "",
            ["DisabledSources"] = Enum.GetValues<AppSource>().Except(_sources).Select(s => s.ToString()),
        };
        if (Theme is not null || Layout is not null)
        {
            settings["Appearance"] = new { MainTheme = Theme ?? ThemeCatalog.Neutro, Layout = Layout ?? nameof(LibraryLayout.Prateleira) };
        }

        foreach (var (name, value) in Settings)
        {
            settings[name] = value;
        }

        File.WriteAllText(file, JsonSerializer.Serialize(settings));
    }

    /// <summary>Liga um controle de mentira: o app lê os botões deste arquivo quando a pasta de dados é a do teste.</summary>
    public void ConnectGamepad() => File.WriteAllText(GamepadFile, "None");

    /// <summary>Aperta e solta um botão do controle, pelo nome em GamepadButtons.</summary>
    public void Press(string button, int times = 1)
    {
        for (var i = 0; i < times; i++)
        {
            foreach (var state in new[] { button, "None" })
            {
                // O app pode estar lendo o arquivo bem nesta hora.
                Retry.WhileException(() => File.WriteAllText(GamepadFile, state), TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(5), throwOnTimeout: true);
                Thread.Sleep(130);
            }
        }
    }

    public const string NoCrash = "(sem crash.log)";

    private string GamepadFile => Path.Combine(DataDir, "gamepad.txt");

    /// <summary>Guarda uma imagem da tela em LAUNCHERAPP_SHOTS, para conferir o visual depois; sem a variável, não faz nada.</summary>
    public static void Shot(string name)
    {
        if (Environment.GetEnvironmentVariable("LAUNCHERAPP_SHOTS") is { Length: > 0 } folder)
        {
            Thread.Sleep(600); // animações
            Directory.CreateDirectory(folder);
            using var image = FlaUI.Core.Capturing.Capture.Screen();
            image.ToFile(Path.Combine(folder, name + ".png"));
        }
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

    /// <summary>Escreve o caminho no seletor de arquivos do Windows e clica em Abrir.</summary>
    public void PickFile(string path)
    {
        var picker = Wait(() => _automation.GetDesktop().FindFirstDescendant(c => c.ByClassName("#32770").And(c.ByProcessId(_app!.ProcessId))), "o seletor de arquivos");

        // 1148 é o campo do nome e 1 é o botão Abrir, filho direto da janela (os arquivos da lista também têm números).
        var edit = Wait(() => picker.FindFirstDescendant(c => c.ByAutomationId("1148").And(c.ByControlType(ControlType.Edit))), "o campo do nome");
        edit.AsTextBox().Text = path;
        Wait(() => picker.FindFirstChild("1"), "o botão Abrir").AsButton().Invoke();
    }

    /// <summary>Um controle de um diálogo do app, que é outra janela.</summary>
    public AutomationElement FindInDialogs(string automationId) => Wait(
        () => _automation.GetDesktop()
            .FindAllDescendants(c => c.ByAutomationId(automationId).And(c.ByProcessId(_app!.ProcessId)))
            .FirstOrDefault(e => e.IsEnabled),
        automationId);

    /// <summary>Um item de um menu aberto, que é uma janela à parte.</summary>
    public AutomationElement FindInPopups(string name) => Wait(
        () => _automation.GetDesktop().FindFirstDescendant(c => c.ByName(name).And(c.ByControlType(ControlType.MenuItem)).And(c.ByProcessId(_app!.ProcessId))),
        name);

    public void Until(Func<bool> condition, string what, TimeSpan? timeout = null)
    {
        if (!Retry.WhileFalse(condition, timeout ?? Timeout, TimeSpan.FromMilliseconds(200), ignoreException: true).Success)
        {
            throw new TimeoutException($"Esperando {what}. {Details()}");
        }
    }

    public void Dispose()
    {
        if (_app is { HasExited: false })
        {
            using var process = Process.GetProcessById(_app.ProcessId);
            process.Kill();
            process.WaitForExit(5000);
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
            ?? throw new TimeoutException($"Não apareceu: {what}. {Details()}");

    /// <summary>O que estava na tela quando o teste desistiu, para entender a falha pelo log da CI.</summary>
    private string Details()
    {
        try
        {
            var elements = _automation.GetDesktop().FindAllDescendants(c => c.ByProcessId(_app!.ProcessId)).Take(150)
                .Select(e => $"{e.Properties.ControlType.ValueOrDefault} id='{e.Properties.AutomationId.ValueOrDefault}' nome='{e.Properties.Name.ValueOrDefault}'");
            // De cima para baixo: uma janela de outro programa sobre a do app muda o que os testes leem da tela.
            var windows = _automation.GetDesktop().FindAllChildren()
                .Select(w => $"janela '{w.Properties.Name.ValueOrDefault}' ({w.Properties.ClassName.ValueOrDefault}) em {w.Properties.BoundingRectangle.ValueOrDefault}");
            return CrashLog() + Environment.NewLine + string.Join(Environment.NewLine, windows.Concat(elements));
        }
        catch (Exception ex)
        {
            return CrashLog() + " (sem a lista de elementos: " + ex.Message + ")";
        }
    }

    public string CrashLog()
    {
        var log = Path.Combine(DataDir, "crash.log");
        if (!File.Exists(log))
        {
            return NoCrash;
        }

        var text = File.ReadAllText(log);
        Console.WriteLine(text); // a comparação do teste corta o texto; o erro inteiro sai no log
        return text;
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
