using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using LauncherApp.Core.Actions;
using LauncherApp.Core.Text;
using LauncherApp.Core.Updates;
using Microsoft.Win32;

namespace LauncherApp.App.Services;

/// <summary>Ícone na bandeja: clique mostra a janela; o menu tem os recentes e "Sair".</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly System.Windows.Forms.NotifyIcon _icon;
    private readonly Action _show;
    private readonly Action _exit;

    public TrayIcon(Action show, Action exit)
    {
        _show = show;
        _exit = exit;
        _icon = new System.Windows.Forms.NotifyIcon
        {
            Text = "LauncherAPP",
            Icon = LoadTrayIcon(),
            Visible = true,
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Left)
            {
                _show();
            }
        };
        _icon.ContextMenuStrip = new System.Windows.Forms.ContextMenuStrip();
        _icon.ContextMenuStrip.Opening += (_, _) => BuildMenu();
        BuildMenu();
    }

    /// <summary>O logo no tamanho de ícone pequeno do sistema (com a escala do monitor), para não ficar borrado na bandeja.</summary>
    private static System.Drawing.Icon LoadTrayIcon()
    {
        try
        {
            var res = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/LauncherAPP.ico"));
            if (res is not null)
            {
                using var stream = res.Stream;
                return new System.Drawing.Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize);
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException)
        {
        }

        return Environment.ProcessPath is { } exe
            ? System.Drawing.Icon.ExtractAssociatedIcon(exe) ?? System.Drawing.SystemIcons.Application
            : System.Drawing.SystemIcons.Application;
    }

    public void Notify(string text) => _icon.ShowBalloonTip(3000, "LauncherAPP", text, System.Windows.Forms.ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }

    private void BuildMenu()
    {
        var menu = _icon.ContextMenuStrip!;
        menu.Items.Clear();
        menu.Items.Add(LocalizationService.Get("Tray_Show"), null, (_, _) => _show());

        var recent = LibraryStore.Instance.Recent(5);
        if (recent.Count > 0)
        {
            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
            foreach (var item in recent)
            {
                var current = item;
                menu.Items.Add(current.Name, null, (_, _) => ActionRunner.Open(current));
            }
        }

        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(LocalizationService.Get("Tray_Exit"), null, (_, _) => _exit());
    }
}

/// <summary>Atalho de teclado global (funciona com o app em segundo plano), registrado no Windows.</summary>
public sealed class GlobalHotkey : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const int Id = 0x4C41; // "LA"
    private const uint ModAlt = 0x1, ModCtrl = 0x2, ModShift = 0x4, ModWin = 0x8, ModNoRepeat = 0x4000;

    private readonly HwndSource _source;
    private readonly Action _pressed;
    private bool _registered;

    public GlobalHotkey(Window window, Action pressed)
    {
        _pressed = pressed;
        _source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle());
        _source.AddHook(Hook);
    }

    /// <summary>Troca o atalho. Devolve false se o texto é inválido ou outro programa já usa a combinação.</summary>
    public bool Set(string? text)
    {
        Clear();
        if (HotkeyText.Parse(text) is not { } hotkey)
        {
            return string.IsNullOrWhiteSpace(text); // vazio = desligado, não é erro
        }

        var key = KeyFrom(hotkey.Key);
        if (key == Key.None)
        {
            return false;
        }

        var mods = ModNoRepeat | (hotkey.Ctrl ? ModCtrl : 0) | (hotkey.Alt ? ModAlt : 0) | (hotkey.Shift ? ModShift : 0) | (hotkey.Win ? ModWin : 0);
        _registered = RegisterHotKey(_source.Handle, Id, mods, (uint)KeyInterop.VirtualKeyFromKey(key));
        return _registered;
    }

    public void Dispose()
    {
        Clear();
        _source.RemoveHook(Hook);
    }

    private static Key KeyFrom(string name)
    {
        if (name.Length == 1 && char.IsDigit(name[0]))
        {
            return Key.D0 + (name[0] - '0');
        }

        return Enum.TryParse<Key>(name, ignoreCase: true, out var key) ? key : Key.None;
    }

    private void Clear()
    {
        if (_registered)
        {
            UnregisterHotKey(_source.Handle, Id);
            _registered = false;
        }
    }

    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == Id)
        {
            _pressed();
            handled = true;
        }

        return IntPtr.Zero;
    }

#pragma warning disable SYSLIB1054
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr hwnd, int id);
#pragma warning restore SYSLIB1054
}

/// <summary>"Iniciar com o Windows": uma entrada em HKCU\...\Run que abre o app direto na bandeja.</summary>
public static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "LauncherAPP";
    public const string TrayArgument = "--tray";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(Name) is string;
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled && Environment.ProcessPath is { } exe)
        {
            key.SetValue(Name, $"\"{exe}\" {TrayArgument}");
        }
        else
        {
            key.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}

/// <summary>Uma instância só: abrir de novo (ou pelo atalho da área de trabalho) traz a janela que já está aberta.</summary>
public sealed class SingleInstance : IDisposable
{
    // O desinstalador (installer/LauncherAPP.iss) procura este nome para saber se o app está aberto.
    private const string MutexName = @"Local\LauncherAPP.Instance";
    private const string EventName = @"Local\LauncherAPP.Show";
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _showEvent;
    private RegisteredWaitHandle? _wait;

    private SingleInstance(Mutex mutex, EventWaitHandle showEvent)
    {
        _mutex = mutex;
        _showEvent = showEvent;
    }

    /// <summary>Pedidos de atalhos para a cópia que já está aberta.</summary>
    public static OpenRequests Requests { get; } = new(Core.AppPaths.DataDir);

    /// <summary>Null quando já existe outra instância: ela foi avisada para aparecer ou para abrir <paramref name="openKey"/>.</summary>
    public static SingleInstance? TryStart(string? openKey = null)
    {
        // Com outra pasta de dados (testes de tela) é outra biblioteca: não conta como o app já aberto.
        var suffix = Core.AppPaths.IsCustom ? ".Custom" : "";
        var mutex = new Mutex(true, MutexName + suffix, out var first);
        var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, EventName + suffix);
        if (!first)
        {
            if (openKey is not null)
            {
                Requests.Add(openKey, DateTimeOffset.Now);
            }

            // O clique foi nesta cópia: sem ceder a vez, a janela da outra e o jogo abririam atrás das demais.
            AllowSetForegroundWindow(AnyProcess);
            showEvent.Set();
            showEvent.Dispose();
            mutex.Dispose();
            return null;
        }

        return new SingleInstance(mutex, showEvent);
    }

    /// <summary>Chamado (na thread da interface) quando outra cópia do app pede para mostrar a janela.</summary>
    public void OnShowRequested(Action show) =>
        _wait = ThreadPool.RegisterWaitForSingleObject(_showEvent, (_, _) => Application.Current.Dispatcher.BeginInvoke(show), null, Timeout.Infinite, executeOnlyOnce: false);

    public void Dispose()
    {
        _wait?.Unregister(null);
        _showEvent.Dispose();
        _mutex.Dispose();
    }

    private const uint AnyProcess = uint.MaxValue;

#pragma warning disable SYSLIB1054
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);
#pragma warning restore SYSLIB1054
}

/// <summary>Resultado da consulta: uma versão nova, nenhuma (Update null) ou não deu para saber (Failed).</summary>
public sealed record UpdateCheckResult(UpdateInfo? Update, bool Failed = false);

/// <summary>Atualização automática: confere a última release no GitHub, baixa o instalador e roda em modo silencioso.</summary>
public static class Updater
{
    /// <summary>O cliente espera minutos por causa do download; a consulta não precisa de tanto.</summary>
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(20);

    private static readonly HttpClient Http = CreateClient();

    public static Version Current => typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0);

    public static async Task<UpdateCheckResult> CheckAsync()
    {
        try
        {
            using var timeout = new CancellationTokenSource(CheckTimeout);
            var json = await Http.GetStringAsync(UpdateCheck.LatestReleaseApi, timeout.Token);
            return new UpdateCheckResult(UpdateCheck.Parse(json, Current, BaseId()));
        }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return new UpdateCheckResult(null); // nenhuma release publicada
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return new UpdateCheckResult(null, Failed: true); // sem internet, GitHub fora do ar ou limite de consultas
        }
    }

    /// <summary>Sem receber nada por este tempo, o download desiste em vez de ficar parado para sempre.</summary>
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(60);

    /// <summary>O .NET que veio com esta instalação. Null em versões anteriores à 1.7 e no app compilado à mão.</summary>
    private static string? BaseId()
    {
        try
        {
            var file = Path.Combine(AppContext.BaseDirectory, UpdateCheck.BaseIdFile);
            return File.Exists(file) ? File.ReadAllText(file) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // sem saber, baixa o instalador completo
        }
    }

    /// <summary>
    /// Baixa o instalador e o executa; o instalador fecha o app, atualiza e abre de novo. Se o pequeno não vier inteiro,
    /// tenta o completo.
    /// </summary>
    /// <param name="progress">Bytes baixados e o total (null se o servidor não informa).</param>
    public static async Task<bool> InstallAsync(UpdateInfo update, IProgress<(long Done, long? Total)>? progress = null) =>
        update.Small is { } small && await InstallAsync(small, update.Version, progress) || await InstallAsync(update.Full, update.Version, progress);

    private static async Task<bool> InstallAsync(UpdatePackage package, Version version, IProgress<(long Done, long? Total)>? progress)
    {
        try
        {
            // O instalador só roda se for exatamente o arquivo publicado na release (SHA-256 conferido).
            if (UpdateCheck.ParseHash(await Http.GetStringAsync(package.HashUrl)) is not { } expected)
            {
                return false;
            }

            var target = Path.Combine(Path.GetTempPath(), $"LauncherAPP-{version}-setup.exe");
            using (var response = await Http.GetAsync(package.Url, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                await using var file = File.Create(target);
                await DownloadAsync(await response.Content.ReadAsStreamAsync(), file, response.Content.Headers.ContentLength, progress);
            }

            bool matches;
            await using (var file = File.OpenRead(target))
            {
                matches = await UpdateCheck.MatchesHashAsync(file, expected);
            }

            if (!matches)
            {
                File.Delete(target);
                return false;
            }

            Process.Start(new ProcessStartInfo(target, "/SILENT /SUPPRESSMSGBOXES /NORESTART /RESTARTAPPLICATIONS") { UseShellExecute = true });
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static async Task DownloadAsync(Stream from, Stream to, long? total, IProgress<(long Done, long? Total)>? progress)
    {
        var buffer = new byte[128 * 1024];
        long done = 0, reported = 0;
        using var stall = new CancellationTokenSource();
        progress?.Report((0, total));
        while (true)
        {
            stall.CancelAfter(StallTimeout);
            var read = await from.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            await to.WriteAsync(buffer.AsMemory(0, read)).ConfigureAwait(false);
            done += read;
            if (done - reported >= 512 * 1024)
            {
                reported = done;
                progress?.Report((done, total));
            }
        }
    }

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LauncherAPP/" + Current.ToString(3));
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }
}
