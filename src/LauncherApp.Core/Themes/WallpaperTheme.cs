namespace LauncherApp.Core.Themes;

/// <summary>As duas cores tiradas de um papel de parede: a base (escura, para os painéis) e o destaque.</summary>
public sealed record WallpaperColors(string Base, string Accent)
{
    /// <summary>Antes de ler o papel de parede: um azul-escuro neutro.</summary>
    public static WallpaperColors Fallback { get; } = new("#141821", "#8AB4F8");
}

/// <summary>
/// Tema do Wallpaper Engine: separado dos temas fixos. O papel de parede fica atrás da janela inteira e
/// os painéis viram vidro escuro tingido com a cor dele; o destaque sai da cor mais viva da imagem
/// (ou da cor-tema que o autor escolheu no project.json).
/// </summary>
public static class WallpaperTheme
{
    /// <summary>Lê as cores de uma imagem BGRA (32 bits). Amostra no máximo uns 20 mil pixels.</summary>
    public static WallpaperColors Extract(ReadOnlySpan<byte> bgra, int width, int height, string? schemeColor = null)
    {
        if (width <= 0 || height <= 0 || bgra.Length < width * height * 4)
        {
            return ThemeColors.IsHex(schemeColor) ? FromAccent(schemeColor!) : WallpaperColors.Fallback;
        }

        var step = Math.Max(1, (int)Math.Sqrt((double)width * height / 20000));
        double sumR = 0, sumG = 0, sumB = 0, count = 0;
        var bins = new double[36];
        var binR = new double[36];
        var binG = new double[36];
        var binB = new double[36];
        for (var y = 0; y < height; y += step)
        {
            for (var x = 0; x < width; x += step)
            {
                var i = ((y * width) + x) * 4;
                if (bgra[i + 3] < 128)
                {
                    continue;
                }

                double b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
                sumR += r;
                sumG += g;
                sumB += b;
                count++;

                var (h, s, v) = Hsv(r, g, b);
                if (s < 0.3 || v < 0.3)
                {
                    continue; // cinzas e sombras não viram destaque
                }

                var bin = (int)(h / 10) % 36;
                var weight = s * s * v;
                bins[bin] += weight;
                binR[bin] += r * weight;
                binG[bin] += g * weight;
                binB[bin] += b * weight;
            }
        }

        if (count == 0)
        {
            return WallpaperColors.Fallback;
        }

        var average = ThemeColors.ToHex(Byte(sumR / count), Byte(sumG / count), Byte(sumB / count));

        string accent;
        if (ThemeColors.IsHex(schemeColor) && Hsv(schemeColor!).S > 0.2)
        {
            accent = schemeColor!.ToUpperInvariant();
        }
        else
        {
            // Soma cada faixa de matiz com as vizinhas, para um tom espalhado vencer um pico isolado.
            var best = -1;
            var bestScore = 0.0;
            for (var i = 0; i < 36; i++)
            {
                var score = bins[i] + (0.5 * (bins[(i + 35) % 36] + bins[(i + 1) % 36]));
                if (score > bestScore)
                {
                    bestScore = score;
                    best = i;
                }
            }

            // Pouca cor viva (foto em preto e branco, por exemplo): fica o azul padrão.
            accent = best < 0 || bestScore < count * 0.01
                ? WallpaperColors.Fallback.Accent
                : ThemeColors.ToHex(Byte(binR[best] / bins[best]), Byte(binG[best] / bins[best]), Byte(binB[best] / bins[best]));
        }

        return new WallpaperColors(BaseFrom(average), Readable(accent));
    }

    /// <summary>Só a cor do autor, sem imagem para ler.</summary>
    public static WallpaperColors FromAccent(string accent) => new(BaseFrom(ThemeColors.Mix(accent, "#000000", 0.6)), Readable(accent));

    /// <summary>
    /// Paleta do tema. <paramref name="glass"/> (0,2 a 0,95) é o quanto os painéis cobrem o papel de parede.
    /// Mesmas chaves dos temas fixos.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Palette(WallpaperColors colors, string? accent = null, double glass = 0.6)
    {
        var c = ThemeColors.IsHex(accent) ? accent!.ToUpperInvariant() : colors.Accent;
        var b = colors.Base;
        glass = Math.Clamp(glass, 0.2, 0.95);
        var panel = ThemeColors.Mix(b, "#FFFFFF", 0.06);
        var raised = ThemeColors.Mix(b, "#FFFFFF", 0.12);
        var ink = ThemeColors.Mix(b, "#FFFFFF", 0.94);
        var ink2 = ThemeColors.Mix(b, "#FFFFFF", 0.7);
        return new Dictionary<string, string>
        {
            ["Bg"] = "#00000000", // o papel de parede aparece
            ["Rail"] = ThemeColors.WithAlpha(b, Math.Min(0.95, glass + 0.1)),
            ["RailBorder"] = ThemeColors.WithAlpha("#FFFFFF", 0.08),
            ["RailEdge"] = "#00000000",
            ["Surface"] = ThemeColors.WithAlpha(panel, glass),
            ["Surface2"] = ThemeColors.WithAlpha(raised, Math.Min(0.95, glass + 0.1)),
            ["Stroke"] = ThemeColors.WithAlpha("#FFFFFF", 0.14),
            ["ShelfLine"] = ThemeColors.WithAlpha("#FFFFFF", 0.12),
            ["Ink"] = ink,
            ["Ink2"] = ink2,
            ["Accent"] = c,
            ["OnAccent"] = ThemeColors.InkOn(c, "#0F1115"),
            ["Select"] = c,
            ["Danger"] = "#FF7B7B",
            ["Texture"] = "#00000000",
            ["ShelfTitleInk"] = ink,
            ["ShelfTitleBg"] = ThemeColors.WithAlpha(b, glass),
            // O texto do escaneamento fica direto sobre o papel de parede: com imagem clara ele sumia.
            ["StatusBg"] = ThemeColors.WithAlpha(b, Math.Max(0.85, glass)),
            ["SearchBg"] = ThemeColors.WithAlpha(panel, glass),
            ["SearchInk"] = ink,
            ["SearchBorder"] = ThemeColors.WithAlpha("#FFFFFF", 0.18),
            ["HeroInk"] = "#FFFFFF",
            ["HeroOverlay"] = "#00000000", // a arte do item cobre o papel de parede
            ["HeroFrame"] = ThemeColors.WithAlpha("#FFFFFF", 0.14),
            ["CoverBody"] = ThemeColors.WithAlpha(panel, Math.Min(0.95, glass + 0.2)),
            ["CoverLabel"] = ThemeColors.WithAlpha(panel, Math.Min(0.95, glass + 0.2)),
            ["CoverLabelInk"] = ink,
            ["Sticker"] = c,
            ["Ledge"] = ThemeColors.WithAlpha("#FFFFFF", 0.3),
            ["LedgeFront"] = ThemeColors.WithAlpha(panel, Math.Min(0.95, glass + 0.2)),
            ["LedgeInk"] = ink,
            ["MenuBg"] = panel, // menus e listas abrem fora da janela: precisam ser opacos
            ["MenuInk"] = ink,
            ["MenuBorder"] = ThemeColors.Mix(b, "#FFFFFF", 0.22),
        };
    }

    /// <summary>A base é a cor média da imagem, escurecida até o texto branco ficar legível por cima.</summary>
    private static string BaseFrom(string average)
    {
        var (h, s, _) = Hsv(average);
        return FromHsv(h, Math.Min(s, 0.55), 0.14);
    }

    /// <summary>O destaque precisa aparecer sobre os painéis escuros: clareia até ter contraste 4,5:1.</summary>
    private static string Readable(string accent)
    {
        if (ThemeColors.Contrast(accent, "#16171B") >= 4.5)
        {
            return accent.ToUpperInvariant();
        }

        var (h, s, v) = Hsv(accent);
        var c = FromHsv(h, s, Math.Max(v, 0.75));
        for (var i = 0; i < 10 && ThemeColors.Contrast(c, "#16171B") < 4.5; i++)
        {
            c = ThemeColors.Mix(c, "#FFFFFF", 0.15);
        }

        return c;
    }

    private static (double H, double S, double V) Hsv(string hex)
    {
        var (_, r, g, b) = ThemeColors.Parse(hex);
        return Hsv(r, g, b);
    }

    private static (double H, double S, double V) Hsv(double r, double g, double b)
    {
        r /= 255;
        g /= 255;
        b /= 255;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var d = max - min;
        double h = 0;
        if (d > 0)
        {
            h = max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * (((b - r) / d) + 2) : 60 * (((r - g) / d) + 4);
        }

        if (h < 0)
        {
            h += 360;
        }

        return (h, max == 0 ? 0 : d / max, max);
    }

    private static string FromHsv(double h, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs((h / 60 % 2) - 1));
        var m = v - c;
        var (r, g, b) = (h % 360) switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return ThemeColors.ToHex(Byte((r + m) * 255), Byte((g + m) * 255), Byte((b + m) * 255));
    }

    private static byte Byte(double v) => (byte)Math.Clamp(Math.Round(v), 0, 255);
}
