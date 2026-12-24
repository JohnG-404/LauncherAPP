using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LauncherApp.Detection.Windows;

/// <summary>A linha de comando do Wallpaper Engine que está aberto: qual papel de parede está na tela, pausar e continuar.</summary>
public static class WallpaperEngine
{
    /// <summary>
    /// O executável aberto nesta sessão do Windows, ou null. O comando acha o programa por esta janela dele; sem ela (fechado,
    /// ainda abrindo ou em outra área de trabalho), o comando abriria um segundo Wallpaper Engine.
    /// </summary>
    public static string? FindOpen(string installDir)
    {
        if (FindWindow("WPETrayWindow", null) == 0)
        {
            return null;
        }

        return new[] { "wallpaper64", "wallpaper32" }.Where(IsRunningHere)
            .Select(name => Path.Combine(installDir, name + ".exe"))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>Manda um comando ("pause", "getWallpaper -monitor 0"). Null se ele não está aberto ou não terminou a tempo.</summary>
    public static string? Control(string installDir, string command) =>
        FindOpen(installDir) is { } exe ? ConsoleCapture.Run(exe, "-control " + command, TimeSpan.FromSeconds(4)) : null;

    private static bool IsRunningHere(string name)
    {
        using var current = Process.GetCurrentProcess();
        var here = false;
        foreach (var process in Process.GetProcessesByName(name))
        {
            using (process)
            {
                try
                {
                    here |= process.SessionId == current.SessionId;
                }
                catch (InvalidOperationException)
                {
                    // acabou de fechar
                }
            }
        }

        return here;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string className, string? title);
}
