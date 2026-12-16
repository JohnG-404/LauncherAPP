using System.Windows;

namespace LauncherApp.App.Services;

/// <summary>As quatro partes do app que podem ter tema próprio (tela "Onde aplicar", Fase 3).</summary>
public enum ThemeRegion
{
    Lateral,
    Topo,
    Vitrine,
    Estantes,
}

/// <summary>
/// Motor de temas. Cada região da janela se registra com <see cref="RegionProperty"/> e recebe o
/// dicionário do tema escolhido para ela. Na Fase 2 só existe o tema "neutro" (Sem tema);
/// os cinco temas da Fase 3 entram no catálogo sem mudar as telas.
/// </summary>
public static class ThemeManager
{
    public const string DefaultTheme = "neutro";

    public static readonly DependencyProperty RegionProperty = DependencyProperty.RegisterAttached(
        "Region", typeof(ThemeRegion?), typeof(ThemeManager), new PropertyMetadata(null, OnRegionChanged));

    private static readonly Dictionary<string, Uri> Catalog = new(StringComparer.OrdinalIgnoreCase)
    {
        [DefaultTheme] = new Uri("pack://application:,,,/LauncherAPP;component/Themes/Neutro.xaml", UriKind.Absolute),
    };

    private static readonly List<WeakReference<FrameworkElement>> Registered = [];
    private static readonly Dictionary<string, ResourceDictionary> Loaded = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyCollection<string> Themes => Catalog.Keys;

    public static ThemeRegion? GetRegion(DependencyObject element) => (ThemeRegion?)element.GetValue(RegionProperty);

    public static void SetRegion(DependencyObject element, ThemeRegion? value) => element.SetValue(RegionProperty, value);

    /// <summary>Tema de cada região: o da região, se o usuário escolheu um, senão o principal.</summary>
    public static string ThemeFor(ThemeRegion region, AppearanceSettings appearance) =>
        appearance.Regions.TryGetValue(region.ToString(), out var id) && Catalog.ContainsKey(id) ? id
        : Catalog.ContainsKey(appearance.MainTheme) ? appearance.MainTheme
        : DefaultTheme;

    /// <summary>Reaplica os temas em todas as regiões abertas (chamado quando o usuário muda a aparência).</summary>
    public static void ApplyAll()
    {
        Registered.RemoveAll(w => !w.TryGetTarget(out _));
        foreach (var weak in Registered)
        {
            if (weak.TryGetTarget(out var element) && GetRegion(element) is { } region)
            {
                Apply(element, region);
            }
        }
    }

    private static void OnRegionChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element && e.NewValue is ThemeRegion region)
        {
            Registered.Add(new WeakReference<FrameworkElement>(element));
            Apply(element, region);
        }
    }

    private static void Apply(FrameworkElement element, ThemeRegion region)
    {
        var dictionary = Load(ThemeFor(region, App.Settings.Current.Appearance));
        var merged = element.Resources.MergedDictionaries;
        var current = merged.FirstOrDefault(d => d.Contains("Theme.Id"));
        if (ReferenceEquals(current, dictionary))
        {
            return;
        }

        if (current is not null)
        {
            merged.Remove(current);
        }

        merged.Add(dictionary);
    }

    private static ResourceDictionary Load(string id)
    {
        if (!Loaded.TryGetValue(id, out var dictionary))
        {
            dictionary = new ResourceDictionary { Source = Catalog[id] };
            Loaded[id] = dictionary;
        }

        return dictionary;
    }
}
