using System.Drawing;
using System.Drawing.Imaging;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using LauncherApp.Core;
using LauncherApp.Core.Models;
using LauncherApp.Core.Themes;

namespace LauncherApp.UiTests;

public class TempSnapshots
{
    [UiFact]
    public void Snap()
    {
        if (Environment.GetEnvironmentVariable("SNAP_DIR") is not { Length: > 0 } dir)
        {
            return;
        }

        Directory.CreateDirectory(dir);
        foreach (var theme in new[] { ThemeCatalog.Neutro, ThemeCatalog.Locadora })
        {
            using var app = new AppSession { Theme = theme };
            app.Seed(Enumerable.Range(1, 120).Select(i => $"Item {i:000}").ToArray());
            for (var i = 1; i <= 120; i += 3)
            {
                using var bmp = new Bitmap(600, 900);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(40 + (i * 53 % 180), 40 + (i * 97 % 180), 40 + (i * 31 % 180)));
                    using var font = new Font("Arial", 120);
                    g.DrawString(i.ToString(), font, Brushes.White, 100, 60);
                    g.DrawString("FIM", font, Brushes.White, 100, 700);
                }

                var file = Path.Combine(app.DataDir, i + ".png");
                bmp.Save(file, ImageFormat.Png);
                app.Library.SetCover(AppKeys.For(AppSource.Manual, $"Item {i:000}"), file);
            }

            app.Library.SetFavorite(AppKeys.For(AppSource.Manual, "Item 004"), true);
            app.Start();
            app.Main.SetForeground();
            app.Main.Patterns.Transform.Pattern.Resize(1280, 900);
            app.FindByName("Item 001");
            Thread.Sleep(3000);
            Shot("topo");
            app.Main.FindFirstDescendant(c => c.ByName("Item 004").And(c.ByControlType(ControlType.Button)))!.Focus();
            for (var i = 0; i < 5; i++)
            {
                Keyboard.Type(VirtualKeyShort.DOWN);
                Wait.UntilInputIsProcessed();
            }

            Keyboard.Type(VirtualKeyShort.RIGHT);
            Thread.Sleep(700);
            Shot("rolado");
            Keyboard.Type(VirtualKeyShort.DELETE);
            Thread.Sleep(1000);
            Shot("escondido");
            app.Main.Patterns.Transform.Pattern.Resize(960, 700);
            Thread.Sleep(700);
            app.Find("SortButton").AsButton().Invoke();
            Thread.Sleep(700);
            Shot("estreito");

            void Shot(string name)
            {
                using var shot = Capture.Element(app.Main);
                shot.ToFile(Path.Combine(dir, $"{theme}-{name}.png"));
            }
        }
    }
}
