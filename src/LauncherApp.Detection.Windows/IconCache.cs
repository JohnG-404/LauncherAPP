using System.Drawing;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Text;

namespace LauncherApp.Detection.Windows;

/// <summary>Extrai o ícone de um .exe/.ico (ou copia um .png) para a pasta de cache, como PNG.</summary>
public sealed class IconCache(string cacheDir)
{
    public static string DefaultDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LauncherAPP", "icons");

    /// <returns>Caminho do PNG no cache, ou null se não deu para extrair.</returns>
    public string? GetOrCreate(string? iconSource)
    {
        if (string.IsNullOrWhiteSpace(iconSource) || !File.Exists(iconSource))
        {
            return null;
        }

        Directory.CreateDirectory(cacheDir);
        var target = Path.Combine(cacheDir, Hash(iconSource) + ".png");
        if (File.Exists(target))
        {
            return target;
        }

        try
        {
            var ext = Path.GetExtension(iconSource).ToLowerInvariant();
            if (ext is ".png" or ".jpg" or ".jpeg")
            {
                File.Copy(iconSource, target, overwrite: true);
                return target;
            }

            using var icon = ext == ".ico" ? new Icon(iconSource, 64, 64) : Icon.ExtractAssociatedIcon(iconSource);
            if (icon is null)
            {
                return null;
            }

            using var bitmap = icon.ToBitmap();
            bitmap.Save(target, ImageFormat.Png);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
    }

    private static string Hash(string text) =>
        Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(text.ToLowerInvariant())))[..16].ToLowerInvariant();
}
