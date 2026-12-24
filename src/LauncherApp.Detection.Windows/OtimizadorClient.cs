using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using LauncherApp.Core.Actions;
using Microsoft.Win32.SafeHandles;

namespace LauncherApp.Detection.Windows;

/// <summary>
/// Pede ao Otimizador aberto que prepare e abra um jogo, pelo canal local dele. Ele roda como administrador e este app não: o
/// canal é o que evita um aviso do Windows a cada jogo.
/// </summary>
/// <param name="pipe">Nome do canal, sem o \\.\pipe\.</param>
/// <param name="serverExe">O executável que precisa estar do outro lado para o pedido ser enviado.</param>
public sealed class OtimizadorClient(string pipe, string serverExe)
{
    /// <summary>Quanto esperar para o Otimizador aceitar o pedido. Ele responde em até 2 segundos.</summary>
    public TimeSpan ReceiveTimeout { get; init; } = TimeSpan.FromSeconds(6);

    /// <summary>Quanto esperar pela resposta final. Ele desiste em 60 segundos e avisa.</summary>
    public TimeSpan FinishTimeout { get; init; } = TimeSpan.FromSeconds(70);

    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(250);

    /// <summary>O canal desta sessão do Windows.</summary>
    public static string SessionPipe { get; } = OtimizadorProtocol.PipeName(Process.GetCurrentProcess().SessionId);

    /// <summary>A pasta do Otimizador que esta conta lê e só administradores alteram; null se o Windows não diz qual é a conta.</summary>
    public static string? ProtectedFolder()
    {
        using var me = WindowsIdentity.GetCurrent();
        return me.User is { } sid ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), $"Otimizador-dados-{sid.Value}") : null;
    }

    /// <summary>Qualquer programa pode criar uma pasta com esse nome antes do Otimizador: só vale o que é de administrador.</summary>
    public static bool IsProtected(FileInfo file) =>
        file.Directory is { } folder
        && IsAdministrators(folder.GetAccessControl(AccessControlSections.Owner)) && IsAdministrators(file.GetAccessControl(AccessControlSections.Owner));

    /// <summary>Se há alguém no canal, sem conectar.</summary>
    public bool IsListening()
    {
        const int noWait = 1;
        const int fileNotFound = 2;
        return WaitNamedPipe(@"\\.\pipe\" + pipe, noWait) || Marshal.GetLastPInvokeError() != fileNotFound;
    }

    /// <param name="waitForServer">Quanto esperar pelo canal: zero com o Otimizador já aberto, mais quando ele acabou de ser iniciado.</param>
    public async Task<OtimizadorResult> OpenAsync(Guid request, string id, TimeSpan waitForServer = default)
    {
        var asked = Stopwatch.StartNew();
        while (!IsListening())
        {
            if (asked.Elapsed >= waitForServer)
            {
                return new OtimizadorResult(OtimizadorOutcome.NotRunning);
            }

            await Task.Delay(LookEvery).ConfigureAwait(false);
        }

        // Identificação: do outro lado dá para saber quem pede, mas não agir em nome desta conta.
        await using var stream = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        var received = false;
        try
        {
            await stream.ConnectAsync(ConnectTimeout, CancellationToken.None).ConfigureAwait(false);
            if (!IsServerTrusted(stream.SafePipeHandle))
            {
                return new OtimizadorResult(OtimizadorOutcome.Untrusted);
            }

            using var receiving = new CancellationTokenSource(ReceiveTimeout);
            await stream.WriteAsync(OtimizadorProtocol.Request(request, id), receiving.Token).ConfigureAwait(false);
            var lines = new LineReader(stream);
            if (OtimizadorProtocol.Parse(await lines.NextAsync(receiving.Token).ConfigureAwait(false), request, out received) is { } refused)
            {
                return refused;
            }

            if (received)
            {
                using var finishing = new CancellationTokenSource(FinishTimeout);
                if (OtimizadorProtocol.Parse(await lines.NextAsync(finishing.Token).ConfigureAwait(false), request, out _) is { } result)
                {
                    return result;
                }
            }
        }
        catch (UnauthorizedAccessException)
        {
            return new OtimizadorResult(OtimizadorOutcome.Untrusted);
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or TimeoutException)
        {
            // o canal caiu ou ninguém respondeu a tempo
        }

        return new OtimizadorResult(received ? OtimizadorOutcome.Lost : OtimizadorOutcome.NoAnswer);
    }

    private bool IsServerTrusted(SafePipeHandle handle) =>
        GetNamedPipeServerProcessId(handle, out var id) && string.Equals(ProcessPaths.PathOf(id), serverExe, StringComparison.OrdinalIgnoreCase);

    private static bool IsAdministrators(FileSystemSecurity security) =>
        security.GetOwner(typeof(SecurityIdentifier)) is SecurityIdentifier owner
        && (owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || owner.IsWellKnown(WellKnownSidType.LocalSystemSid));

    /// <summary>Lê uma linha por vez. As duas respostas podem chegar juntas.</summary>
    private sealed class LineReader(Stream stream)
    {
        private readonly byte[] _buffer = new byte[OtimizadorProtocol.MaxLine];
        private int _length;

        /// <returns>A linha sem o \n; vazia se o canal fechou ou ela passou do tamanho.</returns>
        public async Task<byte[]> NextAsync(CancellationToken cancel)
        {
            while (true)
            {
                var end = Array.IndexOf(_buffer, (byte)'\n', 0, _length);
                if (end >= 0)
                {
                    var line = _buffer[..end];
                    _length -= end + 1;
                    Array.Copy(_buffer, end + 1, _buffer, 0, _length);
                    return line;
                }

                var read = _length == _buffer.Length ? 0 : await stream.ReadAsync(_buffer.AsMemory(_length), cancel).ConfigureAwait(false);
                if (read == 0)
                {
                    return [];
                }

                _length += read;
            }
        }
    }

#pragma warning disable SYSLIB1054 // DllImport simples, sem código unsafe no projeto
    [DllImport("kernel32.dll", EntryPoint = "WaitNamedPipeW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WaitNamedPipe(string name, int milliseconds);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out int processId);
#pragma warning restore SYSLIB1054
}
