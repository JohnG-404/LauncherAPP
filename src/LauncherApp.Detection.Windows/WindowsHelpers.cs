using System.Diagnostics;
using Windows.Management.Deployment;

namespace LauncherApp.Detection.Windows;

/// <summary>Desinstala um pacote da Microsoft Store pelo nome completo (o que vem depois de "appx:").</summary>
public static class StoreUninstaller
{
    public static async Task<string?> RemoveAsync(string packageFullName)
    {
        var result = await new PackageManager().RemovePackageAsync(packageFullName);
        return result.ExtendedErrorCode is null ? null : result.ErrorText;
    }
}

/// <summary>O que um atalho .lnk abre: o arquivo, os argumentos e a pasta "Iniciar em".</summary>
public sealed record ShortcutTarget(string Path, string? Arguments, string? WorkingDirectory);

/// <summary>Resolve para onde um atalho .lnk aponta.</summary>
public static class ShortcutResolver
{
    public static ShortcutTarget? Resolve(string lnkPath)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType is null)
        {
            return null;
        }

        dynamic shell = Activator.CreateInstance(shellType)!;
        try
        {
            dynamic shortcut = shell.CreateShortcut(lnkPath);
            if (shortcut.TargetPath as string is not { Length: > 0 } target)
            {
                return null; // atalho de app da Microsoft Store ou de link: abre-se o próprio .lnk
            }

            var folder = shortcut.WorkingDirectory as string;
            return new ShortcutTarget(
                target,
                shortcut.Arguments as string is { } args && !string.IsNullOrWhiteSpace(args) ? args.Trim() : null,
                string.IsNullOrWhiteSpace(folder) ? null : Environment.ExpandEnvironmentVariables(folder.Trim()));
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
        finally
        {
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
        }
    }

    /// <summary>Nome amigável de um executável: o nome do produto, senão o nome do arquivo.</summary>
    public static string FriendlyName(string exePath)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(exePath);
            if (!string.IsNullOrWhiteSpace(info.ProductName))
            {
                return info.ProductName.Trim();
            }

            if (!string.IsNullOrWhiteSpace(info.FileDescription))
            {
                return info.FileDescription.Trim();
            }
        }
        catch (FileNotFoundException)
        {
        }

        return Path.GetFileNameWithoutExtension(exePath);
    }
}
