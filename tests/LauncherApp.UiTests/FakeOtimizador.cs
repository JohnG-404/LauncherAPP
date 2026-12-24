using System.Diagnostics;
using System.Text.Json;
using LauncherApp.Core.Library;

namespace LauncherApp.UiTests;

/// <summary>Um Otimizador de mentira, na pasta de dados do teste: anota os pedidos do canal e responde o que o teste mandar.</summary>
internal sealed class FakeOtimizador : IDisposable
{
    private const string Source = """
        using System;
        using System.Diagnostics;
        using System.IO;
        using System.IO.Pipes;
        using System.Text;
        using System.Text.RegularExpressions;
        static class Program
        {
            static void Main(string[] args)
            {
                string dir = AppDomain.CurrentDomain.BaseDirectory;
                File.AppendAllText(Path.Combine(dir, "chamadas.txt"), "[" + string.Join(" ", args) + "]\r\n");
                UTF8Encoding utf8 = new UTF8Encoding(false);
                while (true)
                {
                    using (NamedPipeServerStream pipe = new NamedPipeServerStream("Otimizador.Launcher.v1." + Process.GetCurrentProcess().SessionId))
                    {
                        pipe.WaitForConnection();
                        try
                        {
                            string line = new StreamReader(pipe, utf8).ReadLine();
                            if (line == null) continue;
                            File.AppendAllText(Path.Combine(dir, "pedidos.txt"), line + "\r\n");
                            string request = Regex.Match(line, "\"pedido\":\"([^\"]+)\"").Groups[1].Value;
                            foreach (string answer in File.ReadAllLines(Path.Combine(dir, "resposta.txt")))
                            {
                                string[] parts = answer.Split(' ');
                                string code = parts.Length > 1 ? "\"" + parts[1] + "\"" : "null";
                                byte[] bytes = utf8.GetBytes("{\"contrato\":1,\"pedido\":\"" + request + "\",\"situacao\":\"" + parts[0] + "\",\"codigo\":" + code + ",\"mensagem\":\"x\"}\n");
                                pipe.Write(bytes, 0, bytes.Length);
                            }
                            pipe.WaitForPipeDrain();
                        }
                        catch (IOException) { }
                    }
                }
            }
        }
        """;

    private readonly string _dir;

    public FakeOtimizador(AppSession app)
    {
        _dir = Directory.CreateDirectory(Path.Combine(app.DataDir, "Otimizador")).FullName;
        Fakes.Compile(Source, Exe);
    }

    private string Exe => Path.Combine(_dir, "Otimizador.exe");

    /// <summary>As linhas que chegaram pelo canal.</summary>
    public string[] Requests => Lines("pedidos.txt");

    /// <summary>Com que argumentos foi aberto, a cada vez.</summary>
    public string[] Calls => Lines("chamadas.txt");

    /// <param name="answers">Uma por linha: a situação e, se houver, o código.</param>
    public void Answer(params string[] answers) => File.WriteAllLines(Path.Combine(_dir, "resposta.txt"), answers);

    /// <summary>Grava a lista de jogos como o de verdade: um arquivo novo no lugar do antigo.</summary>
    public void Know(bool on, params string[] exes)
    {
        var file = Path.Combine(_dir, "integracao.json");
        var games = exes.Select(e => new { id = OtimizadorGames.ManualId(e), nome = "Outro nome" });
        File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(new { contrato = 1, versao = "6.20.0", ligado = on, quando = DateTimeOffset.Now, jogos = games }));
        File.Move(file + ".tmp", file, overwrite: true);
    }

    public void Open() => Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = false })!.Dispose();

    public void Dispose()
    {
        foreach (var process in Process.GetProcessesByName("Otimizador"))
        {
            using (process)
            {
                if (process.MainModule?.FileName == Exe)
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
            }
        }
    }

    private string[] Lines(string name) => File.Exists(Path.Combine(_dir, name)) ? File.ReadAllLines(Path.Combine(_dir, name)) : [];
}
