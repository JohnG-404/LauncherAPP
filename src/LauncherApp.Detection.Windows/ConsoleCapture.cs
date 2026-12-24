using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace LauncherApp.Detection.Windows;

/// <summary>
/// Roda um programa e lê o que ele escreve no console de quem o chamou. Um programa de janela que só pega emprestado esse
/// console, como o Wallpaper Engine, não escreve na saída padrão: redirecioná-la devolve um texto vazio.
/// </summary>
public static class ConsoleCapture
{
    private const int MaxBytes = 32 * 1024;

    /// <summary>
    /// O que apareceu no console, com os comandos de tela no meio; null se o programa não abriu ou passou do tempo. Bloqueia
    /// até terminar. Nada do que foi aberto aqui continua aberto depois.
    /// </summary>
    public static string? Run(string exe, string arguments, TimeSpan timeout)
    {
        // Entre aspas o cmd não mexe em nada, menos em variáveis (%).
        if (!File.Exists(exe) || (exe + arguments).Contains('%') || exe.Contains('"'))
        {
            return null;
        }

        SafeFileHandle? output = null, consoleOutput = null, consoleInput = null, input = null;
        nint console = 0, attributes = 0, job = 0;
        try
        {
            if (!CreatePipe(out output, out consoleOutput, 0, 0) || !CreatePipe(out consoleInput, out input, 0, 0))
            {
                return null;
            }

            // Bem largo: um caminho comprido não pode ser quebrado em duas linhas.
            if (CreatePseudoConsole(new Coord { X = 2000, Y = 30 }, consoleInput, consoleOutput, 0, out console) != 0)
            {
                console = 0;
                return null;
            }

            // O console tem as cópias dele; sem fechar estas, a leitura nunca chegaria ao fim.
            consoleOutput.Dispose();
            consoleInput.Dispose();

            nint size = 0;
            InitializeProcThreadAttributeList(0, 1, 0, ref size);
            var list = Marshal.AllocHGlobal(size);
            if (!InitializeProcThreadAttributeList(list, 1, 0, ref size))
            {
                Marshal.FreeHGlobal(list);
                return null;
            }

            attributes = list;
            if (!UpdateProcThreadAttribute(attributes, 0, AttributePseudoConsole, console, nint.Size, 0, 0))
            {
                return null;
            }

            // Tudo o que sair daqui fica num grupo que o Windows encerra quando ele é fechado.
            job = CreateJobObject(0, 0);
            var limits = new JobLimits { Flags = JobKillOnClose };
            if (job == 0 || !SetInformationJobObject(job, JobExtendedLimits, ref limits, Marshal.SizeOf<JobLimits>()))
            {
                return null;
            }

            var reading = ReadAsync(output);
            output = null; // agora é da leitura

            // O dono do console é o cmd: é no console de quem o chamou que o programa escreve.
            var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            var command = new StringBuilder($"\"{cmd}\" /d /s /c \"start \"\" /b /wait \"{exe}\" {arguments}\"");
            var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Flags = UseStdHandles, Attributes = attributes };
            if (!CreateProcess(cmd, command, 0, 0, false, ExtendedStartupInfo | CreateSuspended, 0, Path.GetDirectoryName(exe), ref startup, out var created))
            {
                return null;
            }

            using var process = new SafeProcessHandle(created.Process, ownsHandle: true);
            using var thread = new SafeProcessHandle(created.Thread, ownsHandle: true);
            var ended = false;
            if (AssignProcessToJobObject(job, process))
            {
                ResumeThread(thread);
                ended = WaitForSingleObject(process, (uint)timeout.TotalMilliseconds) == 0;
            }
            else
            {
                TerminateProcess(process, 1);
            }

            CloseHandle(job);
            job = 0;
            ClosePseudoConsole(console); // solta o que falta ler e termina a leitura
            console = 0;
            return ended && reading.Wait(TimeSpan.FromSeconds(2)) ? reading.Result : null;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or AggregateException or EntryPointNotFoundException)
        {
            return null;
        }
        finally
        {
            if (job != 0)
            {
                CloseHandle(job);
            }

            if (console != 0)
            {
                output?.Dispose(); // ninguém está lendo: sem isto, fechar o console podia esperar para sempre
                ClosePseudoConsole(console);
            }

            if (attributes != 0)
            {
                DeleteProcThreadAttributeList(attributes);
                Marshal.FreeHGlobal(attributes);
            }

            output?.Dispose();
            consoleOutput?.Dispose();
            consoleInput?.Dispose();
            input?.Dispose();
        }
    }

    /// <summary>Lê até o fim, mesmo depois de guardar o bastante: o console só fecha quando alguém esvazia a saída dele.</summary>
    private static Task<string> ReadAsync(SafeFileHandle output) => Task.Run(() =>
    {
        using var stream = new FileStream(output, FileAccess.Read, 1);
        using var kept = new MemoryStream();
        var buffer = new byte[4096];
        try
        {
            int read;
            while ((read = stream.Read(buffer)) > 0)
            {
                kept.Write(buffer, 0, (int)Math.Min(read, MaxBytes - kept.Length));
            }
        }
        catch (IOException)
        {
            // o console fechou
        }

        return Encoding.UTF8.GetString(kept.ToArray());
    });

    private const nint AttributePseudoConsole = 0x20016;
    private const int UseStdHandles = 0x100; // com tudo vazio, a saída vai para o console novo e não para a deste processo
    private const uint CreateSuspended = 0x4;
    private const uint ExtendedStartupInfo = 0x80000;
    private const int JobExtendedLimits = 9;
    private const uint JobKillOnClose = 0x2000;

    [StructLayout(LayoutKind.Sequential)]
    private struct Coord
    {
        public short X;
        public short Y;
    }

    /// <summary>STARTUPINFOEX.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, ReservedSize;
        public nint ReservedBytes, Input, Output, Error;
        public nint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        public nint Process, Thread;
        public int ProcessId, ThreadId;
    }

    /// <summary>JOBOBJECT_EXTENDED_LIMIT_INFORMATION.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct JobLimits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public nuint MinWorkingSet, MaxWorkingSet;
        public uint ActiveProcesses;
        public nuint Affinity;
        public uint Priority, Scheduling;
        public ulong ReadCount, WriteCount, OtherCount, ReadBytes, WriteBytes, OtherBytes;
        public nuint ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, nint security, int size);

    [DllImport("kernel32.dll")]
    private static extern int CreatePseudoConsole(Coord size, SafeFileHandle input, SafeFileHandle output, uint flags, out nint console);

    [DllImport("kernel32.dll")]
    private static extern void ClosePseudoConsole(nint console);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(nint list, int count, int flags, ref nint size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(nint list, uint flags, nint attribute, nint value, nint size, nint previous, nint returned);

    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(nint list);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcess(
        string program, StringBuilder command, nint processSecurity, nint threadSecurity, bool inherit, uint flags, nint environment, string? folder, ref StartupInfo startup, out ProcessInfo created);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateJobObject(nint security, nint name);

    [DllImport("kernel32.dll")]
    private static extern bool SetInformationJobObject(nint job, int kind, ref JobLimits limits, int size);

    [DllImport("kernel32.dll")]
    private static extern bool AssignProcessToJobObject(nint job, SafeProcessHandle process);

    [DllImport("kernel32.dll")]
    private static extern uint ResumeThread(SafeProcessHandle thread);

    [DllImport("kernel32.dll")]
    private static extern uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);

    [DllImport("kernel32.dll")]
    private static extern bool TerminateProcess(SafeProcessHandle process, uint code);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(nint handle);
}
