using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace LauncherApp.Detection.Windows;

/// <summary>
/// Caminho do executável de cada processo aberto. Usa o acesso mínimo do Windows
/// (PROCESS_QUERY_LIMITED_INFORMATION), que funciona até para jogos de 32 bits e muitos elevados.
/// </summary>
public static class ProcessPaths
{
    private const uint QueryLimitedInformation = 0x1000;

    /// <summary>
    /// Processos cujo executável está dentro de <paramref name="folder"/>. O Windows informa o caminho real do processo;
    /// a pasta de um jogo do Xbox pode ser um atalho de sistema para C:\XboxGames, então o destino também conta.
    /// </summary>
    public static IReadOnlyList<Process> Inside(string folder)
    {
        var prefixes = FoldersOf(folder).Select(Prefix).ToList();
        var found = new List<Process>();
        foreach (var process in Process.GetProcesses())
        {
            var path = PathOf(process.Id);
            if (path is not null && prefixes.Any(p => path.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
            {
                found.Add(process);
            }
            else
            {
                process.Dispose();
            }
        }

        return found;
    }

    /// <summary>A pasta e, se ela é um atalho de sistema, o destino dela.</summary>
    public static IReadOnlyList<string> FoldersOf(string folder) => RealPath(folder) is { } real ? [folder, real] : [folder];

    /// <summary>O caminho do executável de cada programa aberto que o Windows deixa ver.</summary>
    public static IReadOnlyList<string> All()
    {
        var paths = new List<string>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (PathOf(process.Id) is { } path)
                {
                    paths.Add(path);
                }
            }
        }

        return paths;
    }

    private static string Prefix(string folder) => folder.Replace('/', '\\').TrimEnd('\\') + "\\";

    private static string? RealPath(string folder)
    {
        try
        {
            return Directory.ResolveLinkTarget(folder, returnFinalTarget: true)?.FullName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null; // sem acesso ou pasta que sumiu: fica só o caminho informado
        }
    }

    /// <summary>Quando o mais antigo destes processos começou; null se nenhum informa.</summary>
    public static DateTimeOffset? OldestStart(IEnumerable<Process> processes) => processes.Select(StartOf).Min();

    private static DateTimeOffset? StartOf(Process process)
    {
        try
        {
            return process.StartTime;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null; // já fechou, ou é protegido
        }
    }

    public static string? PathOf(int processId)
    {
        var handle = OpenProcess(QueryLimitedInformation, false, processId);
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        try
        {
            var buffer = new StringBuilder(1024);
            var size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString(0, size) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

#pragma warning disable SYSLIB1054 // DllImport simples, sem código unsafe no projeto
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);
#pragma warning restore SYSLIB1054
}
