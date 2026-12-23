using System.Runtime.InteropServices;
using System.Text;

namespace LauncherApp.Detection.Windows;

/// <summary>
/// Atalhos que alguns instaladores MSI criam sem dizer o programa: o alvo aparente é um ícone em C:\Windows\Installer, e
/// quem sabe o executável é o Windows Installer.
/// </summary>
public static class AdvertisedShortcut
{
    private const int GuidLength = 39;
    private const int InstallStateLocal = 3;

    /// <returns>O executável, ou null se o atalho é comum ou o programa não está instalado.</returns>
    public static string? Resolve(string lnkPath)
    {
        var product = new StringBuilder(GuidLength);
        var feature = new StringBuilder(GuidLength);
        var component = new StringBuilder(GuidLength);
        if (MsiGetShortcutTarget(lnkPath, product, feature, component) != 0)
        {
            return null;
        }

        var path = new StringBuilder(1024);
        var length = path.Capacity;
        return MsiGetComponentPath(product.ToString(), component.ToString(), path, ref length) == InstallStateLocal && path.Length > 0 ? path.ToString() : null;
    }

#pragma warning disable SYSLIB1054, CA1838
    [DllImport("msi.dll", CharSet = CharSet.Unicode, EntryPoint = "MsiGetShortcutTargetW")]
    private static extern uint MsiGetShortcutTarget(string shortcut, StringBuilder product, StringBuilder feature, StringBuilder component);

    [DllImport("msi.dll", CharSet = CharSet.Unicode, EntryPoint = "MsiGetComponentPathW")]
    private static extern int MsiGetComponentPath(string product, string component, StringBuilder path, ref int length);
#pragma warning restore SYSLIB1054, CA1838
}
