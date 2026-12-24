using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace LauncherApp.Detection.Windows;

/// <summary>Como um comando do WinGet terminou e tudo o que ele escreveu.</summary>
public sealed record WinGetResult(int ExitCode, string Output)
{
    /// <summary>Nenhum programa instalado responde à busca (APPINSTALLER_CLI_ERROR_NO_APPLICATIONS_FOUND).</summary>
    public const int NothingFound = unchecked((int)0x8A150014);

    /// <summary>Não há versão nova para instalar (APPINSTALLER_CLI_ERROR_UPDATE_NOT_APPLICABLE).</summary>
    public const int NothingToUpdate = unchecked((int)0x8A15002B);

    public bool Succeeded => ExitCode == 0;

    /// <summary>Não é um erro: só não havia nada para atualizar.</summary>
    public bool IsEmpty => ExitCode is NothingFound or NothingToUpdate;
}

/// <summary>Roda o WinGet, o instalador de programas do próprio Windows, sem janela.</summary>
public sealed class WinGet(string program)
{
    /// <summary>
    /// O atalho que o Windows cria para cada usuário. Pelo caminho inteiro, um winget.exe deixado em outra pasta do PATH não é
    /// usado no lugar dele. Null quando o WinGet não está instalado.
    /// </summary>
    public static WinGet? Find()
    {
        var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "winget.exe");
        return File.Exists(alias) ? new WinGet(alias) : null;
    }

    /// <exception cref="Win32Exception">O programa não pôde ser aberto.</exception>
    /// <exception cref="OperationCanceledException">Cancelado: o WinGet foi fechado.</exception>
    public async Task<WinGetResult> RunAsync(IEnumerable<string> arguments, CancellationToken cancel = default)
    {
        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(cancel);
            var errors = process.StandardError.ReadToEndAsync(cancel);
            await process.WaitForExitAsync(cancel);
            return new WinGetResult(process.ExitCode, await output + await errors);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
            {
                // já terminou
            }

            throw;
        }
    }
}
