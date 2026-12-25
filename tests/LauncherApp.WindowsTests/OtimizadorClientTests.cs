using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using LauncherApp.Core.Actions;
using LauncherApp.Detection.Windows;

namespace LauncherApp.WindowsTests;

/// <summary>O pedido ao Otimizador por um canal de verdade, com este processo no lugar dele.</summary>
public class OtimizadorClientTests
{
    private static readonly string Me = Environment.ProcessPath!;
    private readonly string _pipe = "LauncherAPP-teste-" + Guid.NewGuid().ToString("N");
    private readonly Guid _request = Guid.NewGuid();

    [Fact]
    public async Task Opens_with_the_two_answers_even_when_they_come_together()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var sent = Serve(Answer("recebido") + Answer("aberto", "ajustes-incompletos"));

        Assert.Equal(new OtimizadorResult(OtimizadorOutcome.Opened, OtimizadorCodes.SettingsIncomplete), await Client().OpenAsync(_request, "steam.730"));
        Assert.Equal($$"""{"contrato":1,"pedido":"{{_request}}","id":"steam.730"}""", await sent);
    }

    [Fact]
    public async Task Tells_a_refusal_from_an_answer_that_never_came()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        _ = Serve(Answer("recusado", "ocupado"));
        Assert.Equal(new OtimizadorResult(OtimizadorOutcome.Refused, OtimizadorCodes.Busy), await Client().OpenAsync(_request, "steam.730"));

        _ = Serve("");
        Assert.Equal(OtimizadorOutcome.NoAnswer, (await Client().OpenAsync(_request, "steam.730")).Outcome);

        // Aceitou e caiu, ou aceitou e ficou calado: o jogo ainda pode abrir.
        _ = Serve(Answer("recebido"));
        Assert.Equal(OtimizadorOutcome.Lost, (await Client().OpenAsync(_request, "steam.730")).Outcome);
        _ = Serve(Answer("recebido"), stay: TimeSpan.FromSeconds(5));
        Assert.Equal(OtimizadorOutcome.Lost, (await Client(finishSeconds: 2).OpenAsync(_request, "steam.730")).Outcome);
        await Gone();
        _ = Serve("", stay: TimeSpan.FromSeconds(5));
        Assert.Equal(OtimizadorOutcome.NoAnswer, (await Client(receiveSeconds: 2).OpenAsync(_request, "steam.730")).Outcome);
    }

    [Fact]
    public async Task Sends_nothing_to_another_program()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var sent = Serve(Answer("recebido") + Answer("aberto"));

        Assert.Equal(OtimizadorOutcome.Untrusted, (await Client(@"C:\Program Files\Otimizador\Otimizador.exe").OpenAsync(_request, "steam.730")).Outcome);
        Assert.Null(await sent);
    }

    [Fact]
    public async Task Waits_for_the_server_only_when_asked()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        Assert.False(Client().IsListening());
        Assert.Equal(OtimizadorOutcome.NotRunning, (await Client().OpenAsync(_request, "steam.730")).Outcome);

        var asking = Client().OpenAsync(_request, "steam.730", TimeSpan.FromSeconds(20));
        await Task.Delay(700);
        Assert.False(asking.IsCompleted);
        _ = Serve(Answer("recebido") + Answer("aberto"));
        Assert.Equal(OtimizadorOutcome.Opened, (await asking).Outcome);
    }

    [Fact]
    public void Trusts_only_what_an_administrator_owns()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var system = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        Assert.StartsWith(system, OtimizadorClient.ProtectedFolder());

        var folder = Directory.CreateTempSubdirectory("LauncherAPP-teste-");
        try
        {
            var file = new FileInfo(Path.Combine(folder.FullName, "integracao.json"));
            File.WriteAllText(file.FullName, "{}");
            using var me = WindowsIdentity.GetCurrent();
            var (mine, admins) = (me.User!, new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
            if (!new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator))
            {
                Assert.False(OtimizadorClient.IsProtected(file)); // sem administrador, o que se cria é desta conta
                return;
            }

            Own(admins, admins);
            Assert.True(OtimizadorClient.IsProtected(file));
            Own(mine, admins);
            Assert.False(OtimizadorClient.IsProtected(file));
            Own(admins, mine);
            Assert.False(OtimizadorClient.IsProtected(file));

            void Own(SecurityIdentifier folderOwner, SecurityIdentifier fileOwner)
            {
                var folderSecurity = new DirectorySecurity();
                folderSecurity.SetOwner(folderOwner);
                folder.SetAccessControl(folderSecurity);
                var fileSecurity = new FileSecurity();
                fileSecurity.SetOwner(fileOwner);
                file.SetAccessControl(fileSecurity);
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    /// <summary>Espera pouco só onde o teste é o silêncio: quem responde é este mesmo processo, que divide a máquina com os outros testes.</summary>
    private OtimizadorClient Client(string? server = null, int receiveSeconds = 30, int finishSeconds = 30) =>
        new(_pipe, server ?? Me) { ReceiveTimeout = TimeSpan.FromSeconds(receiveSeconds), FinishTimeout = TimeSpan.FromSeconds(finishSeconds) };

    private string Answer(string status, string? code = null) =>
        $$"""{"contrato":1,"pedido":"{{_request}}","situacao":"{{status}}","codigo":{{(code is null ? "null" : $"\"{code}\"")}},"mensagem":"…","quando":"2026-12-24T19:00:00-03:00"}""" + "\n";

    private async Task Gone()
    {
        while (Client().IsListening())
        {
            await Task.Delay(100);
        }
    }

    /// <summary>Atende um pedido, com a mesma permissão restrita do canal de verdade: ler e escrever, sem criar outra ponta.</summary>
    /// <returns>A linha recebida; null se o outro lado saiu sem enviar.</returns>
    private Task<string?> Serve(string answer, TimeSpan stay = default)
    {
        using var me = WindowsIdentity.GetCurrent();
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        security.AddAccessRule(new PipeAccessRule(me.User!, PipeAccessRights.ReadWrite, AccessControlType.Allow));
        var server = NamedPipeServerStreamAcl.Create(_pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, security);
        return Task.Run(async () =>
        {
            await using (server)
            {
                await server.WaitForConnectionAsync();
                using var reader = new StreamReader(server, new UTF8Encoding(false), leaveOpen: true);
                var line = await reader.ReadLineAsync();
                if (line is not null)
                {
                    await server.WriteAsync(Encoding.UTF8.GetBytes(answer));
                    await Task.Delay(stay);
                    try
                    {
                        server.WaitForPipeDrain();
                    }
                    catch (IOException)
                    {
                        // o cliente já leu tudo e saiu
                    }
                }

                return line;
            }
        });
    }
}
