using System.Text;
using System.Text.Json;
using LauncherApp.Core.Themes;
using LauncherApp.Detection.Wallpapers;

namespace LauncherApp.Tests;

/// <summary>O tema do Wallpaper Engine se ajusta sozinho: tom, estilo, vidro, cena completa e o monitor certo.</summary>
public class WallpaperAdaptTests
{
    // ---------- cores ----------

    [Theory]
    [InlineData("#FF5522")]
    [InlineData("#0B5AC8")]
    [InlineData("#FFFFFF")]
    [InlineData("#000000")]
    [InlineData("#7F7F7F")]
    public void Oklch_round_trips_colors(string hex) => Assert.Equal(hex, Oklch.From(hex).ToHex());

    public static TheoryData<string, int, int, int, int, int, int> Images => new()
    {
        { "azul-escuro com laranja", 10, 20, 60, 240, 130, 30 },
        { "branco com vermelho", 250, 250, 250, 200, 20, 30 },
        { "amarelo com roxo", 250, 230, 80, 120, 40, 200 },
        { "preto com verde", 0, 0, 0, 40, 220, 90 },
        { "cinza", 128, 128, 128, 128, 128, 128 },
        { "preto e branco", 0, 0, 0, 255, 255, 255 },
    };

    /// <summary>Com o ajuste automático, o texto dos painéis se lê sobre qualquer parte da imagem, em todos os tons e estilos.</summary>
    [Theory]
    [MemberData(nameof(Images))]
    public void Text_is_readable_over_any_part_of_the_image(string name, int r1, int g1, int b1, int r2, int g2, int b2)
    {
        var colors = WallpaperTheme.Extract(Split((r1, g1, b1), (r2, g2, b2)), 40, 40);
        foreach (var tone in Enum.GetValues<WallpaperTone>())
        {
            var light = colors.UseLight(tone);
            foreach (var style in WallpaperStyle.All)
            {
                var (dim, glass) = WallpaperTheme.AutoLook(colors, tone, style);
                var p = ThemeTokens.Resolve(WallpaperTheme.Palette(colors, null, glass, light, style), null);
                foreach (var pixel in new[] { ThemeColors.ToHex((byte)r1, (byte)g1, (byte)b1), ThemeColors.ToHex((byte)r2, (byte)g2, (byte)b2) })
                {
                    var veiled = ThemeColors.Mix(pixel, light ? "#FFFFFF" : "#000000", dim);
                    var panel = Over(p["Surface"], veiled);
                    var why = $"{name} {tone} {style} dim={dim} glass={glass} painel={panel}";
                    Assert.True(ThemeColors.Contrast(p["Ink"], panel) >= 4.5, why + " Ink " + p["Ink"]);
                    Assert.True(ThemeColors.Contrast(p["Ink2"], panel) >= 4.5, why + " Ink2 " + p["Ink2"]);
                }

                Assert.True(ThemeColors.Contrast(p["Accent"], p["MenuBg"]) >= 4.5, $"{name} {tone} {style} destaque {p["Accent"]}");
                Assert.True(ThemeColors.Contrast(p["OnAccent"], p["Accent"]) >= 4.5, $"{name} {tone} {style} texto no destaque {p["Accent"]}");
                Assert.True(ThemeColors.Contrast(p["CoverLabelInk"], Over(p["CoverLabel"], p["MenuBg"])) >= 4.5 || style == ThemeCatalog.Nave, $"{name} {tone} {style} etiqueta");
            }
        }
    }

    /// <summary>O topo da Prateleira fica sobre a arte do item escolhido, e não sobre o papel de parede.</summary>
    [Theory]
    [MemberData(nameof(Images))]
    public void The_top_bar_is_readable_over_any_item_art(string name, int r1, int g1, int b1, int r2, int g2, int b2)
    {
        var colors = WallpaperTheme.Extract(Split((r1, g1, b1), (r2, g2, b2)), 40, 40);
        foreach (var (style, light) in WallpaperStyle.All.SelectMany(s => new[] { (s, true), (s, false) }))
        {
            var p = WallpaperTheme.Resolve(colors, null, 0.5, light, style, null);
            foreach (var art in new[] { "#000000", "#FFFFFF", "#3A2010", "#7F7F7F", "#FF2020" })
            {
                foreach (var (ink, bg) in new[] { ("ChipInk", "ChipBg"), ("ButtonInk", "ButtonBg"), ("ButtonInk", "ButtonHoverBg"), ("InputInk", "InputBg"), ("SearchInk", "SearchBg"), ("StatusInk", "StatusBg"), ("ShelfCountInk", "StatusBg") })
                {
                    var contrast = ThemeColors.Contrast(p[ink], Over(p[bg], art));
                    Assert.True(contrast >= 4.5, $"{name} {style} claro={light} {ink} sobre {art}: {contrast:F2}");
                }
            }
        }
    }

    [Fact]
    public void Hand_picked_colors_win_over_the_automatic_cover()
    {
        var chosen = new Dictionary<string, string> { ["TopBg"] = "#112233", ["Surface"] = "#445566" };
        var p = WallpaperTheme.Resolve(WallpaperColors.Fallback, null, 0.5, false, ThemeCatalog.Wallpaper, chosen);
        Assert.Equal(("#112233", "#445566", "#445566"), (p["ChipBg"], p["ButtonBg"], p["InputBg"]));
    }

    [Fact]
    public void A_light_image_asks_for_light_panels_and_a_dark_one_does_not()
    {
        var light = WallpaperTheme.Extract(Split((250, 250, 250), (230, 200, 160)), 40, 40);
        var dark = WallpaperTheme.Extract(Split((10, 10, 30), (90, 20, 60)), 40, 40);

        Assert.True(light.UseLight(WallpaperTone.Auto));
        Assert.False(light.UseLight(WallpaperTone.Dark));
        Assert.False(dark.UseLight(WallpaperTone.Auto));
        Assert.True(dark.UseLight(WallpaperTone.Light));
    }

    [Fact]
    public void Two_strong_colors_become_accent_and_second_color()
    {
        var colors = WallpaperTheme.Extract(Split((30, 120, 240), (240, 120, 30)), 40, 40);

        Assert.True(Oklch.HueDistance(Oklch.From(colors.Accent).H, Oklch.From(colors.Second).H) > 60, $"{colors.Accent} {colors.Second}");
    }

    /// <summary>Muitos autores deixam a cor-tema de fábrica: ela não pode vencer o que se vê na imagem.</summary>
    [Fact]
    public void An_author_color_that_is_not_in_the_image_is_ignored()
    {
        var colors = WallpaperTheme.Extract(Split((20, 20, 20), (230, 40, 40)), 40, 40, "#00FF00");

        Assert.True(Oklch.HueDistance(Oklch.From(colors.Accent).H, Oklch.From("#E62828").H) < 20, colors.Accent);
    }

    /// <summary>As cores ficam no settings.json para o app abrir já com o tema certo.</summary>
    [Fact]
    public void Colors_survive_the_settings_file()
    {
        var colors = WallpaperTheme.Extract(Split((20, 20, 20), (230, 40, 40)), 40, 40, words: "Neon");
        Assert.Equal(colors, JsonSerializer.Deserialize<WallpaperColors>(JsonSerializer.Serialize(colors)));
    }

    // ---------- estilo ----------

    [Theory]
    [InlineData("Dark Miku (Neon) Anime", ThemeCatalog.Fliperama)]
    [InlineData("[VHS Version] Logo", ThemeCatalog.Locadora)]
    [InlineData("Matrix rain", ThemeCatalog.Terminal)]
    [InlineData("Sala de controle Sci-Fi", ThemeCatalog.Nave)]
    [InlineData("Paisagem calma Landscape", ThemeCatalog.Wallpaper)]
    [InlineData("Bitcoin", ThemeCatalog.Wallpaper)] // só palavras inteiras
    public void Title_and_tags_choose_the_style(string words, string style) =>
        Assert.Equal(style, WallpaperStyle.Pick(words, new WallpaperLook(0.5, 0.05, 0, 200)));

    [Fact]
    public void Without_a_clue_the_image_chooses_the_style()
    {
        Assert.Equal(ThemeCatalog.Caderno, WallpaperStyle.Pick(null, new WallpaperLook(0.9, 0.005, 0, 0)));
        Assert.Equal(ThemeCatalog.Nave, WallpaperStyle.Pick(null, new WallpaperLook(0.25, 0.1, 0.1, 210)));
        Assert.Equal(ThemeCatalog.Fliperama, WallpaperStyle.Pick(null, new WallpaperLook(0.25, 0.1, 0.1, 340)));
    }

    // ---------- cena ----------

    [Fact]
    public void Scene_draws_every_visible_layer_in_place()
    {
        using var dir = new TempDir();
        WriteScene(
            dir.Path,
            """
            {"id":1,"image":"models/fundo.json","origin":"32 32 0","size":"64 64"},
            {"id":2,"image":"models/frente.json","origin":"16 48 0","size":"16 16"},
            {"id":3,"image":"models/frente.json","origin":"48 48 0","size":"16 16","visible":false},
            {"id":4,"origin":"40 8 0"},
            {"id":5,"image":"models/frente.json","parent":4,"origin":"8 8 0","size":"16 16"}
            """);

        var image = SceneComposer.Compose(dir.Path, _ => null);

        Assert.NotNull(image);
        Assert.Equal((64, 64), (image.Width, image.Height));
        Assert.Equal((255, 0, 0), Pixel(image, 16, 16)); // na cena o y cresce para cima
        Assert.Equal((0, 0, 255), Pixel(image, 48, 16)); // camada escondida
        Assert.Equal((255, 0, 0), Pixel(image, 48, 48)); // posição somada à do grupo
        Assert.Equal((0, 0, 255), Pixel(image, 32, 32));
    }

    [Fact]
    public void Scene_without_a_background_or_with_bad_files_is_left_to_the_old_reading()
    {
        using var dir = new TempDir();
        WriteScene(dir.Path, """{"id":1,"image":"models/frente.json","origin":"16 48 0","size":"16 16"}""");
        Assert.Null(SceneComposer.Compose(dir.Path, _ => null)); // só um enfeite no canto

        WriteScene(dir.Path, """{"id":1,"image":"../../fora.json","origin":"32 32 0","size":"64 64"}""");
        Assert.Null(SceneComposer.Compose(dir.Path, _ => null));

        File.WriteAllBytes(Path.Combine(dir.Path, "scene.pkg"), [1, 2, 3]);
        Assert.Null(SceneComposer.Compose(dir.Path, _ => null));
    }

    // ---------- área de trabalho ----------

    [Fact]
    public void Config_tells_the_wallpaper_of_each_monitor()
    {
        using var dir = new TempDir();
        var one = Project(dir.Path, "111");
        var two = Project(dir.Path, "222");
        var json = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["?installdirectory"] = "x",
            ["Outro"] = User(("Monitor0", Path.Combine(two, "scene.pkg"))),
            ["Ana"] = User(("Monitor1", Path.Combine(two, "sub", "index.html")), ("Monitor0", Path.Combine(one, "scene.pkg")), ("Monitor2", Path.Combine(dir.Path, "foto.jpg"))),
        });

        var monitors = WallpaperConfig.Parse(json, "ana");

        Assert.Equal([new("Monitor0", 0, one), new("Monitor1", 1, two), new("Monitor2", 2, null)], monitors);
        Assert.Equal([new("Monitor0", 0, two)], WallpaperConfig.Parse(json, "ninguém"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("[]")]
    [InlineData("{\"Ana\":{\"general\":{\"wallpaperconfig\":")] // no meio da gravação
    [InlineData("{\"Ana\":{\"general\":{\"wallpaperconfig\":{\"selectedwallpapers\":[]}}}}")]
    public void Broken_config_gives_no_monitors(string json) => Assert.Empty(WallpaperConfig.Parse(json, "Ana"));

    private static object User(params (string Monitor, string File)[] monitors) =>
        new { general = new { wallpaperconfig = new { selectedwallpapers = monitors.ToDictionary(m => m.Monitor, m => new { file = m.File }) } } };

    private static string Project(string root, string id)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, id)).FullName;
        File.WriteAllText(Path.Combine(folder, "project.json"), "{}");
        return folder;
    }

    private static void WriteScene(string folder, string objects)
    {
        static byte[] Json(string s) => Encoding.UTF8.GetBytes(s);
        static byte[] Solid(int size, byte r, byte g, byte b) =>
            WallpaperThemeTests.Tex(0, size, size, size, size, Enumerable.Range(0, size * size).SelectMany(_ => new[] { r, g, b, (byte)255 }).ToArray());
        File.WriteAllBytes(Path.Combine(folder, "scene.pkg"), WallpaperThemeTests.Pkg(
            ("scene.json", Json("{\"general\":{\"clearcolor\":\"0 0 0\",\"orthogonalprojection\":{\"width\":64,\"height\":64}},\"objects\":[" + objects + "]}")),
            ("models/fundo.json", Json("""{"material":"materials/fundo.json"}""")),
            ("models/frente.json", Json("""{"material":"materials/frente.json"}""")),
            ("materials/fundo.json", Json("""{"passes":[{"blending":"normal","textures":["fundo"]}]}""")),
            ("materials/frente.json", Json("""{"passes":[{"blending":"translucent","textures":["frente"]}]}""")),
            ("materials/fundo.tex", Solid(64, 0, 0, 255)),
            ("materials/frente.tex", Solid(16, 255, 0, 0))));
    }

    private static (int R, int G, int B) Pixel(SceneImage image, int x, int y)
    {
        var i = ((y * image.Width) + x) * 4;
        return (image.Bgra![i + 2], image.Bgra[i + 1], image.Bgra[i]);
    }

    /// <summary>Uma imagem de 40 x 40, metade de cada cor.</summary>
    private static byte[] Split((int R, int G, int B) a, (int R, int G, int B) b) =>
        Enumerable.Range(0, 1600).SelectMany(i => i < 800 ? new[] { (byte)a.B, (byte)a.G, (byte)a.R, (byte)255 } : [(byte)b.B, (byte)b.G, (byte)b.R, 255]).ToArray();

    /// <summary>A cor com transparência por cima de outra opaca.</summary>
    private static string Over(string top, string under)
    {
        var (a, r, g, b) = ThemeColors.Parse(top);
        return ThemeColors.Mix(under, ThemeColors.ToHex(r, g, b), a / 255.0);
    }
}
