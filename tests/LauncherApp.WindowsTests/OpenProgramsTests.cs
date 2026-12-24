using System.Diagnostics;
using LauncherApp.Core.Library;
using LauncherApp.Core.Updates;
using LauncherApp.Detection.Windows;
using Xunit.Abstractions;

namespace LauncherApp.WindowsTests;

public class OpenProgramsTests(ITestOutputHelper output)
{
    [Fact]
    public void Asks_a_window_to_close_and_kills_what_has_none()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        using var window = PowerShell("Add-Type -AssemblyName System.Windows.Forms; [Windows.Forms.Application]::Run((New-Object Windows.Forms.Form -Property @{Text='Alfa'}))");
        using var hidden = PowerShell("Start-Sleep 300");
        try
        {
            var withWindow = Wait(() => Find(window) is { HasWindow: true } found ? found : null);
            Assert.NotNull(withWindow.Started);
            Assert.True(withWindow.MemoryBytes > 0);
            Assert.Equal(CloseResult.Asked, OpenPrograms.AskToClose([withWindow]));
            Assert.True(window.WaitForExit(20_000), "a janela não fechou");

            var background = Wait(() => Find(hidden));
            Assert.False(background.HasWindow);
            Assert.Equal(CloseResult.NoWindow, OpenPrograms.AskToClose([background]));
            Assert.True(OpenPrograms.Kill([background with { Path = @"C:\Outro\programa.exe" }]));
            Assert.False(hidden.HasExited); // o número é de outro programa: não encerra
            Assert.True(OpenPrograms.Kill([background]));
            Assert.True(hidden.WaitForExit(5000));
        }
        finally
        {
            foreach (var process in new[] { window, hidden }.Where(p => !p.HasExited))
            {
                process.Kill();
            }
        }
    }

    /// <summary>Com o WinGet de verdade, onde ele existe: a tabela dele tem de continuar legível.</summary>
    [Fact]
    public async Task Reads_what_the_installed_winget_answers()
    {
        if (!OperatingSystem.IsWindows() || WinGet.Find() is not { } winGet)
        {
            output.WriteLine("Sem WinGet neste computador.");
            return;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        foreach (var code in new[] { WinGetResult.NothingFound, WinGetResult.NothingToUpdate })
        {
            output.WriteLine((await winGet.RunAsync(["error", $"0x{code:X8}"], timeout.Token)).Output);
        }

        var result = await winGet.RunAsync(WinGetUpdates.ListArguments, timeout.Token);
        output.WriteLine($"Código 0x{result.ExitCode:X8}{Environment.NewLine}{result.Output}");
        var found = WinGetUpdates.Parse(result.Output);
        output.WriteLine(string.Join(Environment.NewLine, found));
        if (result.Succeeded)
        {
            Assert.NotEmpty(found);
        }
    }

    private static OpenProgram? Find(Process process) => OpenPrograms.List().SingleOrDefault(p => p.Id == process.Id);

    private static Process PowerShell(string command) =>
        Process.Start(new ProcessStartInfo("powershell.exe") { ArgumentList = { "-NoProfile", "-Command", command }, UseShellExecute = false, CreateNoWindow = true })!;

    private static OpenProgram Wait(Func<OpenProgram?> find)
    {
        for (var i = 0; i < 300; i++ /* o PowerShell pode demorar a abrir numa máquina ocupada */)
        {
            if (find() is { } found)
            {
                return found;
            }

            Thread.Sleep(200);
        }

        throw new TimeoutException("O programa não apareceu na lista.");
    }
}
