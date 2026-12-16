using LauncherApp.Detection.Registry;
using Microsoft.Win32;

namespace LauncherApp.Detection.Windows;

/// <summary>Lê subchaves do registro para <see cref="RegistryRecord"/>.</summary>
public static class RegistryReader
{
    public const string UninstallPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>Todas as entradas de desinstalação: máquina (64 e 32 bits) e usuário.</summary>
    public static IReadOnlyList<RegistryRecord> ReadUninstallEntries()
    {
        var records = new List<RegistryRecord>();
        records.AddRange(ReadSubKeys(RegistryHive.LocalMachine, RegistryView.Registry64, UninstallPath));
        records.AddRange(ReadSubKeys(RegistryHive.LocalMachine, RegistryView.Registry32, UninstallPath));
        records.AddRange(ReadSubKeys(RegistryHive.CurrentUser, RegistryView.Default, UninstallPath));
        return records;
    }

    public static IReadOnlyList<RegistryRecord> ReadSubKeys(RegistryHive hive, RegistryView view, string path)
    {
        var result = new List<RegistryRecord>();
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var parent = root.OpenSubKey(path);
            if (parent is null)
            {
                return result;
            }

            foreach (var name in parent.GetSubKeyNames())
            {
                try
                {
                    using var key = parent.OpenSubKey(name);
                    if (key is null)
                    {
                        continue;
                    }

                    var values = key.GetValueNames()
                        .Where(v => v.Length > 0)
                        .ToDictionary(v => v, v => key.GetValue(v), StringComparer.OrdinalIgnoreCase);
                    result.Add(new RegistryRecord(name, values));
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
                {
                    // Chave protegida: pula.
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            // Hive inacessível: devolve o que tiver.
        }

        return result;
    }

    public static string? ReadString(RegistryHive hive, RegistryView view, string path, string value)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var key = root.OpenSubKey(path);
            return key?.GetValue(value) as string;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            return null;
        }
    }
}
