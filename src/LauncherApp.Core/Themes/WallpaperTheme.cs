namespace LauncherApp.Core.Themes;

/// <summary>Painéis escuros ou claros no tema do Wallpaper Engine.</summary>
public enum WallpaperTone
{
    /// <summary>Claro quando o papel de parede é claro.</summary>
    Auto,
    Dark,
    Light,
}

/// <summary>O que foi lido de um papel de parede: as cores nas versões escura e clara e o quanto ele é claro.</summary>
/// <param name="Base">Cor escura dos painéis.</param>
/// <param name="Accent">Cor de destaque sobre os painéis escuros.</param>
public sealed record WallpaperColors(string Base, string Accent)
{
    /// <summary>Antes de ler o papel de parede: um azul-escuro neutro.</summary>
    public static WallpaperColors Fallback { get; } = new("#141821", "#8AB4F8");

    /// <summary>A segunda cor da imagem, sobre painéis escuros. Igual ao destaque quando a imagem só tem uma.</summary>
    public string Second { get; init; } = Accent;

    public string LightBase { get; init; } = "#EEF1F6";

    public string LightAccent { get; init; } = "#1F5FBF";

    public string LightSecond { get; init; } = "#1F5FBF";

    /// <summary>Luminância (0 a 1) dos pontos escuros e dos claros da imagem: o pior fundo que o texto pode encontrar.</summary>
    public double Shadow { get; init; }

    public double Highlight { get; init; } = 1;

    /// <summary>A imagem é clara no todo: painéis claros combinam mais.</summary>
    public bool IsLight { get; init; }

    /// <summary>O desenho de cards e letras que combina: um tema do catálogo, ou o de vidro.</summary>
    public string Style { get; init; } = ThemeCatalog.Wallpaper;

    public bool UseLight(WallpaperTone tone) => tone == WallpaperTone.Light || (tone == WallpaperTone.Auto && IsLight);
}

/// <summary>
/// Tema do Wallpaper Engine: separado dos temas fixos. O papel de parede fica atrás da janela inteira e os painéis viram
/// vidro tingido com a cor que mais ocupa a imagem; o destaque sai das cores mais vivas dela. As contas são em
/// <see cref="Oklch"/> e o texto sempre passa pelo contraste do WCAG.
/// </summary>
public static class WallpaperTheme
{
    private const int Bins = 36;
    private const double BodyContrast = 4.5;

    /// <summary>Folga do ajuste automático: a conta usa cinzas, e um ponto colorido sob o vidro lê um pouco pior.</summary>
    private const double AutoContrast = 5;

    /// <summary>Cobertura mínima do que fica sobre a arte do item: lê-se até sobre branco ou preto puros.</summary>
    private const double OverArt = 0.9;

    /// <summary>Claridade média a partir da qual os painéis claros combinam mais.</summary>
    private const double LightFrom = 0.7;

    /// <summary>Lê as cores de uma imagem BGRA (32 bits). Amostra no máximo uns 20 mil pixels.</summary>
    /// <param name="schemeColor">Cor-tema que o autor pôs no project.json. Muitos deixam a de fábrica, então ela só vale se aparece na imagem ou se a imagem é cinza.</param>
    /// <param name="words">Título e etiquetas do papel de parede, para escolher o estilo.</param>
    public static WallpaperColors Extract(ReadOnlySpan<byte> bgra, int width, int height, string? schemeColor = null, string? words = null)
    {
        if (width <= 0 || height <= 0 || bgra.Length < width * height * 4)
        {
            return ThemeColors.IsHex(schemeColor) ? FromAccent(schemeColor!) : WallpaperColors.Fallback;
        }

        var step = Math.Max(1, (int)Math.Sqrt((double)width * height / 20000));
        var vivid = new double[Bins];
        var area = new double[Bins];
        var sumL = new double[Bins];
        var sumC = new double[Bins];
        var levels = new int[256];
        double count = 0, lightness = 0, chroma = 0, neon = 0;
        for (var y = 0; y < height; y += step)
        {
            for (var x = 0; x < width; x += step)
            {
                var i = ((y * width) + x) * 4;
                if (bgra[i + 3] < 128)
                {
                    continue;
                }

                var c = Oklch.From(bgra[i + 2], bgra[i + 1], bgra[i]);
                count++;
                lightness += c.L;
                chroma += c.C;
                levels[(int)Math.Clamp(Math.Round(Luminance(bgra[i + 2], bgra[i + 1], bgra[i]) * 255), 0, 255)]++;
                if (c.C < 0.03)
                {
                    continue; // cinzas não têm matiz
                }

                var bin = (int)(c.H / 360 * Bins) % Bins;
                area[bin] += Math.Sqrt(c.C);
                if (c is { C: > 0.15, L: > 0.6 })
                {
                    neon++;
                }

                if (c is { C: > 0.06, L: > 0.3 })
                {
                    var weight = c.C * c.C * Math.Min(1, c.L / 0.6);
                    vivid[bin] += weight;
                    sumL[bin] += c.L * weight;
                    sumC[bin] += c.C * weight;
                }
            }
        }

        if (count == 0)
        {
            return WallpaperColors.Fallback;
        }

        lightness /= count;
        chroma /= count;
        neon /= count;
        Oklch? author = ThemeColors.IsHex(schemeColor) && Oklch.From(schemeColor!) is { C: > 0.06, L: > 0.3 } s ? s : null;
        var total = vivid.Sum();
        var hue = Peak(area, null)?.Hue;
        var fallback = Oklch.From(WallpaperColors.Fallback.Accent);

        Oklch accent, second;
        if (total >= count * 0.00008)
        {
            accent = author is { } a && Share(vivid, a.H) >= total * 0.1 ? a : Average(Peak(vivid, null)!.Value.Bin);
            second = Peak(vivid, accent.H) is { } other && Around(vivid, other.Bin) >= total * 0.08 ? Average(other.Bin) : accent;
        }
        else
        {
            // Quase sem cor: a do autor, um tom suave da própria imagem ou, na foto em preto e branco, o azul padrão.
            accent = second = author ?? (hue is { } h && chroma > 0.008 ? new Oklch(0.75, 0.08, h) : fallback);
        }

        var tint = hue ?? accent.H;
        var depth = Math.Clamp(chroma * 0.45, 0.004, 0.05);
        var dark = new Oklch(0.2, depth, tint).ToHex();
        var light = new Oklch(0.955, Math.Min(depth, 0.022), tint).ToHex();
        var isLight = lightness > LightFrom;
        return new WallpaperColors(dark, Readable(accent, dark, light: false))
        {
            Second = Readable(second, dark, light: false),
            LightBase = light,
            LightAccent = Readable(accent, light, light: true),
            LightSecond = Readable(second, light, light: true),
            Shadow = Percentile(levels, count, 0.03),
            Highlight = Percentile(levels, count, 0.97),
            IsLight = isLight,
            Style = WallpaperStyle.Pick(words, new WallpaperLook(lightness, chroma, neon, accent.H)),
        };

        Oklch Average(int bin)
        {
            // Junta as vizinhas, para o tom não cair na beira de uma faixa.
            double w = 0, l = 0, c = 0, x = 0, y = 0;
            for (var d = -1; d <= 1; d++)
            {
                var i = (bin + d + Bins) % Bins;
                w += vivid[i];
                l += sumL[i];
                c += sumC[i];
                var h = (i + 0.5) * 2 * Math.PI / Bins;
                x += Math.Cos(h) * vivid[i];
                y += Math.Sin(h) * vivid[i];
            }

            var angle = Math.Atan2(y, x) * 180 / Math.PI;
            return new Oklch(l / w, c / w, angle < 0 ? angle + 360 : angle);
        }
    }

    /// <summary>Só a cor do autor, sem imagem para ler.</summary>
    public static WallpaperColors FromAccent(string accent)
    {
        var c = Oklch.From(accent);
        var dark = new Oklch(0.2, Math.Min(c.C, 0.03), c.H).ToHex();
        var light = new Oklch(0.955, Math.Min(c.C, 0.02), c.H).ToHex();
        return new WallpaperColors(dark, Readable(c, dark, light: false))
        {
            LightBase = light,
            LightAccent = Readable(c, light, light: true),
            LightSecond = Readable(c, light, light: true),
        };
    }

    /// <summary>
    /// O véu sobre a imagem e a cobertura dos painéis (0 a 1) que deixam o papel de parede aparecer o máximo possível sem
    /// perder a leitura: imagem calma fica mais à mostra, imagem com muito contraste fica mais coberta.
    /// </summary>
    public static (double Dim, double Glass) AutoLook(WallpaperColors colors, WallpaperTone tone = WallpaperTone.Auto, string? style = null)
    {
        var light = colors.UseLight(tone);
        for (var dim = light ? 0.10 : 0.15; ; dim += 0.05)
        {
            for (var glass = 0.50; glass <= 0.80; glass += 0.05)
            {
                if (Contrasts(colors, light, dim, glass, style) || (dim >= 0.6 && glass >= 0.75))
                {
                    return (Math.Round(dim, 2), Math.Round(glass, 2));
                }
            }
        }
    }

    /// <summary>
    /// Paleta do tema. <paramref name="glass"/> (0,2 a 0,95) é o quanto os painéis cobrem o papel de parede.
    /// Mesmas chaves dos temas fixos. <paramref name="style"/> ajusta as peças que cada desenho de card usa de um jeito.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Palette(
        WallpaperColors colors, string? accent = null, double glass = 0.6, bool light = false, string? style = null)
    {
        var custom = ThemeColors.IsHex(accent) ? accent!.ToUpperInvariant() : null;
        var c = custom ?? (light ? colors.LightAccent : colors.Accent);
        var second = custom ?? (light ? colors.LightSecond : colors.Second);
        var b = light ? colors.LightBase : colors.Base;
        glass = Math.Clamp(glass, 0.2, 0.95);
        var (panel, raised) = Panels(b, light);
        var line = light ? Mix(b, "#000000", 0.6) : "#FFFFFF";
        var (ink, ink2) = Inks(b, light);
        var palette = new Dictionary<string, string>
        {
            ["Bg"] = "#00000000", // o papel de parede aparece
            ["Rail"] = Alpha(b, Math.Min(0.95, glass + 0.1)),
            ["RailBorder"] = Alpha(line, light ? 0.14 : 0.08),
            ["RailEdge"] = "#00000000",
            ["Surface"] = Alpha(panel, glass),
            ["Surface2"] = Alpha(raised, Math.Min(0.95, glass + 0.1)),
            ["Stroke"] = Alpha(line, light ? 0.24 : 0.14),
            ["ShelfLine"] = Alpha(line, light ? 0.2 : 0.12),
            ["Ink"] = ink,
            ["Ink2"] = ink2,
            ["Accent"] = c,
            ["OnAccent"] = InkOn(c),
            ["Select"] = c,
            ["Danger"] = light ? "#B3261E" : "#FF7B7B",
            ["Texture"] = "#00000000",
            ["ShelfTitleInk"] = ink,
            ["ShelfTitleBg"] = Alpha(b, glass),
            // O texto do escaneamento fica direto sobre o papel de parede: com imagem clara ele sumia.
            ["StatusBg"] = Alpha(b, Math.Max(0.85, glass)),
            ["SearchBg"] = Alpha(panel, glass),
            ["SearchInk"] = ink,
            ["SearchBorder"] = Alpha(line, light ? 0.3 : 0.18),
            ["HeroInk"] = "#FFFFFF",
            ["HeroOverlay"] = "#00000000", // a arte do item cobre o papel de parede
            ["HeroFrame"] = Alpha("#FFFFFF", 0.14),
            ["CoverBody"] = Alpha(panel, Math.Min(0.95, glass + 0.2)),
            ["CoverLabel"] = Alpha(panel, Math.Min(0.95, glass + 0.2)),
            ["CoverLabelInk"] = ink,
            ["Sticker"] = second,
            ["Ledge"] = Alpha(light ? Mix(b, "#000000", 0.3) : "#FFFFFF", light ? 0.6 : 0.3),
            ["LedgeFront"] = Alpha(panel, Math.Min(0.95, glass + 0.2)),
            ["LedgeInk"] = ink,
            ["MenuBg"] = panel, // menus e listas abrem fora da janela: precisam ser opacos
            ["MenuInk"] = ink,
            ["MenuBorder"] = Mix(b, line, light ? 0.25 : 0.22),
        };
        WallpaperStyle.Adjust(palette, style, b, c, second, light);
        return palette;
    }

    /// <summary>
    /// A paleta final, com as cores trocadas à mão. As peças do topo ficam sobre a arte do item escolhido, que pode ser de
    /// qualquer cor: o ajuste do vidro só conhece o papel de parede, então elas são quase opacas.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Resolve(
        WallpaperColors colors, string? accent, double glass, bool light, string style, IReadOnlyDictionary<string, string>? overrides)
    {
        var p = new Dictionary<string, string>(ThemeTokens.Resolve(Palette(colors, accent, glass, light, style), overrides));
        bool Chosen(params string[] keys) => overrides is not null && keys.Any(overrides.ContainsKey);

        var (panel, raised) = Panels(light ? colors.LightBase : colors.Base, light);
        var solid = Alpha(panel, Math.Max(OverArt, glass));
        var hover = Alpha(raised, Math.Max(OverArt, glass));
        foreach (var (key, parent, value) in new[]
        {
            ("ChipBg", "TopBg", solid), ("SearchBg", "SearchBg", solid),
            ("ButtonBg", "Surface", solid), ("ButtonHoverBg", "Surface2", hover), ("InputBg", "Surface", solid), ("InputHoverBg", "Surface2", hover),
        })
        {
            if (!Chosen(key, parent))
            {
                p[key] = value;
            }
        }

        if (!Chosen("DropdownBg"))
        {
            p["DropdownBg"] = p["MenuBg"]; // listas abrem numa janela à parte, sem o papel de parede atrás
        }

        if (style != ThemeCatalog.Wallpaper && !Chosen("ShelvesBg", "Bg"))
        {
            // Nesses desenhos o nome do item fica solto na estante, e não dentro de um painel.
            p["ShelvesBg"] = ShelfVeil(colors, light, glass);
        }

        return p;
    }

    /// <summary>Fundo leve das estantes nos estilos em que o nome do item fica solto, fora de um painel.</summary>
    public static string ShelfVeil(WallpaperColors colors, bool light, double glass) => Alpha(light ? colors.LightBase : colors.Base, Math.Clamp(glass, 0.2, 0.95));

    /// <summary>O texto mais fraco passa de 4,5:1 sobre um painel no ponto mais claro e no mais escuro da imagem?</summary>
    private static bool Contrasts(WallpaperColors colors, bool light, double dim, double glass, string? style)
    {
        var b = light ? colors.LightBase : colors.Base;
        var (panel, _) = Panels(b, light);
        var (ink, ink2) = Inks(b, light);
        string[] inks = style == ThemeCatalog.Terminal ? [ink2, WallpaperStyle.Phosphor(light ? colors.LightAccent : colors.Accent, ink)] : [ink2];
        return new[] { colors.Shadow, colors.Highlight }.All(level =>
        {
            var gray = Mix(Gray(level), light ? "#FFFFFF" : "#000000", dim);
            return new[] { b, panel }.All(p => inks.All(i => ThemeColors.Contrast(i, Mix(gray, p, glass)) >= AutoContrast));
        });
    }

    private static (string Panel, string Raised) Panels(string b, bool light) =>
        light ? (Mix(b, "#FFFFFF", 0.75), Mix(b, "#FFFFFF", 0.25)) : (Mix(b, "#FFFFFF", 0.06), Mix(b, "#FFFFFF", 0.12));

    private static (string Ink, string Ink2) Inks(string b, bool light)
    {
        if (!light)
        {
            return (Mix(b, "#FFFFFF", 0.95), Mix(b, "#FFFFFF", 0.76));
        }

        var tint = Oklch.From(b);
        return (new Oklch(0.2, Math.Min(tint.C * 1.5, 0.03), tint.H).ToHex(), new Oklch(0.36, Math.Min(tint.C * 1.5, 0.03), tint.H).ToHex());
    }

    /// <summary>Preto ou branco, o que se lê melhor sobre a cor.</summary>
    internal static string InkOn(string color) =>
        ThemeColors.Contrast(color, "#0F1115") >= ThemeColors.Contrast(color, "#FFFFFF") ? "#0F1115" : "#FFFFFF";

    /// <summary>
    /// O destaque precisa aparecer sobre os painéis: clareia (ou escurece, no claro) até ter contraste 4,5:1 com o mais
    /// próximo dele, guardando o matiz. Uma cor que já serve não muda.
    /// </summary>
    private static string Readable(Oklch color, string b, bool light)
    {
        var (_, raised) = Panels(b, light);
        var c = color;
        while (ThemeColors.Contrast(c.ToHex(), raised) < BodyContrast && c.L is > 0.05 and < 0.98)
        {
            c = c with { L = c.L + (light ? -0.01 : 0.01) };
        }

        return c.ToHex();
    }

    private static (int Bin, double Hue)? Peak(double[] bins, double? awayFrom)
    {
        var best = -1;
        for (var i = 0; i < Bins; i++)
        {
            if ((awayFrom is not { } hue || Oklch.HueDistance((i + 0.5) * 360 / Bins, hue) >= 45) && bins[i] > 0 && (best < 0 || Around(bins, i) > Around(bins, best)))
            {
                best = i;
            }
        }

        return best < 0 ? null : (best, (best + 0.5) * 360 / Bins);
    }

    /// <summary>Soma cada faixa de matiz com as vizinhas, para um tom espalhado vencer um pico isolado.</summary>
    private static double Around(double[] bins, int i) => bins[i] + (0.5 * (bins[(i + Bins - 1) % Bins] + bins[(i + 1) % Bins]));

    private static double Share(double[] bins, double hue) =>
        Enumerable.Range(0, Bins).Where(i => Oklch.HueDistance((i + 0.5) * 360 / Bins, hue) <= 20).Sum(i => bins[i]);

    private static double Percentile(int[] levels, double count, double at)
    {
        double seen = 0;
        for (var i = 0; i < levels.Length; i++)
        {
            seen += levels[i];
            if (seen >= count * at)
            {
                return Math.Round(i / 255.0, 3);
            }
        }

        return 1;
    }

    private static double Luminance(byte r, byte g, byte b)
    {
        static double Channel(byte v) => v <= 10 ? v / 255.0 / 12.92 : Math.Pow(((v / 255.0) + 0.055) / 1.055, 2.4);
        return (0.2126 * Channel(r)) + (0.7152 * Channel(g)) + (0.0722 * Channel(b));
    }

    /// <summary>O cinza com essa luminância.</summary>
    private static string Gray(double luminance)
    {
        var v = luminance <= 0.0031308 ? luminance * 12.92 : (1.055 * Math.Pow(luminance, 1 / 2.4)) - 0.055;
        var b = (byte)Math.Clamp(Math.Round(v * 255), 0, 255);
        return ThemeColors.ToHex(b, b, b);
    }

    private static string Mix(string a, string b, double t) => ThemeColors.Mix(a, b, t);

    private static string Alpha(string hex, double alpha) => ThemeColors.WithAlpha(hex, alpha);
}
