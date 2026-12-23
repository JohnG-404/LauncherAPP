using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.UiTests;

public class WallpaperTests
{
    private static readonly Color Art = Color.FromArgb(0, 200, 0);

    /// <summary>
    /// O papel de parede tem listras pretas e brancas: se elas aparecem na vitrine, ele está por cima ou atravessando
    /// a arte do item escolhido. Vale também para quem não tem arte, que mostra a cor do item.
    /// </summary>
    [UiFact]
    public void The_showcase_shows_the_chosen_item_and_not_the_wallpaper()
    {
        using var app = new AppSession();
        app.Settings["Appearance"] = new { Wallpaper = new { Enabled = true, Folder = StripedWallpaper(app), Dim = 0 } };
        app.Seed(AppKind.Game, "Com arte", "Sem arte");
        AddCover(app, "Com arte");
        app.Start();
        app.Main.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);

        Choose(app, "Com arte");
        AppSession.Shot("wallpaper-com-arte");
        Expect(app, "a arte do jogo", row => row.All(p => Math.Abs(p.R - Art.R) < 12 && Math.Abs(p.G - Art.G) < 12 && Math.Abs(p.B - Art.B) < 12));

        Choose(app, "Sem arte");
        AppSession.Shot("wallpaper-sem-arte");
        Expect(app, "a cor do item sem arte", row => !Striped(row) && row.All(p => Math.Abs(p.G - Art.G) > 40));
    }

    /// <summary>No Palco a arte ocuparia a janela inteira: ali o papel de parede continua aparecendo.</summary>
    [UiFact]
    public void The_stage_keeps_the_wallpaper()
    {
        using var app = new AppSession();
        app.Settings["Appearance"] = new
        {
            Layout = nameof(LibraryLayout.Palco),
            Wallpaper = new { Enabled = true, Folder = StripedWallpaper(app), Dim = 0 },
        };
        app.Seed(AppKind.Game, "Com arte");
        AddCover(app, "Com arte");
        app.Start();
        app.Main.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);

        Choose(app, "Com arte");
        AppSession.Shot("wallpaper-palco");
        Expect(app, "o papel de parede no Palco", Striped);
    }

    private static void Choose(AppSession app, string name)
    {
        app.Until(() => Card(app, name) is not null, "o card " + name);
        Card(app, name)!.AsButton().Invoke();
        app.Until(() => app.Find("HeroTitle").Name == name, name + " na vitrine");
    }

    private static AutomationElement? Card(AppSession app, string name) =>
        app.Main.FindFirstDescendant(c => c.ByName(name).And(c.ByControlType(ControlType.Button)));

    private static void Expect(AppSession app, string what, Func<Color[], bool> check)
    {
        var seen = "";
        try
        {
            app.Until(
                () =>
                {
                    var row = ShowcaseRow(app);
                    seen = string.Join(" ", row.Where((_, i) => i % 20 == 0).Select(p => $"{p.R:X2}{p.G:X2}{p.B:X2}"));
                    return check(row);
                },
                what,
                TimeSpan.FromSeconds(10));
        }
        catch (TimeoutException)
        {
            Assert.Fail($"Não apareceu {what}. Cores na vitrine: {seen}");
        }
    }

    /// <summary>Uma linha de pixels à direita do nome do item, onde a arte aparece inteira e não há texto.</summary>
    private static Color[] ShowcaseRow(AppSession app)
    {
        var window = app.Main.BoundingRectangle;
        var title = app.Find("HeroTitle").BoundingRectangle;
        var area = new Rectangle(window.Left + (window.Width * 75 / 100), title.Top + (title.Height / 2), window.Width / 5, 1);
        using var shot = Capture.Rectangle(area);
        return Enumerable.Range(0, shot.Bitmap.Width).Select(x => shot.Bitmap.GetPixel(x, 0)).ToArray();
    }

    /// <summary>A cor do item muda aos poucos; as listras dão saltos de um ponto para os vizinhos.</summary>
    private static bool Striped(Color[] row) =>
        Enumerable.Range(0, row.Length - 4).Any(i => Math.Abs(row[i].R - row[i + 4].R) > 12);

    private static string StripedWallpaper(AppSession app)
    {
        var folder = Path.Combine(app.DataDir, "listras");
        Directory.CreateDirectory(folder);
        using var bitmap = new Bitmap(1600, 900);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Black);
            for (var x = 0; x < bitmap.Width; x += 80)
            {
                g.FillRectangle(Brushes.White, x, 0, 40, bitmap.Height);
            }
        }

        bitmap.Save(Path.Combine(folder, "preview.png"), ImageFormat.Png);
        File.WriteAllText(
            Path.Combine(folder, "project.json"),
            JsonSerializer.Serialize(new { title = "Listras", type = "scene", file = "scene.json", preview = "preview.png" }));
        return folder;
    }

    private static void AddCover(AppSession app, string name)
    {
        using var bitmap = new Bitmap(600, 900);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Art);
        }

        var file = Path.Combine(app.DataDir, name + ".png");
        bitmap.Save(file, ImageFormat.Png);
        app.Library.SetCover(AppKeys.For(AppSource.Manual, name), file);
    }
}
