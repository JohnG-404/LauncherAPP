using LauncherApp.Core.Text;

namespace LauncherApp.Core.Themes;

/// <summary>O jeito da imagem, para escolher o estilo: claridade e intensidade médias (<see cref="Oklch"/>), parte em cores acesas e o matiz do destaque.</summary>
public readonly record struct WallpaperLook(double Lightness, double Chroma, double Neon, double AccentHue);

/// <summary>
/// O estilo do tema do Wallpaper Engine: o desenho dos cards e as letras de um dos temas fixos, com as cores do papel de
/// parede. Sai das etiquetas da Oficina e do título e, sem pista neles, da própria imagem.
/// </summary>
public static class WallpaperStyle
{
    /// <summary>Os que podem ser escolhidos à mão; o primeiro é o de vidro, próprio do papel de parede.</summary>
    public static IReadOnlyList<string> All { get; } =
        [ThemeCatalog.Wallpaper, ThemeCatalog.Locadora, ThemeCatalog.Fliperama, ThemeCatalog.Terminal, ThemeCatalog.Nave, ThemeCatalog.Caderno];

    /// <summary>Palavras inteiras, como SearchText as separa ("Sci-Fi" vira "sci" e "fi"). A ordem decide quando há mais de uma pista.</summary>
    private static readonly (string Style, string[] Words)[] Clues =
    [
        (ThemeCatalog.Terminal, ["terminal", "matrix", "hacker", "hacking", "ascii", "linux", "programmer", "programming"]),
        (ThemeCatalog.Fliperama, ["pixel", "pixelart", "8bit", "16bit", "bit", "arcade", "neon", "synthwave", "vaporwave", "outrun", "fliperama"]),
        (ThemeCatalog.Locadora, ["vhs", "cassette", "retro", "vinyl", "80s", "90s", "locadora"]),
        (ThemeCatalog.Nave, ["cyberpunk", "sci", "scifi", "technology", "spaceship", "space", "galaxy", "cosmos", "mecha", "hud", "futuristic", "espaco"]),
        (ThemeCatalog.Caderno, ["manga", "sketch", "sketchbook", "notebook", "doodle", "paper", "lineart", "caderno"]),
    ];

    public static bool Exists(string? id) => id is not null && All.Contains(id);

    public static string Pick(string? words, WallpaperLook look)
    {
        if (!string.IsNullOrWhiteSpace(words))
        {
            var found = SearchText.Words(words);
            foreach (var (style, clues) in Clues)
            {
                if (clues.Any(found.Contains))
                {
                    return style;
                }
            }
        }

        // Página de mangá ou desenho a lápis: clara e quase sem cor.
        if (look is { Lightness: > 0.7, Chroma: < 0.02 })
        {
            return ThemeCatalog.Caderno;
        }

        // Luzes acesas no escuro: frias lembram um painel de nave, quentes um fliperama.
        if (look is { Lightness: < 0.42, Neon: > 0.06 })
        {
            return look.AccentHue is > 140 and < 285 ? ThemeCatalog.Nave : ThemeCatalog.Fliperama;
        }

        return ThemeCatalog.Wallpaper;
    }

    /// <summary>No Terminal a letra tem a cor do destaque, puxada para a do texto comum: sobre o vidro ela sozinha não se lê.</summary>
    internal static string Phosphor(string accent, string ink) => ThemeColors.Mix(accent, ink, 0.45);

    /// <summary>
    /// Cada desenho usa as mesmas peças de um jeito: o CoverLabel é um painel no de vidro, o contorno na Nave e uma
    /// etiqueta de papel na Locadora. Aqui as cores do papel de parede vão para o lugar certo de cada um.
    /// </summary>
    internal static void Adjust(Dictionary<string, string> p, string? style, string b, string accent, string second, bool light)
    {
        string Mix(string x, string y, double t) => ThemeColors.Mix(x, y, t);
        string Alpha(string x, double a) => ThemeColors.WithAlpha(x, a);
        void Set(params (string Key, string Value)[] values)
        {
            foreach (var (key, value) in values)
            {
                p[key] = value;
            }
        }

        var lift = light ? "#000000" : "#FFFFFF";
        switch (style)
        {
            case ThemeCatalog.Nave:
                Set(
                    ("RailBorder", Alpha(accent, 0.35)), ("Stroke", Alpha(accent, 0.45)), ("ShelfLine", Alpha(accent, 0.35)), ("Texture", Alpha(accent, 0.045)),
                    ("ShelfTitleInk", accent), ("SearchBorder", accent), ("HeroFrame", accent), ("CoverLabel", Alpha(accent, 0.55)),
                    ("Select", second), ("Ledge", "#00000000"), ("LedgeFront", "#00000000"), ("MenuBorder", accent));
                break;
            case ThemeCatalog.Fliperama:
                var marquee = Mix(b, accent, light ? 0.8 : 0.35);
                Set(
                    ("RailEdge", accent), ("Stroke", Alpha(accent, 0.6)), ("SearchBorder", accent), ("HeroFrame", accent), ("Texture", light ? "#0F000000" : "#29000000"),
                    ("CoverBody", Mix(b, lift, light ? 0.25 : 0.6)), ("CoverLabel", marquee), ("CoverLabelInk", WallpaperTheme.InkOn(marquee)),
                    ("Select", Oklch.From(second) is { L: < 0.7 } dim ? (dim with { L = 0.75 }).ToHex() : second), // o nome do escolhido é sempre escuro
                    ("Ledge", Mix(b, accent, 0.25)), ("LedgeFront", Mix(b, accent, 0.25)), ("MenuBorder", accent));
                break;
            case ThemeCatalog.Terminal:
                var phosphor = Phosphor(accent, p["Ink"]);
                Set(
                    ("Ink", phosphor), ("Stroke", Alpha(accent, 0.5)), ("ShelfLine", Alpha(accent, 0.5)), ("Texture", Alpha(accent, 0.035)), ("ShelfTitleInk", phosphor),
                    ("SearchInk", phosphor), ("SearchBorder", Alpha(accent, 0.5)), ("HeroFrame", Alpha(accent, 0.5)), ("CoverBody", Alpha(b, 0.9)),
                    ("CoverLabel", accent), ("CoverLabelInk", WallpaperTheme.InkOn(accent)), ("Ledge", "#00000000"), ("LedgeFront", "#00000000"), ("LedgeInk", phosphor),
                    ("MenuInk", phosphor), ("MenuBorder", accent));
                break;
            case ThemeCatalog.Caderno:
                var paper = light ? "#FFFFFF" : Mix("#FAF8F2", b, 0.04);
                var note = Oklch.From(accent) with { L = 0.9, C = 0.09 };
                Set(
                    ("CoverBody", paper), ("CoverLabel", paper), ("CoverLabelInk", "#1F2A44"), ("Sticker", note.ToHex()), ("ShelfTitleBg", note.ToHex()), ("ShelfTitleInk", "#1F2A44"),
                    ("Select", second), ("HeroFrame", Alpha("#FFFFFF", 0.6)), ("Ledge", "#00000000"), ("LedgeFront", "#00000000"));
                break;
            case ThemeCatalog.Locadora:
                Set(
                    ("RailEdge", accent), ("Texture", light ? "#0D000000" : "#1F000000"), ("HeroFrame", accent), ("CoverBody", "#0C0C0E"), ("CoverLabel", "#FFFDF0"), ("CoverLabelInk", "#101010"),
                    ("Ledge", Mix("#E0B076", accent, 0.2)), ("LedgeFront", Mix("#A87440", b, 0.3)), ("LedgeInk", light ? "#101010" : "#FFFFFF"));
                break;
        }
    }
}
