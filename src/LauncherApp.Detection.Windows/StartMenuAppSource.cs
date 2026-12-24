using LauncherApp.Core.Models;
using LauncherApp.Core.Sources;
using LauncherApp.Core.Text;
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
                    if (Read((object)shell, lnk) is { } shortcut
                        && ShortcutMapper.Map(Path.GetFileNameWithoutExtension(lnk), shortcut, windowsDir) is { } entry
                        && File.Exists(shortcut.Target))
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

        // Dois atalhos para o mesmo programa são um item só: fica o que abre o programa sem argumentos ("App" antes de "App em modo seguro").
        return Task.FromResult<IReadOnlyList<AppEntry>>(entries.OrderBy(e => e.LaunchUri is null ? 0 : 1).ToList());
    }

    private static ShortcutInfo? Read(object shell, string lnk)
    {
        try
        {
            dynamic shortcut = ((dynamic)shell).CreateShortcut(lnk);
            var icon = PathText.StripIconIndex(Expand(shortcut.IconLocation as string));
            return new ShortcutInfo(
                AdvertisedShortcut.Resolve(lnk) ?? shortcut.TargetPath as string,
                shortcut.Arguments as string,
                Expand(shortcut.WorkingDirectory as string),
                icon is not null && icon.EndsWith(".ico", StringComparison.OrdinalIgnoreCase) && File.Exists(icon) ? icon : null);
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null; // atalho inválido
        }
    }

    private static string? Expand(string? text) => string.IsNullOrWhiteSpace(text) ? null : Environment.ExpandEnvironmentVariables(text);
}
