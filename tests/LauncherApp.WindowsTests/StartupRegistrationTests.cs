using LauncherApp.Detection.Windows;
using Microsoft.Win32;

namespace LauncherApp.WindowsTests;

public class StartupRegistrationTests
{
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    [Fact]
    public void Follows_what_was_turned_off_in_windows()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var name = "LauncherAPP-teste-" + Guid.NewGuid().ToString("N");
        using var approved = Registry.CurrentUser.CreateSubKey(Approved);
        try
        {
            Assert.False(StartupRegistration.IsEnabled(name));
            StartupRegistration.Set(true, name);
            Assert.True(StartupRegistration.IsEnabled(name));

            // Como o Gerenciador de Tarefas grava: 3 e a hora ao desligar, 2 ao ligar.
            approved.SetValue(name, new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 });
            Assert.False(StartupRegistration.IsEnabled(name));
            approved.SetValue(name, new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
            Assert.True(StartupRegistration.IsEnabled(name));

            approved.SetValue(name, new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 });
            StartupRegistration.Set(true, name);
            Assert.True(StartupRegistration.IsEnabled(name));
            StartupRegistration.Set(false, name);
            Assert.False(StartupRegistration.IsEnabled(name));
        }
        finally
        {
            StartupRegistration.Set(false, name);
            approved.DeleteValue(name, throwOnMissingValue: false);
        }
    }
}
