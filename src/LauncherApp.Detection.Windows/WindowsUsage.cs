using System.Runtime.InteropServices;
using LauncherApp.Detection.Usage;

namespace LauncherApp.Detection.Windows;

/// <summary>Quando cada programa foi aberto pela última vez, segundo o Windows. Só leitura.</summary>
public static class WindowsUsage
{
    /// <summary>Os executáveis; a outra lista do UserAssist, a dos atalhos, repete os mesmos programas.</summary>
    private const string Programs = @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count";

    /// <summary>Vazio se o usuário desligou esse registro no Windows ou se ele não pode ser lido.</summary>
    public static IReadOnlyList<ProgramUse> Read()
    {
        var folders = new Dictionary<Guid, string?>();
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Programs);
            return key is null
                ? []
                : key.GetValueNames().Select(name => UserAssist.Read(name, key.GetValue(name) as byte[], KnownFolder)).OfType<ProgramUse>().ToList();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return [];
        }

        string? KnownFolder(Guid id)
        {
            if (!folders.TryGetValue(id, out var path))
            {
                path = SHGetKnownFolderPath(id, 0, 0, out var text) == 0 ? Marshal.PtrToStringUni(text) : null;
                Marshal.FreeCoTaskMem(text);
                folders[id] = path;
            }

            return path;
        }
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
}
