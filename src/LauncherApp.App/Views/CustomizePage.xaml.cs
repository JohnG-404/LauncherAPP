using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Core.Themes;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LauncherApp.App.Views;

/// <summary>
/// Personalizar: tema principal, cor de destaque (original, uma só, uma por tema), cor de cada peça (Detalhes), tema por parte do app,
/// imagens próprias e Wallpaper Engine.
/// Cada mudança é salva e aplicada na hora; a prévia à direita mostra a janela inteira em miniatura.
/// </summary>
public partial class CustomizePage : Page
{
    private static readonly string[] Presets =
    [
        "#8AB4F8", "#3EE6E0", "#2FD3A0", "#7CD992", "#FFD23F", "#FFB000",
        "#FF7A00", "#FF6B35", "#E5484D", "#FF2E88", "#FF4FD8", "#B07EE8",
        "#6B7CFF", "#2B4C9B",
    ];

    private bool _building;

    public CustomizePage()
    {
        InitializeComponent();
        InitMedia();
        InitDetails();
        LocalizationService.LanguageChanged += (_, _) =>
        {
            _detailsBuiltFor = null;
            Refresh();
        };
        LibraryStore.Instance.Reloaded += (_, _) => FillPreviewItems();
        Loaded += (_, _) =>
        {
            FillPreviewItems();
            Refresh();
            MediaService.Instance.Changed -= OnMediaChanged;
            MediaService.Instance.Changed += OnMediaChanged;
        };
        Unloaded += (_, _) => MediaService.Instance.Changed -= OnMediaChanged;
    }

    private static AppearanceSettings Current => App.Settings.Current.Appearance;

    private static string ThemeName(string id) => LocalizationService.Get("ThemeName_" + id);

    private static void Save(AppearanceSettings appearance) => ThemeManager.Update(appearance);

    /// <summary>Redesenha a página a partir das configurações salvas.</summary>
    private void Refresh()
    {
        _building = true;
        try
        {
            var a = Current;
            BuildThemeCards(a);
            WeThemeOn.Visibility = a.UsesWallpaperTheme ? Visibility.Visible : Visibility.Collapsed;
            ModeOriginal.IsChecked = a.AccentMode == AccentMode.Original;
            ModeOne.IsChecked = a.AccentMode == AccentMode.One;
            ModeEach.IsChecked = a.AccentMode == AccentMode.Each;
            ModeHint.Text = LocalizationService.Get("Customize_Hint" + a.AccentMode);

            EachPicker.Visibility = a.AccentMode == AccentMode.Each ? Visibility.Visible : Visibility.Collapsed;
            var selectedEach = (EachTheme.SelectedItem as ComboBoxItem)?.Tag as string ?? a.MainTheme;
            EachTheme.Items.Clear();
            foreach (var t in ThemeCatalog.All)
            {
                EachTheme.Items.Add(new ComboBoxItem { Content = ThemeName(t.Id), Tag = t.Id });
            }

            EachTheme.SelectedItem = EachTheme.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == selectedEach) ?? EachTheme.Items[0];

            var showColors = a.AccentMode != AccentMode.Original;
            Swatches.Visibility = CustomRow.Visibility = showColors ? Visibility.Visible : Visibility.Collapsed;
            var currentColor = CurrentEditedColor(a);
            BuildSwatches(currentColor);
            HexBox.Text = currentColor ?? "";

            var low = ThemeCatalog.LowContrast(a.AccentMode, a.OneAccent, a.Accents);
            Warning.Visibility = low.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            WarningText.Text = LocalizationService.Format("Customize_Warning", string.Join(", ", low.Select(ThemeName)));

            BuildQuick();
            BuildRegions(a);
            RefreshDetails(a, rebuild: false);
            UpdatePreview(a);
            RefreshMedia(a);
        }
        finally
        {
            _building = false;
        }
    }

    private string? EditedTheme => (EachTheme.SelectedItem as ComboBoxItem)?.Tag as string;

    private string? CurrentEditedColor(AppearanceSettings a) => a.AccentMode switch
    {
        AccentMode.One => a.OneAccent,
        AccentMode.Each when EditedTheme is { } id => a.Accents.GetValueOrDefault(id) ?? ThemeCatalog.OriginalAccent(id),
        _ => null,
    };

    private void BuildThemeCards(AppearanceSettings a)
    {
        ThemeCards.Children.Clear();
        var sample = SampleItems().FirstOrDefault();
        foreach (var theme in ThemeCatalog.All)
        {
            var id = theme.Id;
            var card = new Grid { Width = 196, Height = 176 };
            ThemeManager.SetPreview(card, id);
            card.SetResourceReference(Panel.BackgroundProperty, "Theme.Bg");
            var texture = new Border();
            texture.SetResourceReference(Border.BackgroundProperty, "Theme.TextureBrush");
            card.Children.Add(texture);

            var name = new TextBlock { Text = ThemeName(id), FontSize = 18, Margin = new Thickness(12, 10, 12, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            name.SetResourceReference(TextBlock.FontFamilyProperty, "Theme.FontDisplay");
            name.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink");
            var desc = new TextBlock { Text = LocalizationService.Get("ThemeDesc_" + id), FontSize = 11, Margin = new Thickness(12, 4, 84, 0), TextWrapping = TextWrapping.Wrap, MaxHeight = 60 };
            desc.SetResourceReference(TextBlock.FontFamilyProperty, "Theme.FontBody");
            desc.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
            card.Children.Add(new StackPanel { Children = { name, desc } });

            if (sample is not null)
            {
                var cover = new ContentPresenter
                {
                    Content = sample,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 10, 8),
                    LayoutTransform = new ScaleTransform(0.5, 0.5),
                };
                cover.SetResourceReference(ContentPresenter.ContentTemplateProperty, "Theme.CoverTemplate");
                card.Children.Add(cover);
            }

            var ring = new Border { BorderThickness = new Thickness(a.MainTheme == id ? 3 : 1), CornerRadius = new CornerRadius(4) };
            ring.SetResourceReference(Border.BorderBrushProperty, a.MainTheme == id ? "Theme.Accent" : "Theme.Stroke");
            card.Children.Add(ring);

            var button = new System.Windows.Controls.Button
            {
                Content = card,
                Margin = new Thickness(0, 0, 12, 12),
                Style = (Style)FindResource("BareButton"),
                ToolTip = ThemeName(id),
            };
            AutomationProperties(button, ThemeName(id));
            button.Click += (_, _) => Save(Current with { MainTheme = id });
            ThemeCards.Children.Add(button);
        }
    }

    private static void AutomationProperties(UIElement element, string name) =>
        System.Windows.Automation.AutomationProperties.SetName(element, name);

    private void BuildSwatches(string? current)
    {
        Swatches.Children.Clear();
        foreach (var hex in Presets)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var selected = string.Equals(hex, current, StringComparison.OrdinalIgnoreCase);
            var swatch = new System.Windows.Controls.Button
            {
                Width = 34,
                Height = 34,
                Margin = new Thickness(0, 0, 8, 8),
                Style = (Style)FindResource("BareButton"),
                ToolTip = hex,
                Content = new Border
                {
                    Background = new SolidColorBrush(color),
                    CornerRadius = new CornerRadius(17),
                    BorderThickness = new Thickness(selected ? 3 : 1),
                    BorderBrush = selected ? Brushes.White : new SolidColorBrush(Color.FromArgb(0x80, 0x80, 0x80, 0x80)),
                },
            };
            AutomationProperties(swatch, hex);
            swatch.Click += (_, _) => PickColor(hex);
            Swatches.Children.Add(swatch);
        }
    }

    private void PickColor(string hex)
    {
        var a = Current;
        if (a.AccentMode == AccentMode.One)
        {
            Save(a with { OneAccent = hex });
        }
        else if (a.AccentMode == AccentMode.Each && EditedTheme is { } id)
        {
            Save(a with { Accents = new Dictionary<string, string>(a.Accents) { [id] = hex } });
        }
    }

    private void BuildQuick()
    {
        QuickButtons.Children.Clear();
        AddQuick("Customize_QuickAll", r => null);
        AddQuick("Customize_QuickHero", r => r == ThemeRegion.Vitrine ? null : ThemeCatalog.Neutro);
        AddQuick("Customize_QuickShelf", r => r == ThemeRegion.Estantes ? null : ThemeCatalog.Neutro);
        AddQuick("Customize_QuickNone", r => ThemeCatalog.Neutro);
    }

    /// <param name="themeFor">Tema de cada região; null = igual ao principal.</param>
    private void AddQuick(string key, Func<ThemeRegion, string?> themeFor)
    {
        var button = new Wpf.Ui.Controls.Button { Content = LocalizationService.Get(key), Margin = new Thickness(0, 0, 8, 8) };
        button.Click += (_, _) =>
        {
            var regions = Enum.GetValues<ThemeRegion>()
                .Select(r => (Region: r, Theme: themeFor(r)))
                .Where(x => x.Theme is not null)
                .ToDictionary(x => x.Region.ToString(), x => x.Theme!);
            Save(Current with { Regions = regions });
        };
        QuickButtons.Children.Add(button);
    }

    private void BuildRegions(AppearanceSettings a)
    {
        RegionRows.Children.Clear();
        foreach (var region in Enum.GetValues<ThemeRegion>())
        {
            var label = new TextBlock { Text = LocalizationService.Get("Region_" + region), Width = 190, VerticalAlignment = VerticalAlignment.Center };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink");
            var box = new ComboBox { Width = 220, Tag = region };
            box.Items.Add(new ComboBoxItem { Content = LocalizationService.Get("Customize_SameAsMain"), Tag = null });
            foreach (var t in ThemeCatalog.All)
            {
                box.Items.Add(new ComboBoxItem { Content = ThemeName(t.Id), Tag = t.Id });
            }

            var chosen = a.Regions.GetValueOrDefault(region.ToString());
            box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string?)i.Tag == chosen) ?? box.Items[0];
            box.SelectionChanged += OnRegionChanged;
            RegionRows.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10), Children = { label, box } });
        }
    }

    private void OnRegionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_building || sender is not ComboBox { Tag: ThemeRegion region } box)
        {
            return;
        }

        var regions = new Dictionary<string, string>(Current.Regions);
        if ((box.SelectedItem as ComboBoxItem)?.Tag is string id)
        {
            regions[region.ToString()] = id;
        }
        else
        {
            regions.Remove(region.ToString());
        }

        Save(Current with { Regions = regions });
    }

    private void UpdatePreview(AppearanceSettings a)
    {
        // Na aba Detalhes a prévia mostra o tema que está sendo editado, inteiro.
        if (TabDetails?.IsChecked == true && DetailThemeId is { } edited)
        {
            ThemeManager.SetPreview(PreviewRail, edited);
            ThemeManager.SetPreview(PreviewTop, edited);
            ThemeManager.SetPreview(PreviewShelves, edited);
            ThemeManager.SetPreview(PreviewHero, edited);
            return;
        }

        ThemeManager.SetPreview(PreviewRail, ThemeManager.ThemeFor(ThemeRegion.Lateral, a));
        ThemeManager.SetPreview(PreviewTop, ThemeManager.ThemeFor(ThemeRegion.Topo, a));
        ThemeManager.SetPreview(PreviewShelves, ThemeManager.ThemeFor(ThemeRegion.Estantes, a));
        ThemeManager.SetPreview(PreviewHero, ThemeManager.ThemeFor(ThemeRegion.Vitrine, a));
    }

    /// <summary>Cópias de alguns itens da biblioteca (para a seleção da prévia não mexer na estante).</summary>
    private static List<AppItemViewModel> SampleItems()
    {
        var items = LibraryStore.Instance.Items
            .OrderByDescending(i => i.IsGame)
            .ThenByDescending(i => i.Item.DisplayIcon is not null)
            .Take(3)
            .Select(i => new AppItemViewModel(i.Item))
            .ToList();
        if (items.Count == 0)
        {
            items.Add(new AppItemViewModel(new LibraryItem
            {
                Entry = new AppEntry { Source = AppSource.Steam, SourceId = "sample", Name = "Hades II", Kind = AppKind.Game },
            }));
        }

        items[0].IsSelected = true;
        return items;
    }

    private void FillPreviewItems()
    {
        var items = SampleItems();
        PreviewCovers.ItemsSource = items;
        PreviewHero.DataContext = items[0];
    }

    private void OnTab(object sender, RoutedEventArgs e)
    {
        if (ColorsPanel is null || WherePanel is null || MinePanel is null || WePanel is null || DetailsPanel is null)
        {
            return;
        }

        DetailsPanel.Visibility = TabDetails.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (DetailsPanel.Visibility == Visibility.Visible)
        {
            RefreshDetails(Current, rebuild: false);
        }
        else
        {
            CloseColorPopup();
        }

        UpdatePreview(Current);

        ColorsPanel.Visibility = TabColors.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        WherePanel.Visibility = TabWhere.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        MinePanel.Visibility = TabMine.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        WePanel.Visibility = TabWe.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnMode(object sender, RoutedEventArgs e)
    {
        if (_building)
        {
            return;
        }

        var mode = sender == ModeOne ? AccentMode.One : sender == ModeEach ? AccentMode.Each : AccentMode.Original;
        var a = Current;
        Save(a with { AccentMode = mode, OneAccent = mode == AccentMode.One ? a.OneAccent ?? ThemeCatalog.OriginalAccent(a.MainTheme) : a.OneAccent });
        Refresh();
    }

    private void OnEachThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_building)
        {
            Refresh();
        }
    }

    private void OnRestoreEach(object sender, RoutedEventArgs e)
    {
        if (EditedTheme is { } id)
        {
            var accents = new Dictionary<string, string>(Current.Accents);
            accents.Remove(id);
            Save(Current with { Accents = accents });
        }
    }

    private void OnHexKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            OnHexCommit(sender, e);
        }
    }

    private void OnHexCommit(object sender, RoutedEventArgs e)
    {
        if (_building)
        {
            return;
        }

        var text = HexBox.Text.Trim();
        if (!text.StartsWith('#'))
        {
            text = "#" + text;
        }

        if (ThemeColors.IsHex(text) && text.Length == 7)
        {
            PickColor(text.ToUpperInvariant());
        }
    }

    private void OnReset(object sender, RoutedEventArgs e) => Save(new AppearanceSettings());

    /// <summary>Qualquer mudança salva (aqui ou em outra tela) redesenha a página.</summary>
    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        ThemeManager.Changed += (_, _) =>
        {
            if (IsLoaded)
            {
                Refresh();
            }
        };
    }
}
