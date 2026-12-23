using System.Drawing;
using System.Drawing.Imaging;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using LauncherApp.Core.Models;
using LauncherApp.Core.Themes;

namespace LauncherApp.UiTests;

public class CoverTests
{
    private static readonly (string Side, Color Color)[] Edges =
    [
        ("de cima", Color.FromArgb(255, 0, 0)),
        ("de baixo", Color.FromArgb(0, 255, 0)),
        ("da esquerda", Color.FromArgb(0, 0, 255)),
        ("da direita", Color.FromArgb(255, 255, 0)),
    ];

    /// <summary>Cada lado da imagem tem uma cor; se alguma não aparece no card, a capa foi cortada naquele lado.</summary>
    [UiFact]
    public void Covers_show_whole_in_every_theme()
    {
        string[] themes = [ThemeCatalog.Neutro, ThemeCatalog.Locadora, ThemeCatalog.Fliperama, ThemeCatalog.Terminal, ThemeCatalog.Nave, ThemeCatalog.Caderno];
        var cut = new List<string>();
        foreach (var theme in themes)
        {
            using var app = new AppSession { Theme = theme };
            app.Seed("Vertical", "Horizontal");
            AddCover(app, "Vertical", 600, 900);
            AddCover(app, "Horizontal", 920, 430);
            app.Start();
            app.Main.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);

            foreach (var name in new[] { "Vertical", "Horizontal" })
            {
                AutomationElement? card = null;
                app.Until(() => (card = app.Main.FindFirstDescendant(c => c.ByName(name).And(c.ByControlType(ControlType.Button)))) is not null, "o card " + name);
                card!.Focus(); // rola até o card

                var missing = new List<string>();
                try
                {
                    app.Until(() => (missing = MissingEdges(card)).Count == 0, "a capa inteira", TimeSpan.FromSeconds(8));
                }
                catch (TimeoutException)
                {
                    cut.Add($"{theme}, {name}: falta o lado {string.Join(", ", missing)}");
                }
            }
        }

        Assert.True(cut.Count == 0, string.Join(Environment.NewLine, cut));
    }

    private static List<string> MissingEdges(AutomationElement card)
    {
        using var shot = Capture.Element(card);
        var bitmap = shot.Bitmap;
        var found = new int[Edges.Length];
        for (var y = 0; y < bitmap.Height; y++)
        {
            for (var x = 0; x < bitmap.Width; x++)
            {
                var pixel = bitmap.GetPixel(x, y);
                for (var i = 0; i < Edges.Length; i++)
                {
                    if (Near(pixel, Edges[i].Color))
                    {
                        found[i]++;
                    }
                }
            }
        }

        return Edges.Where((_, i) => found[i] < 40).Select(e => e.Side).ToList();
    }

    /// <summary>Folga pequena: o fundo borrado do card tem as mesmas cores, só que mais escuras, e não conta.</summary>
    private static bool Near(Color a, Color b) =>
        Math.Abs(a.R - b.R) < 40 && Math.Abs(a.G - b.G) < 40 && Math.Abs(a.B - b.B) < 40;

    private static void AddCover(AppSession app, string name, int width, int height)
    {
        using var bitmap = new Bitmap(width, height);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Gray);
            var band = Math.Min(width, height) / 6;
            Rectangle[] sides =
            [
                new(0, 0, width, band),
                new(0, height - band, width, band),
                new(0, band, band, height - (2 * band)),
                new(width - band, band, band, height - (2 * band)),
            ];
            for (var i = 0; i < sides.Length; i++)
            {
                using var brush = new SolidBrush(Edges[i].Color);
                g.FillRectangle(brush, sides[i]);
            }
        }

        var file = Path.Combine(app.DataDir, name + ".png");
        bitmap.Save(file, ImageFormat.Png);
        app.Library.SetCover(AppKeys.For(AppSource.Manual, name), file);
    }
}
