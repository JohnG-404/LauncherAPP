using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using LauncherApp.Core.Models;
using Xunit.Abstractions;

namespace LauncherApp.UiTests;

public class MemoryTests(ITestOutputHelper output)
{
    /// <summary>
    /// Só as capas da tela e as últimas usadas ficam na memória. Com todas, 300 capas ocupavam 280 MB. O resultado sai no log.
    /// </summary>
    [UiFact]
    public void Only_recent_covers_stay_in_memory()
    {
        var used = new Dictionary<int, long>();
        var scrolled = 0L;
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
            used[covers] = Settled(app);
            output.WriteLine($"{covers} capas: {used[covers]} MB");
            if (covers == 0)
            {
                continue;
            }

            var shelves = app.Main.FindAllDescendants().Select(e => e.Patterns.Scroll.PatternOrDefault).First(p => p?.VerticallyScrollable.ValueOrDefault == true)!;
            for (var percent = 0; percent <= 100; percent += 2)
            {
                shelves.SetScrollPercent(-1, percent);
                Thread.Sleep(150);
            }

            app.FindByName("Jogo 299");
            scrolled = Settled(app);
            output.WriteLine($"{covers} capas, depois de rolar até o fim: {scrolled} MB");
            Assert.Equal(AppSession.NoCrash, app.CrashLog());
        }

        Assert.InRange(used[300] - used[0], 0, 170);
        Assert.InRange(scrolled - used[0], 0, 210);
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
