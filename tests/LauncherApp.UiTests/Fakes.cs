using System.Diagnostics;
using LauncherApp.Core.Models;

namespace LauncherApp.UiTests;

/// <summary>Programas de mentira para as telas que olham o computador.</summary>
internal static class Fakes
{
    /// <summary>Um programa que está na biblioteca e dá para abrir de verdade, com janela ou sem.</summary>
    public static string AddProgram(AppSession app, string name, AppKind kind, bool window = false)
    {
        var folder = Directory.CreateDirectory(Path.Combine(app.DataDir, "Jogos", name)).FullName;
        var exe = Path.Combine(folder, name + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, window ? @"WindowsPowerShell\v1.0\powershell.exe" : "PING.EXE"), exe);
        app.Library.Initialize();
        app.Library.AddManual(new AppEntry { Source = AppSource.Manual, SourceId = name, Name = name, Kind = kind, ExePath = exe, InstallPath = folder }, null, DateTimeOffset.Now);
        return exe;
    }

    /// <summary>Compila um programa de janela com o compilador que já vem no Windows (C# 5).</summary>
    public static void Compile(string source, string exe)
    {
        var file = exe + ".cs";
        File.WriteAllText(file, source);
        var csc = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Microsoft.NET\Framework64\v4.0.30319\csc.exe");
        using var compiler = Process.Start(new ProcessStartInfo(csc, $"/nologo /target:winexe \"/out:{exe}\" \"{file}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        var output = compiler.StandardOutput.ReadToEnd();
        compiler.WaitForExit();
        Assert.True(compiler.ExitCode == 0, output);
    }

    public static Process Open(string exe) =>
        Process.Start(new ProcessStartInfo(exe, "-n 300 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;

    public static Process OpenWindow(string exe) => Process.Start(new ProcessStartInfo(exe)
    {
        ArgumentList = { "-NoProfile", "-Command", "Add-Type -AssemblyName System.Windows.Forms; [Windows.Forms.Application]::Run((New-Object Windows.Forms.Form -Property @{Text='Beta'; WindowState='Minimized'}))" },
        UseShellExecute = false,
        CreateNoWindow = true,
    })!;

    /// <summary>Um WinGet que mostra a lista guardada, anota em pedidos.txt o que foi pedido e falha num dos programas.</summary>
    public static void AddWinGet(AppSession app)
    {
        File.WriteAllText(Path.Combine(app.DataDir, "winget.cmd"), """
            @echo off
            if "%2"=="--id" (
              echo %3>>"%~dp0pedidos.txt"
              if "%3"=="Beta.Beta" (
                echo Installer failed with exit code: 1603
                exit 1
              )
              exit /b 0
            )
            type "%~dp0lista.txt"
            """.ReplaceLineEndings("\r\n"));
        File.WriteAllText(Path.Combine(app.DataDir, "lista.txt"), """
            Nome           ID                      Versão Disponível Origem
            ---------------------------------------------------------------
            Alfa 1.0 (x64) Alfa.Alfa               1.0    1.1        winget
            Beta           Beta.Beta               2.0    3.0        winget
            LauncherAPP    JohnG-404.LauncherAPP   1.0    9.9        winget
            3 atualizações disponíveis.

            Estes pacotes só podem ser atualizados por escolha:
            Nome           ID                      Versão Disponível Origem
            ---------------------------------------------------------------
            Gama           Gama.Gama               5.0    5.1        winget
            """.ReplaceLineEndings("\r\n"));
    }
}
