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
        ["ButtonBackground"] = "Surface",
        ["ButtonBackgroundPointerOver"] = "Surface2",
        ["ButtonBackgroundPressed"] = "Surface2",
        ["ButtonForeground"] = "Ink",
        ["ButtonForegroundPointerOver"] = "Ink",
        ["ButtonForegroundPressed"] = "Ink2",
        ["ButtonBorderBrush"] = "Stroke",
        ["AccentButtonBackground"] = "Accent",
        ["AccentButtonBackgroundPointerOver"] = "Accent",
        ["AccentButtonBackgroundPressed"] = "Accent",
        ["AccentButtonForeground"] = "OnAccent",
        ["AccentButtonForegroundPointerOver"] = "OnAccent",
        ["AccentButtonForegroundPressed"] = "OnAccent",
        ["ComboBoxBackground"] = "Surface",
        ["ComboBoxBackgroundPointerOver"] = "Surface2",
        ["ComboBoxBackgroundFocused"] = "Surface",
        ["ComboBoxForeground"] = "Ink",
        ["ComboBoxBorderBrush"] = "Stroke",
        ["ComboBoxDropDownGlyphForeground"] = "Ink2",
        ["ComboBoxDropDownBackground"] = "Surface",
        ["ComboBoxDropDownBorderBrush"] = "Stroke",
        ["ComboBoxItemForeground"] = "Ink",
        ["ComboBoxItemBackgroundSelected"] = "Accent",
        ["ComboBoxItemForegroundSelected"] = "OnAccent",
        ["CheckBoxForeground"] = "Ink",
        ["ToggleSwitchContentForeground"] = "Ink",
        ["TextControlForeground"] = "Ink",
        ["TextControlForegroundFocused"] = "Ink",
        ["TextControlBackground"] = "Surface",
        ["TextControlBackgroundFocused"] = "Surface",
        ["TextControlBackgroundPointerOver"] = "Surface2",
        ["TextControlPlaceholderForeground"] = "Ink2",
        ["ControlElevationBorderBrush"] = "Stroke",
        ["ButtonBackgroundDisabled"] = "Surface",
        ["ButtonForegroundDisabled"] = "Ink2",
        ["SliderTrackFill"] = "Ink2",
        ["SliderTrackFillPointerOver"] = "Ink2",
        ["SliderThumbBackground"] = "Accent",
        ["SliderThumbBackgroundPointerOver"] = "Accent",
        ["CheckBoxBorderBrush"] = "Ink2",
        ["CheckBoxCheckBorderBrush"] = "Ink2",
        ["CheckBoxCheckBackgroundFillChecked"] = "Accent",
        ["CheckBoxCheckBackgroundFillCheckedPointerOver"] = "Accent",
        ["CheckBoxCheckGlyphForeground"] = "OnAccent",
        ["ToggleSwitchFillOn"] = "Accent",
        ["ToggleSwitchFillOnPointerOver"] = "Accent",
        ["ToggleSwitchKnobFillOn"] = "OnAccent",
        ["ToggleSwitchKnobFillOnPointerOver"] = "OnAccent",
        ["ToggleSwitchKnobFillOff"] = "Ink2",
        ["ToggleSwitchStrokeOff"] = "Ink2",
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
            && ThemeColors.IsHex(we.BaseColor) && ThemeColors.IsHex(we.AccentColor)
            ? new WallpaperColors(we.BaseColor!, we.AccentColor!)
            : WallpaperColors.Fallback;

    /// <summary>Novas cores lidas do papel de parede: reaplica o tema se ele estiver valendo.</summary>
    public static void SetWallpaperColors(WallpaperColors colors)
    {
        if (colors == WallpaperColors)
        {
            return;
        }

        WallpaperColors = colors;
        if (App.Settings.Current.Appearance.UsesWallpaperTheme)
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
        return appearance.AccentMode switch
        {
            AccentMode.One when ThemeColors.IsHex(appearance.OneAccent) => appearance.OneAccent!.ToUpperInvariant(),
            AccentMode.Each when appearance.Accents.TryGetValue(ThemeCatalog.Wallpaper, out var c) && ThemeColors.IsHex(c) => c.ToUpperInvariant(),
            _ => WallpaperColors.Accent,
        };
    }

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
        Swap(Application.Current.Resources, Build(main, AccentFor(main, appearance)));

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

    /// <summary>O dicionário pronto de um tema com uma cor de destaque (guardado para reuso).</summary>
    public static ResourceDictionary Build(string themeId, string accent)
    {
        var isWallpaper = themeId == ThemeCatalog.Wallpaper;
        var glass = App.Settings.Current.Appearance.Wallpaper.Glass / 100.0;
        var key = isWallpaper ? $"{themeId}{accent}{WallpaperColors.Base}{glass}" : themeId + accent;
        if (Built.TryGetValue(key, out var built))
        {
            return built;
        }

        var palette = isWallpaper ? WallpaperTheme.Palette(WallpaperColors, accent, glass) : ThemeCatalog.Palette(themeId, accent);
        built = new ResourceDictionary();
        built.MergedDictionaries.Add(LoadXaml(themeId));
        foreach (var (name, hex) in palette)
        {
            built["Theme." + name] = Brush(hex);
        }

        // Fundo sempre opaco, para janelas de diálogo e telas que cobrem tudo.
        built["Theme.SolidBg"] = Brush(ThemeColors.Parse(palette["Bg"]).A == 255 ? palette["Bg"] : palette["MenuBg"]);
        built["Theme.HeroButton"] = Brush(ThemeColors.WithAlpha(palette["HeroInk"], 0.12));
        built["Theme.HeroButtonBorder"] = Brush(ThemeColors.WithAlpha(palette["HeroInk"], 0.35));
        built["Theme.AccentColor"] = ToColor(accent);

        // Os controles do WPF-UI têm cores próprias, do tema escuro dele: aqui passam a usar as do nosso tema.
        foreach (var (resource, color) in WpfUiBrushes)
        {
            built[resource] = built["Theme." + color];
        }
        if (isWallpaper)
        {
            // Listas e menus abrem numa janela à parte, sem o papel de parede atrás: ficam opacos.
            built["ComboBoxDropDownBackground"] = built["Theme.MenuBg"];
            built["ComboBoxDropDownBorderBrush"] = built["Theme.MenuBorder"];
        }

        built["Theme.TextureBrush"] = Texture(themeId, palette);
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

        Swap(element.Resources, Build(themeId, AccentFor(themeId, appearance)));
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
            ThemeCatalog.Caderno => Tile(1, 32, new RectangleGeometry(new Rect(0, 0, 1, 1)), ink),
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
