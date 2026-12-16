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

/// <summary>Resolve para onde um atalho .lnk aponta.</summary>
public static class ShortcutResolver
{
    public static string? Resolve(string lnkPath)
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
            return shortcut.TargetPath as string is { Length: > 0 } target ? target : null;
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
