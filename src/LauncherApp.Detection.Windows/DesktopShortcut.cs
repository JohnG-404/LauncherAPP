using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace LauncherApp.Detection.Windows;

/// <summary>Cria um atalho na área de trabalho: .lnk para um arquivo, .url para links como steam://.</summary>
public static class DesktopShortcut
{
    /// <returns>Caminho do atalho criado.</returns>
    public static string Create(string name, string target, string arguments, string? iconFile, string? workingDir)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var safe = SafeName(name);
        var isLink = target.Contains("://", StringComparison.Ordinal);
        var path = Unique(Path.Combine(desktop, safe + (isLink ? ".url" : ".lnk")));

        if (isLink)
        {
            var text = new StringBuilder();
            text.AppendLine("[InternetShortcut]");
            text.AppendLine("URL=" + target);
            if (iconFile is not null)
            {
                text.AppendLine("IconFile=" + iconFile);
                text.AppendLine("IconIndex=0");
            }

            File.WriteAllText(path, text.ToString(), Encoding.Unicode);
            return path;
        }

        var link = (IShellLinkW)new ShellLink();
        link.SetPath(target);
        link.SetArguments(arguments);
        if (workingDir is not null)
        {
            link.SetWorkingDirectory(workingDir);
        }

        if (iconFile is not null)
        {
            link.SetIconLocation(iconFile, 0);
        }

        ((IPersistFile)link).Save(path, true);
        Marshal.FinalReleaseComObject(link);
        return path;
    }

    public static string SafeName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var clean = new string(name.Select(c => invalid.Contains(c) ? ' ' : c).ToArray()).Trim().TrimEnd('.');
        return clean.Length == 0 ? "LauncherAPP" : clean;
    }

    private static string Unique(string path)
    {
        if (!File.Exists(path))
        {
            return path;
        }

        var dir = Path.GetDirectoryName(path)!;
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var i = 2; ; i++)
        {
            var candidate = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(candidate))
            {
                return candidate;
            }
        }
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink
    {
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int max, IntPtr findData, uint flags);

        void GetIDList(out IntPtr idl);

        void SetIDList(IntPtr idl);

        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int max);

        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);

        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int max);

        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);

        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int max);

        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);

        void GetHotkey(out short hotkey);

        void SetHotkey(short hotkey);

        void GetShowCmd(out int showCmd);

        void SetShowCmd(int showCmd);

        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int max, out int index);

        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);

        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);

        void Resolve(IntPtr hwnd, uint flags);

        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
    }
}
