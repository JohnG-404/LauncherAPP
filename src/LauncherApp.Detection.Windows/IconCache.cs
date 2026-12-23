using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using LauncherApp.Detection.Icons;

namespace LauncherApp.Detection.Windows;

/// <summary>
/// Extrai o ícone de um .exe/.ico/.lnk (ou copia um .png) para a pasta de cache, como PNG.
/// Pede ao Windows a maior versão disponível (até 256 px), recorta a borda transparente
/// e centraliza num quadrado, para o ícone preencher bem a capa.
/// </summary>
public sealed class IconCache(string cacheDir)
{
    /// <summary>Muda quando o formato do cache muda; ícones antigos são extraídos de novo.</summary>
    private const string Suffix = "-v3.png";
    private const int Size = 256;

    /// <summary>
    /// Ícone que só existe até este tamanho é pedido no tamanho dele. Pedindo 256 px, o Windows devolve o
    /// desenho minúsculo no meio de uma moldura.
    /// </summary>
    private const int SmallIcon = 48;

    public static string DefaultDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LauncherAPP", "icons");

    /// <summary>O PNG foi gerado pela versão atual do extrator e o programa não mudou depois disso.</summary>
    public static bool IsCurrent(string? iconPath, string iconSource) =>
        iconPath?.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase) == true && !IconFreshness.IsStale(iconSource, iconPath);

    /// <returns>Caminho do PNG no cache, ou null se não deu para extrair.</returns>
    public string? GetOrCreate(string? iconSource)
    {
        if (string.IsNullOrWhiteSpace(iconSource) || !File.Exists(iconSource))
        {
            return null;
        }

        iconSource = CleanPath(iconSource);
        Directory.CreateDirectory(cacheDir);
        var target = Path.Combine(cacheDir, Hash(iconSource) + Suffix);
        if (File.Exists(target) && !IconFreshness.IsStale(iconSource, target))
        {
            return target;
        }

        try
        {
            var ext = Path.GetExtension(iconSource).ToLowerInvariant();
            var image = ext is ".png" or ".jpg" or ".jpeg" ? LoadFile(iconSource) : ShellImage.Get(iconSource, IconGrader.NativeSize(iconSource) is > 0 and <= SmallIcon ? SmallIcon : Size);
            if (image is null)
            {
                return null;
            }

            var framed = IconFraming.TrimAndSquare(image.Value);
            if (framed is null)
            {
                return null;
            }

            // Placa quadrada cheia ganha cantos arredondados, como os ícones baixados.
            Save(IconFraming.IsOpaqueSquare(framed.Value) ? IconFraming.RoundCorners(framed.Value, 0.18) : framed.Value, target);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or ExternalException or InvalidCastException)
        {
            return null;
        }
    }

    /// <summary>
    /// Caminho no formato do Windows. A API que lê ícones recusa barra "/" e barra invertida repetida, que alguns
    /// launchers gravam (Riot, Ubisoft, Overwolf), embora File.Exists aceite as duas formas.
    /// </summary>
    internal static string CleanPath(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }

    internal static IconPixels? LoadFile(string path)
    {
        using var source = new Bitmap(path);
        using var bitmap = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.DrawImage(source, 0, 0, source.Width, source.Height);
        }

        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var bytes = new byte[bitmap.Width * bitmap.Height * 4];
            for (var y = 0; y < bitmap.Height; y++)
            {
                Marshal.Copy(data.Scan0 + (y * data.Stride), bytes, y * bitmap.Width * 4, bitmap.Width * 4);
            }

            return new IconPixels(bitmap.Width, bitmap.Height, bytes);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    internal static void Save(IconPixels image, string target)
    {
        using var bitmap = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (var y = 0; y < image.Height; y++)
            {
                Marshal.Copy(image.Bgra, y * image.Width * 4, data.Scan0 + (y * data.Stride), image.Width * 4);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        var temp = target + ".tmp";
        bitmap.Save(temp, ImageFormat.Png);
        File.Move(temp, target, overwrite: true);
    }

    private static string Hash(string text) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(text.ToLowerInvariant())))[..16].ToLowerInvariant();
}

/// <summary>Imagem do ícone pelo Windows (IShellItemImageFactory), em BGRA sem pré-multiplicar.</summary>
internal static class ShellImage
{
    private const int SiigbfBiggerSizeOk = 0x1;
    private const int SiigbfIconOnly = 0x4;

    public static IconPixels? Get(string path, int size)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var factory) != 0 || factory is null)
        {
            return null;
        }

        try
        {
            if (factory.GetImage(new NativeSize { Cx = size, Cy = size }, SiigbfIconOnly | SiigbfBiggerSizeOk, out var hbitmap) != 0 || hbitmap == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                return Read(hbitmap);
            }
            finally
            {
                DeleteObject(hbitmap);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(factory);
        }
    }

    private static IconPixels? Read(IntPtr hbitmap)
    {
        var bmp = default(NativeBitmap);
        if (GetObject(hbitmap, Marshal.SizeOf<NativeBitmap>(), ref bmp) == 0 || bmp.Width <= 0 || bmp.Height <= 0)
        {
            return null;
        }

        var width = bmp.Width;
        var height = Math.Abs(bmp.Height);
        var header = new BitmapInfoHeader
        {
            Size = Marshal.SizeOf<BitmapInfoHeader>(),
            Width = width,
            Height = -height, // de cima para baixo
            Planes = 1,
            BitCount = 32,
        };
        var bytes = new byte[width * height * 4];
        var dc = GetDC(IntPtr.Zero);
        try
        {
            if (GetDIBits(dc, hbitmap, 0, (uint)height, bytes, ref header, 0) == 0)
            {
                return null;
            }
        }
        finally
        {
            ReleaseDC(IntPtr.Zero, dc);
        }

        return IconFraming.FromPremultiplied(width, height, bytes);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(string path, IntPtr bindContext, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory? factory);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);

    [DllImport("gdi32.dll")]
    private static extern int GetObject(IntPtr handle, int size, ref NativeBitmap bitmap);

    [DllImport("gdi32.dll")]
    private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, [Out] byte[] bits, ref BitmapInfoHeader info, uint usage);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr window, IntPtr dc);

    [ComImport]
    [Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig]
        int GetImage(NativeSize size, int flags, out IntPtr hbitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize
    {
        public int Cx;
        public int Cy;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeBitmap
    {
        public int Type;
        public int Width;
        public int Height;
        public int WidthBytes;
        public ushort Planes;
        public ushort BitsPixel;
        public IntPtr Bits;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public int Size;
        public int Width;
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;

        // Espaço para a tabela de cores que GetDIBits pode escrever logo depois do cabeçalho.
        public uint Pad0;
        public uint Pad1;
        public uint Pad2;
    }
}
