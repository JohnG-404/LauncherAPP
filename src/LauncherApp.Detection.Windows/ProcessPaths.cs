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

    /// <summary>Processos cujo executável está dentro de <paramref name="folder"/>.</summary>
    public static IReadOnlyList<Process> Inside(string folder)
    {
        var prefix = folder.Replace('/', '\\').TrimEnd('\\') + "\\";
        var found = new List<Process>();
        foreach (var process in Process.GetProcesses())
        {
            var path = PathOf(process.Id);
            if (path is not null && path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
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
