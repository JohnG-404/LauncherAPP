using System.Text;
using System.Text.Json;
using LauncherApp.Core.Themes;
using LauncherApp.Detection.Wallpapers;

namespace LauncherApp.Tests;

public sealed class WallpaperThemeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wet-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    // ---------- cores ----------

    [Fact]
    public void Extract_picks_the_vivid_color_as_accent_and_a_dark_base()
    {
        // Metade roxo-escuro, um quarto magenta vivo, um quarto cinza.
        var (w, h) = (40, 40);
        var bgra = new byte[w * h * 4];
        for (var i = 0; i < w * h; i++)
        {
            var (r, g, b) = i < 800 ? (40, 20, 70) : i < 1200 ? (240, 30, 160) : (128, 128, 128);
            bgra[i * 4] = (byte)b;
            bgra[(i * 4) + 1] = (byte)g;
            bgra[(i * 4) + 2] = (byte)r;
            bgra[(i * 4) + 3] = 255;
        }

        var colors = WallpaperTheme.Extract(bgra, w, h);

        var (_, ar, ag, ab) = ThemeColors.Parse(colors.Accent);
        Assert.True(ar > ag && ab > ag, colors.Accent); // magenta
        Assert.True(ThemeColors.Luminance(colors.Base) < 0.05, colors.Base);
        Assert.True(ThemeColors.Contrast(colors.Accent, "#16171B") >= 4.5);
    }

    [Fact]
    public void Gray_image_keeps_the_default_accent()
    {
        var bgra = Enumerable.Repeat((byte)128, 16 * 16 * 4).ToArray();
        Assert.Equal(WallpaperColors.Fallback.Accent, WallpaperTheme.Extract(bgra, 16, 16).Accent);
    }

    [Fact]
    public void Author_scheme_color_wins()
    {
        var bgra = Enumerable.Repeat((byte)128, 16 * 16 * 4).ToArray();
        Assert.Equal("#33CC66", WallpaperTheme.Extract(bgra, 16, 16, "#33CC66").Accent);
    }

    [Fact]
    public void Wallpaper_palette_has_the_same_keys_and_a_see_through_background()
    {
        var keys = ThemeCatalog.Palette(ThemeCatalog.Neutro).Keys.OrderBy(k => k).ToList();
        var palette = WallpaperTheme.Palette(new WallpaperColors("#201030", "#FF55AA"), glass: 0.5);

        Assert.Equal(keys, palette.Keys.OrderBy(k => k).ToList());
        Assert.All(palette.Values, v => Assert.True(ThemeColors.IsHex(v), v));
        Assert.Equal(0, ThemeColors.Parse(palette["Bg"]).A);
        Assert.Equal(128, ThemeColors.Parse(palette["Surface"]).A);
        Assert.Equal(255, ThemeColors.Parse(palette["MenuBg"]).A); // menus abrem fora da janela
        Assert.Equal("#FF55AA", palette["Accent"]);
    }

    [Fact]
    public void Scan_status_stays_readable_over_a_white_wallpaper()
    {
        // Cor média de uma imagem quase branca; o texto do escaneamento fica direto sobre o papel de parede.
        var bgra = Enumerable.Repeat((byte)250, 16 * 16 * 4).ToArray();
        var palette = ThemeTokens.Resolve(WallpaperTheme.Palette(WallpaperTheme.Extract(bgra, 16, 16), glass: 0.2), null);

        var (a, r, g, b) = ThemeColors.Parse(palette["StatusBg"]);
        double Over(byte c) => (c * a / 255.0) + (255 * (1 - (a / 255.0)));
        var seen = ThemeColors.ToHex((byte)Over(r), (byte)Over(g), (byte)Over(b));

        Assert.True(ThemeColors.Contrast(palette["StatusInk"], seen) >= 4.5, seen);
        Assert.All(ThemeCatalog.All, t => Assert.Equal(0, ThemeColors.Parse(ThemeTokens.Resolve(t.Id)["StatusBg"]).A));
    }

    [Fact]
    public void Scheme_color_is_read_from_project_json()
    {
        using var doc = JsonDocument.Parse("""{ "general": { "properties": { "schemecolor": { "order": 0, "value": "1 0.5 0" } } } }""");
        Assert.Equal("#FF8000", WallpaperLibrary.SchemeColorOf(doc.RootElement));

        var p = WallpaperLibrary.Parse("""{ "type": "scene", "general": { "properties": { "schemecolor": { "value": "0 0 1" } } } }""", _root, false);
        Assert.Equal("#0000FF", p!.SchemeColor);
    }

    // ---------- arte da cena ----------

    [Fact]
    public void Lz4_block_decodes_literals_and_overlapping_matches()
    {
        // "abc" literal, depois copia 9 bytes de 3 atrás (sobreposto), depois "xyz" literal final.
        byte[] block = [0x35, (byte)'a', (byte)'b', (byte)'c', 3, 0, 0x30, (byte)'x', (byte)'y', (byte)'z'];
        Assert.Equal("abcabcabcabcxyz", Encoding.ASCII.GetString(SceneArt.Lz4Block(block, 15)));
    }

    [Fact]
    public void Dxt1_block_decodes_to_its_two_end_colors()
    {
        // c0 = vermelho puro (0xF800), c1 = azul puro (0x001F); linha de cima índice 0, resto índice 1.
        byte[] block = [0x00, 0xF8, 0x1F, 0x00, 0x00, 0x55, 0x55, 0x55];
        var bgra = SceneArt.Dxt(block, 4, 4, 1);

        Assert.Equal(new byte[] { 0, 0, 255, 255 }, bgra[..4]); // B G R A: vermelho
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, bgra[16..20]); // segunda linha: azul
    }

    [Fact]
    public void Rgba_texture_is_decoded_and_cropped_to_the_image_size()
    {
        // Textura 4x2 com imagem 3x2; pixel (0,0) vermelho.
        var pixels = new byte[4 * 2 * 4];
        pixels[0] = 255;
        pixels[3] = 255;
        var tex = Tex(format: 0, texW: 4, texH: 2, imgW: 3, imgH: 2, pixels);

        var image = SceneArt.Decode(tex);

        Assert.NotNull(image);
        Assert.Equal((3, 2), (image.Width, image.Height));
        Assert.Equal(3 * 2 * 4, image.Bgra!.Length);
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, image.Bgra[..4]);
    }

    [Fact]
    public void Scene_pkg_gives_the_largest_texture()
    {
        var folder = Path.Combine(_root, "123");
        Directory.CreateDirectory(folder);
        var small = Tex(0, 2, 2, 2, 2, new byte[2 * 2 * 4]);
        var bigPixels = Enumerable.Repeat((byte)200, 8 * 4 * 4).ToArray();
        var big = Tex(0, 8, 4, 8, 4, bigPixels);
        File.WriteAllBytes(Path.Combine(folder, "scene.pkg"), Pkg(("materials/icone.tex", small), ("scene.json", "{}"u8.ToArray()), ("materials/fundo.tex", big)));

        var image = SceneArt.Load(folder, minWidth: 4);

        Assert.NotNull(image);
        Assert.Equal((8, 4), (image.Width, image.Height));
    }

    [Fact]
    public void Broken_scene_returns_null()
    {
        var folder = Path.Combine(_root, "bad");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "scene.pkg"), [1, 2, 3]);
        Assert.Null(SceneArt.Load(folder));
        Assert.Null(SceneArt.Decode([0, 1, 2]));
    }

    internal static byte[] Tex(int format, int texW, int texH, int imgW, int imgH, byte[] pixels)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("TEXV0005\0"u8);
        w.Write("TEXI0001\0"u8);
        w.Write(format);
        w.Write(0); // flags
        w.Write(texW);
        w.Write(texH);
        w.Write(imgW);
        w.Write(imgH);
        w.Write(0);
        w.Write("TEXB0003\0"u8);
        w.Write(1); // imagens
        w.Write(-1); // FIF_UNKNOWN
        w.Write(1); // mipmaps
        w.Write(texW);
        w.Write(texH);
        w.Write(0); // sem LZ4
        w.Write(0);
        w.Write(pixels.Length);
        w.Write(pixels);
        w.Flush();
        return ms.ToArray();
    }

    internal static byte[] Pkg(params (string Name, byte[] Data)[] files)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        var magic = "PKGV0019"u8.ToArray();
        w.Write(magic.Length);
        w.Write(magic);
        w.Write(files.Length);
        var offset = 0;
        foreach (var (name, data) in files)
        {
            var bytes = Encoding.UTF8.GetBytes(name);
            w.Write(bytes.Length);
            w.Write(bytes);
            w.Write(offset);
            w.Write(data.Length);
            offset += data.Length;
        }

        foreach (var (_, data) in files)
        {
            w.Write(data);
        }

        w.Flush();
        return ms.ToArray();
    }
}
