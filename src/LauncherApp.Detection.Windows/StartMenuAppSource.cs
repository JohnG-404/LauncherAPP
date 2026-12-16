using LauncherApp.Core.Models;
using LauncherApp.Core.Sources;
using LauncherApp.Detection.StartMenu;

namespace LauncherApp.Detection.Windows;

/// <summary>Atalhos do Menu Iniciar, para programas portáteis ou que não se registram no Windows.</summary>
public sealed class StartMenuAppSource : IAppSource
{
    public AppSource Source => AppSource.StartMenu;

    public bool IsAvailable() => Type.GetTypeFromProgID("WScript.Shell") is not null;

    public Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default)
    {
        var folders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        };
        var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null)
        {
            return Task.FromResult<IReadOnlyList<AppEntry>>([]);
        }

        dynamic shell = Activator.CreateInstance(shellType)!;
        var entries = new List<AppEntry>();
        try
        {
            foreach (var folder in folders.Where(Directory.Exists))
            {
                foreach (var lnk in Directory.EnumerateFiles(folder, "*.lnk", SearchOption.AllDirectories))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string? target = null;
                    try
                    {
                        dynamic shortcut = shell.CreateShortcut(lnk);
                        target = shortcut.TargetPath as string;
                    }
                    catch (System.Runtime.InteropServices.COMException)
                    {
                        // Atalho inválido.
                    }

                    if (ShortcutMapper.Map(Path.GetFileNameWithoutExtension(lnk), target, windowsDir) is { } entry && File.Exists(entry.ExePath))
                    {
                        entries.Add(entry);
                    }
                }
            }
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }

        return Task.FromResult<IReadOnlyList<AppEntry>>(entries);
    }
}
