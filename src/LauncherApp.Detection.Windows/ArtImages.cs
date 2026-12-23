using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using LauncherApp.Detection.Icons;

namespace LauncherApp.Detection.Windows;

/// <summary>
/// Trata as imagens baixadas para ficarem no padrão do card: ícones quadrados de 256 px
/// e capas verticais de 600x900 montadas a partir de arte horizontal.
/// </summary>
public static class ArtImages
{
    public const int CoverWidth = 600;
    public const int CoverHeight = 900;

    /// <summary>Lado mínimo de uma imagem baixada para servir de ícone.</summary>
    public const int MinIconSource = 96;

    /// <summary>
    /// Abre a imagem (PNG, JPG, GIF, BMP ou ICO), normaliza para o card e salva como PNG em <paramref name="target"/>.
    /// </summary>
    /// <returns>
    /// Largura dividida pela altura do desenho (veja <see cref="IconFraming.ContentAspect"/>), ou null se não abriu,
    /// é pequena demais ou é toda transparente.
    /// </returns>
    public static double? SaveCardIcon(byte[] data, string target)
    {
        try
        {
            using var bitmap = Decode(data);
            if (bitmap is null || Math.Max(bitmap.Width, bitmap.Height) < MinIconSource)
            {
                return null;
            }

            var pixels = ToPixels(bitmap);
            if (IconFraming.NormalizeForCard(pixels) is not { } card)
            {
                return null;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            IconCache.Save(card, target);
            return IconFraming.ContentAspect(pixels);
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            return null;
        }
    }

    /// <summary>A imagem já é vertical o bastante (2:3 com folga) para ser capa sem montar nada.</summary>
    public static bool IsPortrait(int width, int height) => width > 0 && height >= width * 1.3;

    /// <summary>
    /// Monta uma capa 600x900: a arte cobre o fundo, borrada e escurecida; por cima, a arte inteira nítida
    /// no meio e, se houver, o logo do jogo no terço de baixo. Serve para header/hero da Steam e logos largos.
    /// </summary>
    /// <returns>false se a arte não abriu.</returns>
    public static bool ComposeCover(byte[] art, byte[]? logo, string target)
    {
        try
        {
            using var source = Decode(art);
            if (source is null || source.Width < 64 || source.Height < 32)
            {
                return false;
            }

            using var logoImage = logo is null ? null : Decode(logo);
            using var canvas = new Bitmap(CoverWidth, CoverHeight, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(canvas))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.FromArgb(255, 18, 18, 22));

                // Fundo: reduz muito e amplia de novo, o que borra sem custo.
                using (var tiny = new Bitmap(24, 36, PixelFormat.Format32bppArgb))
                {
                    using (var tg = Graphics.FromImage(tiny))
                    {
                        tg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                        tg.Clear(Color.FromArgb(255, 18, 18, 22));
                        tg.DrawImage(source, CoverRect(source.Width, source.Height, 24, 36));
                    }

                    g.DrawImage(tiny, new Rectangle(-20, -30, CoverWidth + 40, CoverHeight + 60));
                }

                using (var shade = new LinearGradientBrush(new Rectangle(0, 0, CoverWidth, CoverHeight), Color.FromArgb(90, 0, 0, 0), Color.FromArgb(200, 0, 0, 0), LinearGradientMode.Vertical))
                {
                    g.FillRectangle(shade, 0, 0, CoverWidth, CoverHeight);
                }

                // A arte inteira, nítida, na largura da capa.
                var artHeight = (int)Math.Round(CoverWidth * source.Height / (double)source.Width);
                artHeight = Math.Min(artHeight, CoverHeight - 120);
                var artWidth = (int)Math.Round(artHeight * source.Width / (double)source.Height);
                var artTop = logoImage is null ? (CoverHeight - artHeight) / 2 : (int)(CoverHeight * 0.3) - (artHeight / 2);
                g.DrawImage(source, new Rectangle((CoverWidth - artWidth) / 2, Math.Max(24, artTop), artWidth, artHeight));

                if (logoImage is not null && logoImage.Width > 0 && logoImage.Height > 0)
                {
                    var maxW = CoverWidth * 0.8;
                    var maxH = CoverHeight * 0.22;
                    var scale = Math.Min(maxW / logoImage.Width, maxH / logoImage.Height);
                    var w = (int)(logoImage.Width * scale);
                    var h = (int)(logoImage.Height * scale);
                    g.DrawImage(logoImage, new Rectangle((CoverWidth - w) / 2, (int)(CoverHeight * 0.72) - (h / 2), w, h));
                }
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temp = target + ".tmp";
            canvas.Save(temp, ImageFormat.Jpeg);
            File.Move(temp, target, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            return false;
        }
    }

    /// <summary>Corta o meio de uma arte larga numa capa 600x900. Serve para artes com o logo no centro.</summary>
    /// <returns>false se a arte não abriu ou é pequena demais.</returns>
    public static bool CropCover(byte[] art, string target)
    {
        try
        {
            using var source = Decode(art);
            if (source is null || source.Height < CoverHeight / 2 || source.Width < CoverWidth / 2)
            {
                return false;
            }

            using var canvas = new Bitmap(CoverWidth, CoverHeight, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(canvas))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.FromArgb(255, 18, 18, 22));
                g.DrawImage(source, CoverRect(source.Width, source.Height, CoverWidth, CoverHeight));
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var temp = target + ".tmp";
            canvas.Save(temp, ImageFormat.Jpeg);
            File.Move(temp, target, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or IOException or UnauthorizedAccessException or OutOfMemoryException)
        {
            return false;
        }
    }

    /// <summary>Largura e altura de uma imagem, ou (0, 0) se não abriu.</summary>
    public static (int Width, int Height) Measure(byte[] data)
    {
        try
        {
            using var bitmap = Decode(data);
            return bitmap is null ? (0, 0) : (bitmap.Width, bitmap.Height);
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or OutOfMemoryException)
        {
            return (0, 0);
        }
    }

    /// <summary>Retângulo que cobre o destino inteiro mantendo a proporção (corta as sobras).</summary>
    private static Rectangle CoverRect(int sw, int sh, int dw, int dh)
    {
        var scale = Math.Max(dw / (double)sw, dh / (double)sh);
        var w = (int)Math.Ceiling(sw * scale);
        var h = (int)Math.Ceiling(sh * scale);
        return new Rectangle((dw - w) / 2, (dh - h) / 2, w, h);
    }

    private static Bitmap? Decode(byte[] data)
    {
        if (data.Length < 4)
        {
            return null;
        }

        using var stream = new MemoryStream(data);
        if (data[0] == 0 && data[1] == 0 && data[2] == 1 && data[3] == 0)
        {
            using var icon = new Icon(stream, 256, 256);
            return icon.ToBitmap();
        }

        // Copia para um Bitmap próprio: o GDI+ exige que o stream continue aberto enquanto a imagem vive.
        using var image = Image.FromStream(stream);
        var copy = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(copy))
        {
            g.Clear(Color.Transparent);
            g.DrawImage(image, new Rectangle(0, 0, image.Width, image.Height));
        }

        return copy;
    }

    private static IconPixels ToPixels(Bitmap bitmap)
    {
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
}
