namespace LauncherApp.Core.Themes;

/// <summary>Como a cor de destaque é escolhida (tela Personalizar).</summary>
public enum AccentMode
{
    /// <summary>Cada tema usa a cor que nasceu com ele.</summary>
    Original,

    /// <summary>A mesma cor em todos os temas.</summary>
    One,

    /// <summary>Uma cor por tema; o que não foi escolhido fica com a original.</summary>
    Each,
}

/// <summary>Um tema: identificador, cor de destaque original e a paleta, já com a cor do usuário aplicada.</summary>
public sealed record ThemeInfo(string Id, string Accent, bool IsLight);

/// <summary>
/// Os sete temas e as cores de cada um. A cor de destaque escolhida pelo usuário
/// substitui a "cor assinatura" do tema e as cores derivadas dela (no Terminal, a paleta inteira).
/// </summary>
public static class ThemeCatalog
{
    public const string Neutro = "neutro";
    public const string Claro = "claro";
    public const string Locadora = "locadora";
    public const string Fliperama = "fliperama";
    public const string Terminal = "terminal";
    public const string Nave = "nave";
    public const string Caderno = "caderno";

    /// <summary>Tema do Wallpaper Engine (cores tiradas do papel de parede). Fica fora de <see cref="All"/>: não é um tema fixo.</summary>
    public const string Wallpaper = "wallpaper";

    public static IReadOnlyList<ThemeInfo> All { get; } =
    [
        new(Neutro, "#FFD23F", false),
        new(Claro, "#0B5FCC", true),
        new(Locadora, "#FFD23F", false),
        new(Fliperama, "#FF2E88", false),
        new(Terminal, "#FFB000", false),
        new(Nave, "#3EE6E0", false),
        new(Caderno, "#2B4C9B", true),
    ];

    /// <summary>Fundo onde a cor de destaque aparece como texto ou borda; usado no aviso de contraste.</summary>
    private static readonly Dictionary<string, string> ContrastSurface = new()
    {
        [Neutro] = "#30343C",
        [Claro] = "#EDF0F3",
        [Fliperama] = "#22063F",
        [Nave] = "#06202A",
        [Caderno] = "#FFFFFF",
        [Locadora] = "#0E1F4D",
        [Terminal] = "#000000",
    };

    public static bool Exists(string? id) => id is not null && All.Any(t => t.Id == id);

    public static string OriginalAccent(string id) => All.FirstOrDefault(t => t.Id == id)?.Accent ?? All[0].Accent;

    /// <summary>A cor de destaque que vale para um tema, conforme o modo escolhido.</summary>
    public static string AccentFor(string id, AccentMode mode, string? one, IReadOnlyDictionary<string, string>? each) => mode switch
    {
        AccentMode.One when ThemeColors.IsHex(one) => one!.ToUpperInvariant(),
        AccentMode.Each when each is not null && each.TryGetValue(id, out var c) && ThemeColors.IsHex(c) => c.ToUpperInvariant(),
        _ => OriginalAccent(id),
    };

    /// <summary>Temas onde a cor fica ilegível (contraste menor que 3:1 com o fundo onde ela aparece).</summary>
    public static IReadOnlyList<string> LowContrast(AccentMode mode, string? one, IReadOnlyDictionary<string, string>? each) =>
        All.Where(t => mode != AccentMode.Original)
            .Where(t => AccentFor(t.Id, mode, one, each) is var c && c != t.Accent && ThemeColors.Contrast(c, ContrastSurface[t.Id]) < 3)
            .Select(t => t.Id)
            .ToList();

    /// <summary>
    /// Paleta do tema com a cor de destaque aplicada. Chaves sem o prefixo "Theme.".
    /// </summary>
    public static IReadOnlyDictionary<string, string> Palette(string id, string? accent = null)
    {
        var c = ThemeColors.IsHex(accent) ? accent!.ToUpperInvariant() : OriginalAccent(id);
        return id switch
        {
            Locadora => new Dictionary<string, string>
            {
                ["Bg"] = "#1D4AA8", ["Rail"] = "#0E2560", ["RailBorder"] = "#0E2560", ["RailEdge"] = c,
                ["Surface"] = "#2A5ABF", ["Surface2"] = "#376AD2", ["Stroke"] = "#0E1F4D", ["ShelfLine"] = "#00000000",
                ["Ink"] = "#FFFFFF", ["Ink2"] = "#D5E0F8", ["Accent"] = c, ["OnAccent"] = ThemeColors.InkOn(c, "#0E1F4D"),
                ["Select"] = c, ["Danger"] = "#E63946", ["Texture"] = "#29000000",
                ["ShelfTitleInk"] = "#FFFFFF", ["ShelfTitleBg"] = "#00000000",
                ["StatusBg"] = "#00000000",
                ["SearchBg"] = "#FFFFFF", ["SearchInk"] = "#0E1F4D", ["SearchBorder"] = "#0E1F4D",
                ["HeroInk"] = "#FFFFFF", ["HeroOverlay"] = "#00000000", ["HeroFrame"] = c,
                ["CoverBody"] = "#0C0C0E", ["CoverLabel"] = "#FFFDF0", ["CoverLabelInk"] = "#101010", ["Sticker"] = "#E63946",
                ["Ledge"] = "#E0B076", ["LedgeFront"] = "#B07A41", ["LedgeInk"] = "#101010",
                ["MenuBg"] = "#FFFFFF", ["MenuInk"] = "#0E1F4D", ["MenuBorder"] = "#0E1F4D",
            },
            Fliperama => new Dictionary<string, string>
            {
                ["Bg"] = "#22063F", ["Rail"] = "#16042B", ["RailBorder"] = "#16042B", ["RailEdge"] = c,
                ["Surface"] = "#3A1663", ["Surface2"] = "#4B2080", ["Stroke"] = c, ["ShelfLine"] = "#73FFD400",
                ["Ink"] = "#FFF6E5", ["Ink2"] = "#D7C4F0", ["Accent"] = "#FFD400", ["OnAccent"] = "#1A0830",
                ["Select"] = "#FFD400", ["Danger"] = "#FF6B8A", ["Texture"] = "#29000000",
                ["ShelfTitleInk"] = "#FFE9A0", ["ShelfTitleBg"] = "#00000000",
                ["StatusBg"] = "#00000000",
                ["SearchBg"] = "#120A22", ["SearchInk"] = "#FFF6E5", ["SearchBorder"] = c,
                ["HeroInk"] = "#FFF6E5", ["HeroOverlay"] = "#33000000", ["HeroFrame"] = c,
                ["CoverBody"] = "#A9A6B8", ["CoverLabel"] = "#3B1A66", ["CoverLabelInk"] = "#FFE9A0", ["Sticker"] = c,
                ["Ledge"] = "#3A0F63", ["LedgeFront"] = "#3A0F63", ["LedgeInk"] = "#FFF6E5",
                ["MenuBg"] = "#120A22", ["MenuInk"] = "#FFF6E5", ["MenuBorder"] = "#FFD400",
            },
            Terminal => new Dictionary<string, string>
            {
                ["Bg"] = ThemeColors.Mix(c, "#000000", 0.89), ["Rail"] = ThemeColors.Mix(c, "#000000", 0.89), ["RailBorder"] = ThemeColors.Mix(c, "#000000", 0.52),
                ["RailEdge"] = "#00000000", ["Surface"] = ThemeColors.Mix(c, "#000000", 0.84), ["Surface2"] = ThemeColors.Mix(c, "#000000", 0.77),
                ["Stroke"] = ThemeColors.Mix(c, "#000000", 0.52), ["ShelfLine"] = ThemeColors.Mix(c, "#000000", 0.52),
                ["Ink"] = c, ["Ink2"] = ThemeColors.Mix(c, "#000000", 0.21), ["Accent"] = c, ["OnAccent"] = ThemeColors.Mix(c, "#000000", 0.89),
                ["Select"] = c, ["Danger"] = "#FF7A45", ["Texture"] = ThemeColors.WithAlpha(c, 0.035),
                ["ShelfTitleInk"] = c, ["ShelfTitleBg"] = ThemeColors.Mix(c, "#000000", 0.89),
                ["StatusBg"] = "#00000000",
                ["SearchBg"] = "#00000000", ["SearchInk"] = c, ["SearchBorder"] = ThemeColors.Mix(c, "#000000", 0.52),
                ["HeroInk"] = c, ["HeroOverlay"] = ThemeColors.WithAlpha(ThemeColors.Mix(c, "#000000", 0.89), 0.88), ["HeroFrame"] = ThemeColors.Mix(c, "#000000", 0.52),
                ["CoverBody"] = ThemeColors.Mix(c, "#000000", 0.89), ["CoverLabel"] = c, ["CoverLabelInk"] = ThemeColors.Mix(c, "#000000", 0.89), ["Sticker"] = c,
                ["Ledge"] = "#00000000", ["LedgeFront"] = "#00000000", ["LedgeInk"] = c,
                ["MenuBg"] = ThemeColors.Mix(c, "#000000", 0.89), ["MenuInk"] = c, ["MenuBorder"] = c,
            },
            Nave => new Dictionary<string, string>
            {
                ["Bg"] = "#06202A", ["Rail"] = "#041820", ["RailBorder"] = ThemeColors.WithAlpha(c, 0.35), ["RailEdge"] = "#00000000",
                ["Surface"] = "#0A2E3B", ["Surface2"] = "#0F3E4F", ["Stroke"] = ThemeColors.WithAlpha(c, 0.45), ["ShelfLine"] = ThemeColors.WithAlpha(c, 0.35),
                ["Ink"] = "#DFFBFF", ["Ink2"] = ThemeColors.Mix(c, "#B8C4C8", 0.55), ["Accent"] = "#FF6B35", ["OnAccent"] = "#06202A",
                ["Select"] = "#FF6B35", ["Danger"] = "#FF8A65", ["Texture"] = ThemeColors.WithAlpha(c, 0.045),
                ["ShelfTitleInk"] = c, ["ShelfTitleBg"] = "#00000000",
                ["StatusBg"] = "#00000000",
                ["SearchBg"] = ThemeColors.WithAlpha(c, 0.06), ["SearchInk"] = "#DFFBFF", ["SearchBorder"] = c,
                ["HeroInk"] = "#DFFBFF", ["HeroOverlay"] = "#4D06202A", ["HeroFrame"] = c,
                ["CoverBody"] = "#0A2E3B", ["CoverLabel"] = ThemeColors.WithAlpha(c, 0.55), ["CoverLabelInk"] = "#DFFBFF", ["Sticker"] = "#FF6B35",
                ["Ledge"] = "#00000000", ["LedgeFront"] = "#00000000", ["LedgeInk"] = "#DFFBFF",
                ["MenuBg"] = "#0A2E3B", ["MenuInk"] = "#DFFBFF", ["MenuBorder"] = c,
            },
            Caderno => new Dictionary<string, string>
            {
                ["Bg"] = "#F3F6FB", ["Rail"] = "#E8EDF6", ["RailBorder"] = "#D9E5F4", ["RailEdge"] = "#00000000",
                ["Surface"] = "#FFFFFF", ["Surface2"] = "#E4EBF6", ["Stroke"] = "#1F2A44", ["ShelfLine"] = "#00000000",
                ["Ink"] = "#1F2A44", ["Ink2"] = "#4A5675", ["Accent"] = c, ["OnAccent"] = ThemeColors.InkOn(c, "#1F2A44"),
                ["Select"] = "#E5484D", ["Danger"] = "#C62828", ["Texture"] = "#D5DFEE",
                ["ShelfTitleInk"] = "#1F2A44", ["ShelfTitleBg"] = "#FFE96B",
                ["StatusBg"] = "#00000000",
                ["SearchBg"] = "#00000000", ["SearchInk"] = "#1F2A44", ["SearchBorder"] = "#1F2A44",
                ["HeroInk"] = "#1F2A44", ["HeroOverlay"] = "#E6F3F6FB", ["HeroFrame"] = "#1F2A44",
                ["CoverBody"] = "#FFFFFF", ["CoverLabel"] = "#FFFFFF", ["CoverLabelInk"] = "#1F2A44", ["Sticker"] = "#FFF176",
                ["Ledge"] = "#00000000", ["LedgeFront"] = "#00000000", ["LedgeInk"] = "#1F2A44",
                ["MenuBg"] = "#FFF59D", ["MenuInk"] = "#1F2A44", ["MenuBorder"] = "#1F2A44",
            },
            Claro => new Dictionary<string, string>
            {
                ["Bg"] = "#EDF0F3", ["Rail"] = "#DCE2E8", ["RailBorder"] = "#DCE2E8", ["RailEdge"] = "#00000000",
                ["Surface"] = "#FFFFFF", ["Surface2"] = "#CFE0F7", ["Stroke"] = "#C5CED8", ["ShelfLine"] = "#00000000",
                ["Ink"] = "#17212B", ["Ink2"] = "#51606E", ["Accent"] = c, ["OnAccent"] = ThemeColors.InkOn(c, "#17212B"),
                ["Select"] = c, ["Danger"] = "#B3261E", ["Texture"] = "#00000000",
                ["ShelfTitleInk"] = "#17212B", ["ShelfTitleBg"] = "#00000000",
                ["StatusBg"] = "#00000000",
                ["SearchBg"] = "#FFFFFF", ["SearchInk"] = "#17212B", ["SearchBorder"] = "#FFFFFF",
                ["HeroInk"] = "#FFFFFF", ["HeroOverlay"] = "#00000000", ["HeroFrame"] = "#00000000",
                ["CoverBody"] = "#FFFFFF", ["CoverLabel"] = "#FFFFFF", ["CoverLabelInk"] = "#17212B", ["Sticker"] = c,
                ["Ledge"] = "#AEBAC7", ["LedgeFront"] = "#CBD4DD", ["LedgeInk"] = "#17212B",
                ["MenuBg"] = "#FFFFFF", ["MenuInk"] = "#17212B", ["MenuBorder"] = "#C5CED8",
            },
            _ => new Dictionary<string, string>
            {
                ["Bg"] = "#30343C", ["Rail"] = "#1E2126", ["RailBorder"] = "#1E2126", ["RailEdge"] = "#00000000",
                ["Surface"] = "#3B404A", ["Surface2"] = "#474D58", ["Stroke"] = "#565D69", ["ShelfLine"] = "#4A505B",
                ["Ink"] = "#F4F5F7", ["Ink2"] = "#B9BEC8", ["Accent"] = c, ["OnAccent"] = ThemeColors.InkOn(c, "#0F1115"),
                ["Select"] = c, ["Danger"] = "#FF8A8A", ["Texture"] = "#00000000",
                ["ShelfTitleInk"] = "#F4F5F7", ["ShelfTitleBg"] = "#00000000",
                ["StatusBg"] = "#00000000",
                ["SearchBg"] = "#1E2126", ["SearchInk"] = "#F4F5F7", ["SearchBorder"] = "#1E2126",
                ["HeroInk"] = "#FFFFFF", ["HeroOverlay"] = "#00000000", ["HeroFrame"] = "#00000000",
                ["CoverBody"] = "#1E2126", ["CoverLabel"] = "#454A54", ["CoverLabelInk"] = "#F4F5F7", ["Sticker"] = c,
                ["Ledge"] = "#626873", ["LedgeFront"] = "#454A54", ["LedgeInk"] = "#F4F5F7",
                ["MenuBg"] = "#1E2126", ["MenuInk"] = "#F4F5F7", ["MenuBorder"] = "#474D58",
            },
        };
    }
}
