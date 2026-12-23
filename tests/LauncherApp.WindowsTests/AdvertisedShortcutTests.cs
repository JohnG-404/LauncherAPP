using System.Reflection;
using LauncherApp.Detection.Windows;

namespace LauncherApp.WindowsTests;

public class AdvertisedShortcutTests
{
    [Fact]
    public void A_common_or_missing_shortcut_is_not_one()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var link = Path.Combine(Path.GetTempPath(), "LauncherAPP-tests-" + Guid.NewGuid().ToString("N") + ".lnk");
        var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var shortcut = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [link])!;
        shortcut.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, [@"C:\Windows\explorer.exe"]);
        shortcut.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        try
        {
            Assert.Null(AdvertisedShortcut.Resolve(link));
        }
        finally
        {
            File.Delete(link);
        }

        Assert.Null(AdvertisedShortcut.Resolve(link));
    }
}
