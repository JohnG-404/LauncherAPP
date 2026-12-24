using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using LauncherApp.Core.Library;

namespace LauncherApp.Detection.Windows;

public enum CloseResult
{
    /// <summary>O pedido foi entregue; o programa pode demorar, ou perguntar se é para salvar.</summary>
    Asked,

    /// <summary>Não tem janela para receber o pedido.</summary>
    NoWindow,

    /// <summary>Roda como administrador ou é protegido.</summary>
    Denied,
}

/// <summary>Os programas abertos na sessão do usuário: a lista, o pedido para fechar e o encerramento à força.</summary>
public static class OpenPrograms
{
    private const uint Close = 0x0010; // WM_CLOSE
    private const uint Owner = 4;
    private const int ExtendedStyle = -20;
    private const int ToolWindow = 0x80;
    private const int Cloaked = 14;
    private const int AccessDenied = 5;

    /// <summary>A moldura em que o Windows põe os aplicativos da Microsoft Store; a janela do aplicativo fica dentro dela.</summary>
    private const string StoreFrame = "ApplicationFrameWindow";
    private const string StoreWindow = "Windows.UI.Core.CoreWindow";

    public static IReadOnlyList<OpenProgram> List()
    {
        var withWindow = Windows().Select(w => w.ProcessId).ToHashSet();
        using var current = Process.GetCurrentProcess();
        var session = current.SessionId;
        var programs = new List<OpenProgram>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    // Os serviços rodam em outra sessão e não são coisa do usuário fechar.
                    if (process.SessionId == session && ProcessPaths.PathOf(process.Id) is { } path)
                    {
                        // O menor dos dois: nem o que está no arquivo de paginação, nem o que é dividido com outros programas.
                        var memory = Math.Min(process.PrivateMemorySize64, process.WorkingSet64);
                        programs.Add(new OpenProgram(process.Id, path, ProcessPaths.OldestStart([process]), memory, withWindow.Contains(process.Id)));
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
                {
                    // fechou enquanto a lista era montada
                }
            }
        }

        return programs;
    }

    /// <summary>O mesmo que clicar no X de cada janela: o programa pode salvar ou perguntar antes.</summary>
    public static CloseResult AskToClose(IEnumerable<OpenProgram> programs)
    {
        var ids = programs.Select(p => p.Id).ToHashSet();
        var (asked, denied) = (false, false);
        foreach (var (window, _) in Windows().Where(w => ids.Contains(w.ProcessId)))
        {
            if (PostMessage(window, Close, 0, 0))
            {
                asked = true;
            }
            else
            {
                denied |= Marshal.GetLastPInvokeError() == AccessDenied;
            }
        }

        return asked ? CloseResult.Asked : denied ? CloseResult.Denied : CloseResult.NoWindow;
    }

    /// <summary>Encerra sem salvar nada.</summary>
    /// <returns>False se algum continuou aberto.</returns>
    public static bool Kill(IEnumerable<OpenProgram> programs)
    {
        var all = true;
        foreach (var program in programs)
        {
            try
            {
                using var process = Process.GetProcessById(program.Id);

                // O Windows reaproveita os números: confere que ainda é o mesmo programa.
                if (string.Equals(ProcessPaths.PathOf(program.Id), program.Path, StringComparison.OrdinalIgnoreCase))
                {
                    process.Kill();
                    all &= process.WaitForExit(3000);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                // já fechou, talvez junto com o anterior
            }
            catch (Win32Exception)
            {
                all = false;
            }
        }

        return all;
    }

    /// <summary>As janelas que têm um lugar na barra de tarefas, com o processo de cada uma.</summary>
    private static List<(nint Window, int ProcessId)> Windows()
    {
        var found = new List<(nint, int)>();
        EnumWindows(
            (window, _) =>
            {
                if (IsWindowVisible(window) && GetWindow(window, Owner) == 0 && GetWindowTextLength(window) > 0
                    && (GetWindowLong(window, ExtendedStyle) & ToolWindow) == 0 && ProcessOf(window) is { } id)
                {
                    found.Add((window, id));
                }

                return true;
            },
            0);
        return found;
    }

    private static int? ProcessOf(nint window)
    {
        var name = new StringBuilder(64);
        _ = GetClassName(window, name, name.Capacity);
        var type = name.ToString();
        if (type is StoreFrame or StoreWindow && DwmGetWindowAttribute(window, Cloaked, out var hidden, sizeof(int)) == 0 && hidden != 0)
        {
            return null; // aplicativo da Store suspenso: a janela existe, mas não aparece
        }

        if (type == StoreFrame)
        {
            window = FindWindowEx(window, 0, StoreWindow, null);
            if (window == 0)
            {
                return null;
            }
        }

        return GetWindowThreadProcessId(window, out var id) == 0 ? null : id;
    }

    private delegate bool WindowCallback(nint window, nint parameter);

#pragma warning disable SYSLIB1054 // DllImport simples, sem código unsafe no projeto
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumWindows(WindowCallback callback, nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint relation);

    [DllImport("user32.dll", EntryPoint = "GetWindowTextLengthW")]
    private static extern int GetWindowTextLength(nint window);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder name, int size);

    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowEx(nint parent, nint after, string type, string? title);

    [DllImport("user32.dll")]
    private static extern int GetWindowThreadProcessId(nint window, out int processId);

    [DllImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
#pragma warning restore SYSLIB1054
}
