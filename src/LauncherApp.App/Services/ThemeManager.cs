using System.Windows;
using System.Windows.Media;
using LauncherApp.Core.Themes;

namespace LauncherApp.App.Services;

/// <summary>As quatro partes do app que podem ter tema próprio (tela Personalizar > Onde aplicar).</summary>
public enum ThemeRegion
{
    Lateral,
    Topo,
    Vitrine,
    Estantes,
}

/// <summary>Como o tema do Wallpaper Engine está agora: o que foi escolhido à mão ou calculado para o papel de parede.</summary>
/// <param name="Dim">Véu sobre a imagem, de 0 a 1.</param>
/// <param name="Glass">Cobertura dos painéis, de 0 a 1.</param>
public sealed record WallpaperView(double Dim, double Glass, bool Light, string Style);

/// <summary>
/// Motor de temas. Um tema = um dicionário XAML (fontes, raios, modelo de capa) + a paleta de
/// <see cref="ThemeCatalog"/> com a cor de destaque do usuário. Cada região da janela se registra com
/// <see cref="RegionProperty"/> e recebe o tema escolhido para ela; <see cref="PreviewProperty"/> força
/// um tema num pedaço da tela (as prévias do Personalizar).
/// </summary>
public static class ThemeManager
{
    public const string DefaultTheme = ThemeCatalog.Neutro;

    public static readonly DependencyProperty RegionProperty = DependencyProperty.RegisterAttached(
        "Region", typeof(ThemeRegion?), typeof(ThemeManager), new PropertyMetadata(null, OnTargetChanged));

    public static readonly DependencyProperty PreviewProperty = DependencyProperty.RegisterAttached(
        "Preview", typeof(string), typeof(ThemeManager), new PropertyMetadata(null, OnTargetChanged));

    private static readonly Dictionary<string, string> Files = new()
    {
        [ThemeCatalog.Neutro] = "Neutro",
        [ThemeCatalog.Claro] = "Claro",
        [ThemeCatalog.Locadora] = "Locadora",
        [ThemeCatalog.Fliperama] = "Fliperama",
        [ThemeCatalog.Terminal] = "Terminal",
        [ThemeCatalog.Nave] = "Nave",
        [ThemeCatalog.Caderno] = "Caderno",
        [ThemeCatalog.Wallpaper] = "Wallpaper",
    };

    /// <summary>Recurso de cor do WPF-UI -> cor da nossa paleta.</summary>
    private static readonly Dictionary<string, string> WpfUiBrushes = new()
    {
        ["ButtonBackground"] = "ButtonBg",
        ["ButtonBackgroundPointerOver"] = "ButtonHoverBg",
        ["ButtonBackgroundPressed"] = "ButtonHoverBg",
        ["ButtonForeground"] = "ButtonInk",
        ["ButtonForegroundPointerOver"] = "ButtonInk",
        ["ButtonForegroundPressed"] = "ButtonInk",
        ["ButtonBorderBrush"] = "ButtonBorder",
        ["ButtonBackgroundDisabled"] = "ButtonBg",
        ["ButtonForegroundDisabled"] = "Ink2",
        ["AccentButtonBackground"] = "PrimaryButtonBg",
        ["AccentButtonBackgroundPointerOver"] = "PrimaryButtonBg",
        ["AccentButtonBackgroundPressed"] = "PrimaryButtonBg",
        ["AccentButtonForeground"] = "PrimaryButtonInk",
        ["AccentButtonForegroundPointerOver"] = "PrimaryButtonInk",
        ["AccentButtonForegroundPressed"] = "PrimaryButtonInk",
        ["ComboBoxBackground"] = "InputBg",
        ["ComboBoxBackgroundPointerOver"] = "InputHoverBg",
        ["ComboBoxBackgroundFocused"] = "InputBg",
        ["ComboBoxForeground"] = "InputInk",
        ["ComboBoxBorderBrush"] = "InputBorder",
        ["ComboBoxDropDownGlyphForeground"] = "Ink2",
        ["ComboBoxDropDownBackground"] = "DropdownBg",
        ["ComboBoxDropDownBorderBrush"] = "InputBorder",
        ["ComboBoxItemForeground"] = "InputInk",
        ["ComboBoxItemBackgroundSelected"] = "DropdownSelectedBg",
        ["ComboBoxItemForegroundSelected"] = "DropdownSelectedInk",
        ["CheckBoxForeground"] = "Ink",
        ["ToggleSwitchContentForeground"] = "Ink",
        ["TextControlForeground"] = "InputInk",
        ["TextControlForegroundFocused"] = "InputInk",
        ["TextControlBackground"] = "InputBg",
        ["TextControlBackgroundFocused"] = "InputBg",
        ["TextControlBackgroundPointerOver"] = "InputHoverBg",
        ["TextControlPlaceholderForeground"] = "Ink2",
        ["ControlElevationBorderBrush"] = "InputBorder",
        ["ScrollBarTrackFillPointerOver"] = "PanelBg",
        ["ScrollBarButtonBackground"] = "PanelBg",
        ["ScrollBarButtonArrowForeground"] = "Ink2",
        ["ScrollBarThumbFill"] = "Ink2",
        ["SliderTrackFill"] = "Ink2",
        ["SliderTrackFillPointerOver"] = "Ink2",
        ["SliderThumbBackground"] = "ToggleOn",
        ["SliderThumbBackgroundPointerOver"] = "ToggleOn",
        ["CheckBoxBorderBrush"] = "Ink2",
        ["CheckBoxCheckBorderBrush"] = "Ink2",
        ["CheckBoxCheckBackgroundFillChecked"] = "ToggleOn",
        ["CheckBoxCheckBackgroundFillCheckedPointerOver"] = "ToggleOn",
        ["CheckBoxCheckGlyphForeground"] = "OnAccent",
        ["ToggleSwitchFillOn"] = "ToggleOn",
        ["ToggleSwitchFillOnPointerOver"] = "ToggleOn",
        ["ToggleSwitchKnobFillOn"] = "OnAccent",
        ["ToggleSwitchKnobFillOnPointerOver"] = "OnAccent",
        ["ToggleSwitchKnobFillOff"] = "Ink2",
        ["ToggleSwitchStrokeOff"] = "Ink2",
        ["ContextMenuBackground"] = "MenuBg",
        ["ContextMenuForeground"] = "MenuInk",
        ["ContextMenuBorderBrush"] = "MenuBorder",
    };

    private static readonly List<WeakReference<FrameworkElement>> Registered = [];
    private static readonly Dictionary<string, ResourceDictionary> Xaml = [];
    private static readonly Dictionary<string, ResourceDictionary> Built = [];

    /// <summary>Disparado depois de cada mudança de aparência aplicada.</summary>
    public static event EventHandler? Changed;

    /// <summary>Cores do papel de parede atual (lidas pelo <see cref="MediaService"/>), usadas pelo tema do Wallpaper Engine.</summary>
    public static WallpaperColors WallpaperColors
    {
        get => _wallpaperColors ??= Cached(App.Settings.Current.Appearance.Wallpaper);
        private set => _wallpaperColors = value;
    }

    private static WallpaperColors? _wallpaperColors;

    /// <summary>As cores guardadas da última leitura, se forem do papel de parede escolhido.</summary>
    private static WallpaperColors Cached(WallpaperSettings we) =>
        we.Folder is not null && string.Equals(we.ColorsFolder, we.Folder, StringComparison.OrdinalIgnoreCase)
            && we.Colors is { } c && new[] { c.Base, c.Accent, c.Second, c.LightBase, c.LightAccent, c.LightSecond }.All(ThemeColors.IsHex)
            ? c
            : WallpaperColors.Fallback;

    public static WallpaperView WallpaperLook(WallpaperSettings we)
    {
        var colors = WallpaperColors;
        var style = WallpaperStyle.Exists(we.Style) ? we.Style! : WallpaperStyle.Exists(colors.Style) ? colors.Style : ThemeCatalog.Wallpaper;
        var (dim, glass) = we.UsesAutoLook ? WallpaperTheme.AutoLook(colors, we.Tone, style) : (Math.Clamp(we.Dim, 0, 90) / 100.0, we.Glass / 100.0);
        return new WallpaperView(dim, glass, colors.UseLight(we.Tone), style);
    }

    /// <summary>Novas cores lidas do papel de parede: reaplica o tema se ele estiver valendo.</summary>
    /// <param name="apply">False quando quem chama vai aplicar a aparência logo em seguida.</param>
    public static void SetWallpaperColors(WallpaperColors colors, bool apply = true)
    {
        if (colors == WallpaperColors)
        {
            return;
        }

        WallpaperColors = colors;
        if (apply && App.Settings.Current.Appearance.UsesWallpaperTheme)
        {
            ApplyAll();
        }
    }

    public static IReadOnlyList<string> Themes => ThemeCatalog.All.Select(t => t.Id).ToList();

    public static ThemeRegion? GetRegion(DependencyObject element) => (ThemeRegion?)element.GetValue(RegionProperty);

    public static void SetRegion(DependencyObject element, ThemeRegion? value) => element.SetValue(RegionProperty, value);

    public static string? GetPreview(DependencyObject element) => (string?)element.GetValue(PreviewProperty);

    public static void SetPreview(DependencyObject element, string? value) => element.SetValue(PreviewProperty, value);

    /// <summary>Tema de cada região: o da região, se o usuário escolheu um, senão o principal.</summary>
    public static string ThemeFor(ThemeRegion region, AppearanceSettings appearance) =>
        appearance.OnlyMine ? ThemeCatalog.Neutro
        : appearance.UsesWallpaperTheme ? ThemeCatalog.Wallpaper
        : appearance.Regions.TryGetValue(region.ToString(), out var id) && ThemeCatalog.Exists(id) ? id
        : ThemeCatalog.Exists(appearance.MainTheme) ? appearance.MainTheme
        : DefaultTheme;

    public static string AccentFor(string themeId, AppearanceSettings appearance)
    {
        if (themeId != ThemeCatalog.Wallpaper)
        {
            return ThemeCatalog.AccentFor(themeId, appearance.AccentMode, appearance.OneAccent, appearance.Accents);
        }

        // No tema do Wallpaper Engine, "original" é a cor tirada do papel de parede.
        return CustomWallpaperAccent(appearance)
            ?? (WallpaperColors.UseLight(appearance.Wallpaper.Tone) ? WallpaperColors.LightAccent : WallpaperColors.Accent);
    }

    /// <summary>O destaque escolhido à mão para o tema do Wallpaper Engine, ou null para usar as cores do papel de parede.</summary>
    private static string? CustomWallpaperAccent(AppearanceSettings appearance) =>
        appearance.AccentMode switch
        {
            AccentMode.One when ThemeColors.IsHex(appearance.OneAccent) => appearance.OneAccent!.ToUpperInvariant(),
            AccentMode.Each when appearance.Accents.TryGetValue(ThemeCatalog.Wallpaper, out var c) && ThemeColors.IsHex(c) => c.ToUpperInvariant(),
            _ => null,
        };

    /// <summary>Salva e aplica a aparência na janela inteira, na hora.</summary>
    public static void Update(AppearanceSettings appearance)
    {
        App.Settings.Save(App.Settings.Current with { Appearance = appearance });
        ApplyAll();
    }

    /// <summary>Aplica o tema principal ao app (diálogos, janela) e o de cada região aberta.</summary>
    public static void ApplyAll()
    {
        var appearance = App.Settings.Current.Appearance;
        var main = appearance.OnlyMine ? ThemeCatalog.Neutro
            : appearance.UsesWallpaperTheme ? ThemeCatalog.Wallpaper
            : ThemeCatalog.Exists(appearance.MainTheme) ? appearance.MainTheme : DefaultTheme;
        Swap(Application.Current.Resources, Build(main, appearance));

        Registered.RemoveAll(w => !w.TryGetTarget(out _));
        foreach (var weak in Registered.ToList())
        {
            if (weak.TryGetTarget(out var element))
            {
                Apply(element);
            }
        }

        Changed?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>As cores trocadas à mão num tema (Personalizar > Detalhes).</summary>
    public static IReadOnlyDictionary<string, string> OverridesFor(string themeId, AppearanceSettings appearance) =>
        appearance.ThemeOverrides.TryGetValue(themeId, out var o) ? o : new Dictionary<string, string>();

    /// <summary>A paleta final de um tema: catálogo + cor de destaque + cores trocadas à mão.</summary>
    public static IReadOnlyDictionary<string, string> PaletteFor(string themeId, AppearanceSettings appearance)
    {
        if (themeId != ThemeCatalog.Wallpaper)
        {
            return ThemeTokens.Resolve(themeId, AccentFor(themeId, appearance), OverridesFor(themeId, appearance));
        }

        // Tema do Wallpaper Engine: paleta tirada do papel de parede, com as mesmas sobreposições dos outros temas.
        var look = WallpaperLook(appearance.Wallpaper);
        return WallpaperTheme.Resolve(WallpaperColors, CustomWallpaperAccent(appearance), look.Glass, look.Light, look.Style, OverridesFor(themeId, appearance));
    }

    /// <summary>O dicionário pronto de um tema com as escolhas do usuário.</summary>
    public static ResourceDictionary Build(string themeId, AppearanceSettings appearance)
    {
        var look = themeId == ThemeCatalog.Wallpaper ? WallpaperLook(appearance.Wallpaper) : null;
        var accent = AccentFor(themeId, appearance);
        var overrides = OverridesFor(themeId, appearance);
        var key = themeId + accent + string.Concat(overrides.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"|{kv.Key}={kv.Value}"))
            + (look is null ? "" : $"|{WallpaperColors}|{look}");
        if (Built.TryGetValue(key, out var built))
        {
            return built;
        }

        built = new ResourceDictionary();
        built.MergedDictionaries.Add(LoadXaml(look?.Style ?? themeId));
        var palette = PaletteFor(themeId, appearance);
        foreach (var (name, hex) in palette)
        {
            built["Theme." + name] = Brush(hex);
        }

        // Fundo sempre opaco, para janelas de diálogo e telas que cobrem tudo.
        built["Theme.SolidBg"] = Brush(ThemeColors.Parse(palette["Bg"]).A == 255 ? palette["Bg"] : palette["MenuBg"]);

        // No Palco o papel de parede aparece atrás do texto: precisa de um véu, a não ser que o usuário tenha escolhido o dele.
        built["Theme.StageOverlay"] = look is not null && !overrides.ContainsKey("HeroOverlay")
            ? Brush(ThemeColors.WithAlpha(WallpaperColors.Base, Math.Clamp(look.Glass, 0.2, 0.95) * 0.8))
            : built["Theme.HeroOverlay"];
        if (look is not null)
        {
            built["Theme.StageArtOpacity"] = 0.25; // no Palco a arte do item quase some, para o papel de parede aparecer
            if (look.Light)
            {
                built["Theme.ScreenBg"] = Brush(palette["MenuBg"]);
            }
            else if (look.Style == ThemeCatalog.Caderno)
            {
                built["Theme.ShelfTitleBgInset"] = new Thickness(0, 4, 0, 2); // letra escura em estante escura: o marca-texto cobre a palavra toda
            }
        }

        // Fora da Estante há texto solto na página, que não pode ficar direto sobre a imagem: Personalizar, Configurações e
        // Espaço usam PageBg, e Coleções, que nos outros temas tem o topo e o fundo da Estante, usa as outras duas.
        object PageBack(string usual) => look is not null && !overrides.ContainsKey("Bg") && !overrides.ContainsKey(usual)
            ? Brush(WallpaperTheme.ShelfVeil(WallpaperColors, look.Light, Math.Max(0.8, look.Glass)))
            : built["Theme." + usual];
        built["Theme.PageBg"] = PageBack("Bg");
        built["Theme.PageTopBg"] = PageBack("TopBg");
        built["Theme.PageShelvesBg"] = PageBack("ShelvesBg");

        built["Theme.AccentColor"] = ToColor(palette["Accent"]);

        // Os controles do WPF-UI têm cores próprias, do tema escuro dele: aqui passam a usar as do nosso tema.
        foreach (var (resource, color) in WpfUiBrushes)
        {
            built[resource] = built["Theme." + color];
        }

        built["Theme.TextureBrush"] = Texture(look?.Style ?? themeId, palette);
        if (Built.Count > 64)
        {
            Built.Clear();
        }

        Built[key] = built;
        return built;
    }

    private static void OnTargetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element)
        {
            if (!Registered.Any(w => w.TryGetTarget(out var x) && ReferenceEquals(x, element)))
            {
                Registered.Add(new WeakReference<FrameworkElement>(element));
            }

            Apply(element);
        }
    }

    private static void Apply(FrameworkElement element)
    {
        var appearance = App.Settings.Current.Appearance;
        var themeId = GetPreview(element) is { } preview && (ThemeCatalog.Exists(preview) || preview == ThemeCatalog.Wallpaper) ? preview
            : GetRegion(element) is { } region ? ThemeFor(region, appearance)
            : null;
        if (themeId is null)
        {
            return;
        }

        Swap(element.Resources, Build(themeId, appearance));
    }

    private static void Swap(ResourceDictionary target, ResourceDictionary dictionary)
    {
        var merged = target.MergedDictionaries;
        var current = merged.FirstOrDefault(d => d.Contains("Theme.Id") || d.MergedDictionaries.Any(m => m.Contains("Theme.Id")));
        if (ReferenceEquals(current, dictionary))
        {
            return;
        }

        if (current is not null)
        {
            merged[merged.IndexOf(current)] = dictionary;
        }
        else
        {
            merged.Add(dictionary);
        }
    }

    private static ResourceDictionary LoadXaml(string id)
    {
        if (!Xaml.TryGetValue(id, out var dictionary))
        {
            dictionary = new ResourceDictionary
            {
                Source = new Uri($"pack://application:,,,/LauncherAPP;component/Themes/{Files[id]}.xaml", UriKind.Absolute),
            };
            Xaml[id] = dictionary;
        }

        return dictionary;
    }

    /// <summary>Textura de fundo de cada tema (listras, linhas de tubo, grade, pauta). Feita em código porque usa a cor de destaque.</summary>
    private static Brush Texture(string id, IReadOnlyDictionary<string, string> palette)
    {
        var ink = ToColor(palette["Texture"]);
        Brush brush = id switch
        {
            ThemeCatalog.Locadora => Tile(120, 1, new RectangleGeometry(new Rect(0, 0, 3, 1)), ink),
            ThemeCatalog.Fliperama => Tile(1, 4, new RectangleGeometry(new Rect(0, 0, 1, 2)), ink),
            ThemeCatalog.Terminal => Tile(1, 3, new RectangleGeometry(new Rect(0, 0, 1, 1)), ink),
            ThemeCatalog.Nave => Tile(48, 48, new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 48, 1)), new RectangleGeometry(new Rect(0, 0, 1, 48)) } }, ink),
            ThemeCatalog.Caderno => Tile(26, 26, new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 26, 1)), new RectangleGeometry(new Rect(0, 0, 1, 26)) } }, ink),
            _ => Brushes.Transparent,
        };
        if (brush.CanFreeze)
        {
            brush.Freeze();
        }

        return brush;
    }

    private static DrawingBrush Tile(double w, double h, Geometry geometry, Color color) => new(new GeometryDrawing(new SolidColorBrush(color), null, geometry))
    {
        TileMode = TileMode.Tile,
        Viewport = new Rect(0, 0, w, h),
        ViewportUnits = BrushMappingMode.Absolute,
        Viewbox = new Rect(0, 0, w, h),
        ViewboxUnits = BrushMappingMode.Absolute,
        Stretch = Stretch.None,
    };

    private static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush(ToColor(hex));
        brush.Freeze();
        return brush;
    }

    private static Color ToColor(string hex)
    {
        var (a, r, g, b) = ThemeColors.Parse(hex);
        return Color.FromArgb(a, r, g, b);
    }
}
