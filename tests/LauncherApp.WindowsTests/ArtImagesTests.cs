using System.Drawing;
using System.Drawing.Imaging;
using LauncherApp.Detection.Windows;

namespace LauncherApp.WindowsTests;

public class ArtImagesTests
{
    [Fact]
    public void Crop_cover_keeps_the_middle_and_fills_the_card()
    {
        var target = Path.Combine(Path.GetTempPath(), "launcher-crop-" + Guid.NewGuid().ToString("N") + ".jpg");
        try
        {
            // Vermelho nas pontas, azul no meio: a capa só pode mostrar o meio.
            Assert.True(ArtImages.CropCover(Png(1200, 630, 390, 420), target));
            using var cover = new Bitmap(target);
            Assert.Equal((ArtImages.CoverWidth, ArtImages.CoverHeight), (cover.Width, cover.Height));
            foreach (var (x, y) in new[] { (20, 20), (300, 450), (580, 880) })
            {
                var pixel = cover.GetPixel(x, y);
                Assert.True(pixel.B > 200 && pixel.R < 60, $"{x},{y}: {pixel}");
            }

            Assert.False(ArtImages.CropCover([1, 2, 3, 4, 5], target + ".x"));
            Assert.False(ArtImages.CropCover(Png(100, 100, 0, 100), target + ".x"));
        }
        finally
        {
            File.Delete(target);
        }
    }

    private static byte[] Png(int width, int height, int left, int middle)
    {
        using var bitmap = new Bitmap(width, height);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Red);
            g.FillRectangle(Brushes.Blue, left, 0, middle, height);
        }

        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }
}
