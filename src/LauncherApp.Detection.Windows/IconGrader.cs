using System.Runtime.InteropServices;
using LauncherApp.Detection.Icons;

namespace LauncherApp.Detection.Windows;

/// <summary>
/// Dá uma nota ao ícone local de um app: bom, baixa resolução, genérico do Windows ou nenhum.
/// Quando não é bom, o app procura um na internet.
/// </summary>
public static class IconGrader
{
    private static readonly Lazy<IReadOnlyList<string>> GenericPrints = new(BuildGenericPrints);

    /// <param name="iconSource">De onde o ícone foi extraído (.exe, .ico, .dll, .lnk, .png).</param>
    /// <param name="iconPng">O PNG já extraído para o cache.</param>
    public static IconGrade Grade(string? iconSource, string? iconPng)
    {
        if (string.IsNullOrEmpty(iconPng) || !File.Exists(iconPng))
        {
            return IconGrade.None;
        }

        IconPixels image;
        try
        {
            if (IconCache.LoadFile(iconPng) is not { } loaded)
            {
                return IconGrade.None;
            }

            image = loaded;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or ExternalException or UnauthorizedAccessException)
        {
            return IconGrade.None;
        }

        var print = IconQuality.Fingerprint(image);
        if (GenericPrints.Value.Any(g => IconQuality.Distance(g, print) < 0.08))
        {
            return IconGrade.Generic;
        }

        // Desenho pequeno de verdade (ex.: logo de 44 px da Store), seja qual for a origem.
        if (image.Width < IconQuality.MinNativeSize)
        {
            return IconGrade.LowRes;
        }

        if (iconSource is not null && File.Exists(iconSource))
        {
            var native = NativeSize(iconSource);
            if (native == 0 && Path.GetExtension(iconSource).ToLowerInvariant() is ".exe" or ".dll")
            {
                return IconGrade.Generic; // sem ícone próprio: o Windows mostra o padrão
            }

            if (native is > 0 and < IconQuality.MinNativeSize)
            {
                return IconGrade.LowRes;
            }
        }

        return IconQuality.ContentRatio(image) < IconQuality.MinContentRatio ? IconGrade.LowRes : IconGrade.Good;
    }

    /// <summary>
    /// Maior lado entre os ícones guardados no arquivo; 0 se não tem ícone; -1 quando não dá para saber (.lnk, .png).
    /// </summary>
    internal static int NativeSize(string iconSource)
    {
        var path = IconCache.CleanPath(iconSource);
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".ico" => ReadIcoSize(path),
            ".exe" or ".dll" => ResourceIcons.MaxSize(path),
            _ => -1,
        };
    }

    private static int ReadIcoSize(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            var head = new byte[Math.Min(6 + (16 * 32), (int)Math.Min(file.Length, int.MaxValue))];
            var read = file.Read(head, 0, head.Length);
            return IconQuality.MaxIconSize(head[..read], group: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return -1;
        }
    }

    /// <summary>Impressões digitais dos ícones padrão do Windows: exe sem ícone, dll, instalador e arquivo desconhecido.</summary>
    private static IReadOnlyList<string> BuildGenericPrints()
    {
        var prints = new List<string>();
        var dir = Path.Combine(Path.GetTempPath(), "LauncherAPP-generic-icons");
        try
        {
            Directory.CreateDirectory(dir);
            foreach (var ext in new[] { ".exe", ".dll", ".msi", ".sys", ".launcherapp-unknown" })
            {
                var file = Path.Combine(dir, "generic" + ext);
                if (!File.Exists(file))
                {
                    File.WriteAllBytes(file, []);
                }

                if (ShellImage.Get(file, 256) is { } raw && IconFraming.TrimAndSquare(raw) is { } framed)
                {
                    prints.Add(IconQuality.Fingerprint(framed));
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ExternalException or InvalidCastException)
        {
            // sem as referências, só não reconhece o genérico
        }

        return prints;
    }
}

/// <summary>Lê o tamanho dos ícones guardados dentro de um .exe/.dll sem executá-lo.</summary>
internal static class ResourceIcons
{
    private const uint LoadLibraryAsDatafile = 0x2;
    private const uint LoadLibraryAsImageResource = 0x20;
    private static readonly IntPtr RtGroupIcon = 14;

    /// <returns>Maior lado entre os ícones do primeiro grupo; 0 se não tem ícone; -1 se não deu para ler.</returns>
    public static int MaxSize(string path)
    {
        var module = LoadLibraryEx(path, IntPtr.Zero, LoadLibraryAsDatafile | LoadLibraryAsImageResource);
        if (module == IntPtr.Zero)
        {
            return -1;
        }

        try
        {
            IntPtr first = IntPtr.Zero;
            var isString = false;
            string? firstName = null;
            EnumResourceNames(module, RtGroupIcon, (_, _, name, _) =>
            {
                // nomes numéricos vêm como inteiro; os de texto precisam ser copiados antes do retorno
                if ((ulong)name >> 16 == 0)
                {
                    first = name;
                }
                else
                {
                    isString = true;
                    firstName = Marshal.PtrToStringUni(name);
                }

                return false; // só o primeiro grupo: é o ícone que o Windows mostra
            }, IntPtr.Zero);

            if (first == IntPtr.Zero && firstName is null)
            {
                return 0;
            }

            var resource = isString ? FindResource(module, firstName!, RtGroupIcon) : FindResource(module, first, RtGroupIcon);
            if (resource == IntPtr.Zero)
            {
                return -1;
            }

            var size = SizeofResource(module, resource);
            var handle = LoadResource(module, resource);
            var pointer = handle == IntPtr.Zero ? IntPtr.Zero : LockResource(handle);
            if (pointer == IntPtr.Zero || size < 6)
            {
                return -1;
            }

            var bytes = new byte[size];
            Marshal.Copy(pointer, bytes, 0, (int)size);
            return IconQuality.MaxIconSize(bytes, group: true);
        }
        finally
        {
            FreeLibrary(module);
        }
    }

    private delegate bool EnumResNameProc(IntPtr module, IntPtr type, IntPtr name, IntPtr param);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

    [DllImport("kernel32.dll")]
    private static extern bool FreeLibrary(IntPtr module);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumResourceNames(IntPtr module, IntPtr type, EnumResNameProc callback, IntPtr param);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindResourceW")]
    private static extern IntPtr FindResource(IntPtr module, string name, IntPtr type);

    [DllImport("kernel32.dll")]
    private static extern uint SizeofResource(IntPtr module, IntPtr resource);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LockResource(IntPtr resource);
}
