namespace LauncherApp.Core.Themes;

/// <summary>Grupos do editor detalhado (Personalizar > Detalhes), na ordem da tela.</summary>
public enum TokenGroup
{
    General,
    Rail,
    Top,
    Buttons,
    Inputs,
    Hero,
    Shelves,
    Covers,
    Panels,
}

/// <summary>
/// Uma cor editável do tema. <see cref="Default"/> calcula a cor quando o usuário não escolheu uma:
/// as cores básicas vêm da paleta do tema; as de cada peça (botão, painel, lateral...) herdam de uma básica,
/// então mudar "Destaque" muda tudo o que segue o destaque, menos o que foi trocado à mão.
/// </summary>
public sealed record ThemeToken(string Key, TokenGroup Group, string? InheritsFrom, Func<IReadOnlyDictionary<string, string>, string> Default);

/// <summary>Todas as cores que o usuário pode trocar em cada tema, e a conta da paleta final.</summary>
public static class ThemeTokens
{
    public static IReadOnlyList<ThemeToken> All { get; } = Build();

    private static readonly HashSet<string> Keys = All.Select(t => t.Key).ToHashSet();

    public static bool Exists(string? key) => key is not null && Keys.Contains(key);

    /// <summary>
    /// Paleta final de um tema: paleta do catálogo (com a cor de destaque), as cores escolhidas pelo usuário
    /// e as cores de cada peça calculadas a partir delas. Chaves sem o prefixo "Theme.".
    /// </summary>
    public static IReadOnlyDictionary<string, string> Resolve(string themeId, string? accent = null, IReadOnlyDictionary<string, string>? overrides = null) =>
        Resolve(ThemeCatalog.Palette(themeId, accent), overrides);

    /// <summary>
    /// O mesmo, a partir de uma paleta básica qualquer (com as chaves de <see cref="ThemeCatalog.Palette"/>),
    /// para temas que não estão no catálogo, como o que segue o papel de parede.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Resolve(IReadOnlyDictionary<string, string> palette, IReadOnlyDictionary<string, string>? overrides)
    {
        var resolved = new Dictionary<string, string>(palette);
        foreach (var token in All)
        {
            resolved[token.Key] = overrides is not null && overrides.TryGetValue(token.Key, out var hex) && ThemeColors.IsHex(hex)
                ? hex.ToUpperInvariant()
                : token.Default(resolved);
        }

        return resolved;
    }

    /// <summary>Só as escolhas válidas (chave conhecida, cor em hex), em maiúsculas.</summary>
    public static Dictionary<string, string> Clean(IReadOnlyDictionary<string, string>? overrides) =>
        overrides is null ? []
        : overrides.Where(kv => Exists(kv.Key) && ThemeColors.IsHex(kv.Value))
            .ToDictionary(kv => kv.Key, kv => kv.Value.ToUpperInvariant());

    /// <summary>Texto claro pede botão escuro atrás dele: a vitrine mostra a arte do jogo, que pode ser de qualquer cor.</summary>
    private static bool IsLight(string ink) => ThemeColors.Contrast(ink, "#000000") > ThemeColors.Contrast(ink, "#FFFFFF");

    private static List<ThemeToken> Build()
    {
        var list = new List<ThemeToken>();

        // A ordem importa: uma cor só pode herdar de outra que já veio antes.
        void Base(TokenGroup g, string key) => list.Add(new(key, g, null, p => p[key]));
        void From(TokenGroup g, string key, string parent) => list.Add(new(key, g, parent, p => p[parent]));
        void Calc(TokenGroup g, string key, string parent, Func<string, string> f) => list.Add(new(key, g, parent, p => f(p[parent])));

        // Cores básicas
        Base(TokenGroup.General, "Bg");
        Base(TokenGroup.General, "Surface");
        Base(TokenGroup.General, "Surface2");
        Base(TokenGroup.General, "Stroke");
        Base(TokenGroup.General, "Ink");
        Base(TokenGroup.General, "Ink2");
        Base(TokenGroup.General, "Accent");
        Base(TokenGroup.General, "OnAccent");
        Base(TokenGroup.General, "Danger");
        Base(TokenGroup.General, "Texture");

        // Barra lateral
        Base(TokenGroup.Rail, "Rail");
        Base(TokenGroup.Rail, "RailBorder");
        Base(TokenGroup.Rail, "RailEdge");
        From(TokenGroup.Rail, "RailLogoBg", "Accent");
        From(TokenGroup.Rail, "RailLogoInk", "OnAccent");
        From(TokenGroup.Rail, "RailItemInk", "Ink2");
        From(TokenGroup.Rail, "RailItemHoverBg", "Surface");
        From(TokenGroup.Rail, "RailItemActiveBg", "Surface2");
        From(TokenGroup.Rail, "RailItemActiveInk", "Accent");

        // Topo: título da janela, busca, filtros
        From(TokenGroup.Top, "TitleBarBg", "Rail");
        From(TokenGroup.Top, "TopBg", "Bg");
        Base(TokenGroup.Top, "SearchBg");
        Base(TokenGroup.Top, "SearchInk");
        Base(TokenGroup.Top, "SearchBorder");
        From(TokenGroup.Top, "SearchFocusBorder", "Accent");
        From(TokenGroup.Top, "ChipBg", "TopBg");
        From(TokenGroup.Top, "ChipInk", "Ink");
        From(TokenGroup.Top, "ChipBorder", "Stroke");
        From(TokenGroup.Top, "ChipActiveBg", "Accent");
        From(TokenGroup.Top, "ChipActiveInk", "OnAccent");
        From(TokenGroup.Top, "StatusInk", "Ink2");
        Base(TokenGroup.Top, "StatusBg");

        // Botões (os do app inteiro: reescanear, adicionar, salvar...)
        From(TokenGroup.Buttons, "ButtonBg", "Surface");
        From(TokenGroup.Buttons, "ButtonHoverBg", "Surface2");
        From(TokenGroup.Buttons, "ButtonInk", "Ink");
        From(TokenGroup.Buttons, "ButtonBorder", "Stroke");
        From(TokenGroup.Buttons, "PrimaryButtonBg", "Accent");
        From(TokenGroup.Buttons, "PrimaryButtonInk", "OnAccent");

        // Campos, listas e caixas de seleção
        From(TokenGroup.Inputs, "InputBg", "Surface");
        From(TokenGroup.Inputs, "InputHoverBg", "Surface2");
        From(TokenGroup.Inputs, "InputInk", "Ink");
        From(TokenGroup.Inputs, "InputBorder", "Stroke");
        From(TokenGroup.Inputs, "DropdownBg", "Surface");
        From(TokenGroup.Inputs, "DropdownSelectedBg", "Accent");
        From(TokenGroup.Inputs, "DropdownSelectedInk", "OnAccent");
        From(TokenGroup.Inputs, "ToggleOn", "Accent");

        // Vitrine
        Base(TokenGroup.Hero, "HeroInk");
        Base(TokenGroup.Hero, "HeroOverlay");
        Base(TokenGroup.Hero, "HeroFrame");
        From(TokenGroup.Hero, "HeroBadgeBg", "Accent");
        From(TokenGroup.Hero, "HeroBadgeInk", "OnAccent");
        From(TokenGroup.Hero, "HeroPlayBg", "Accent");
        From(TokenGroup.Hero, "HeroPlayInk", "OnAccent");
        Calc(TokenGroup.Hero, "HeroButton", "HeroInk", c => IsLight(c) ? "#A6101216" : ThemeColors.WithAlpha(c, 0.12));
        Calc(TokenGroup.Hero, "HeroButtonBorder", "HeroInk", c => ThemeColors.WithAlpha(c, IsLight(c) ? 0.18 : 0.35));
        From(TokenGroup.Hero, "HeroButtonInk", "HeroInk");

        // Estantes
        From(TokenGroup.Shelves, "ShelvesBg", "Bg");
        Base(TokenGroup.Shelves, "ShelfTitleInk");
        Base(TokenGroup.Shelves, "ShelfTitleBg");
        From(TokenGroup.Shelves, "ShelfCountInk", "Ink2");
        Base(TokenGroup.Shelves, "ShelfLine");
        Base(TokenGroup.Shelves, "Ledge");
        Base(TokenGroup.Shelves, "LedgeFront");
        Base(TokenGroup.Shelves, "LedgeInk");

        // Capas
        Base(TokenGroup.Covers, "CoverBody");
        Base(TokenGroup.Covers, "CoverLabel");
        Base(TokenGroup.Covers, "CoverLabelInk");
        Base(TokenGroup.Covers, "Sticker");
        Base(TokenGroup.Covers, "Select");

        // Painéis fixos, avisos e menus
        From(TokenGroup.Panels, "PanelBg", "Surface");
        From(TokenGroup.Panels, "PanelBorder", "Stroke");
        From(TokenGroup.Panels, "NoticeBg", "Surface2");
        From(TokenGroup.Panels, "NoticeInk", "Ink");
        Base(TokenGroup.Panels, "MenuBg");
        Base(TokenGroup.Panels, "MenuInk");
        Base(TokenGroup.Panels, "MenuBorder");

        return list;
    }
}
