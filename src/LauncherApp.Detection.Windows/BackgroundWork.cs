using System.Runtime.InteropServices;

namespace LauncherApp.Detection.Windows;

/// <summary>Trabalho pesado de disco sem atrapalhar quem está usando o computador.</summary>
public static class BackgroundWork
{
    private const int ThreadModeBackgroundBegin = 0x00010000;

    /// <summary>Roda numa thread própria, em que o Windows põe o disco e o processador atrás de todo o resto.</summary>
    public static Task<T> Run<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            SetThreadPriority(GetCurrentThread(), ThreadModeBackgroundBegin);
            try
            {
                done.SetResult(work());
            }
            catch (Exception ex)
            {
                done.SetException(ex);
            }
        })
        {
            IsBackground = true, // fechar o app não espera por ela
            Name = "Tamanhos",
        };
        thread.Start();
        return done.Task;
    }

    /// <summary>Pastas do Windows e do usuário que juntam muitas coisas: nenhuma é a pasta de um programa só.</summary>
    public static IReadOnlyList<string> SharedFolders()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Environment.SpecialFolder[] special =
        [
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonProgramFiles,
            Environment.SpecialFolder.CommonProgramFilesX86, Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory,
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyPictures, Environment.SpecialFolder.MyVideos,
        ];
        return
        [
            .. special.Select(Environment.GetFolderPath).Where(f => f.Length > 0),
            profile,
            Path.Combine(profile, "Downloads"),
            Path.Combine(profile, "OneDrive"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps"),
            Path.GetTempPath(),
        ];
    }

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentThread();

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetThreadPriority(nint thread, int priority);
}
