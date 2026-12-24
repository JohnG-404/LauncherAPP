using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using LauncherApp.Core.Models;

namespace LauncherApp.UiTests;

public class MemoryTests
{
    /// <summary>Mede quanto as capas ocupam. O resultado vai para a pasta das imagens da CI.</summary>
    [UiFact]
    public void Covers_memory()
    {
        var lines = new List<string>();
        foreach (var covers in new[] { 0, 300 })
        {
            using var app = new AppSession();
            var names = Enumerable.Range(0, 300).Select(i => $"Jogo {i:D3}").ToArray();
            app.Seed(AppKind.Game, names);
            var folder = Directory.CreateDirectory(Path.Combine(app.DataDir, "capas")).FullName;
            foreach (var (item, i) in app.Library.GetAll().Take(covers).Select((item, i) => (item, i)))
            {
                var file = Path.Combine(folder, i + ".jpg");
                using (var image = new Bitmap(600, 900))
                {
                    using var g = Graphics.FromImage(image);
                    g.Clear(Color.FromArgb(i % 256, (i * 7) % 256, (i * 13) % 256));
                    g.DrawString(item.DisplayName, SystemFonts.DefaultFont, Brushes.White, 40, 40);
                    image.Save(file, ImageFormat.Jpeg);
                }

                app.Library.SetCover(item.Entry.Key, file);
            }

            app.Start();
            app.FindByName("Jogo 000");
            lines.Add($"{covers} capas: {Settled(app)} MB");
        }

        if (Environment.GetEnvironmentVariable("LAUNCHERAPP_SHOTS") is { Length: > 0 } shots)
        {
            Directory.CreateDirectory(shots);
            File.WriteAllLines(Path.Combine(shots, "memoria.txt"), lines);
        }
    }

    /// <summary>A memória só do app, em MB, quando ela para de crescer.</summary>
    private static long Settled(AppSession app)
    {
        var (last, still) = (0L, 0);
        for (var i = 0; i < 60 && still < 4; i++)
        {
            Thread.Sleep(1000);
            using var process = Process.GetProcessById(app.ProcessId);
            var now = process.PrivateMemorySize64 >> 20;
            still = Math.Abs(now - last) <= 3 ? still + 1 : 0;
            last = now;
        }

        return last;
    }
}
