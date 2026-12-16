using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LauncherApp.App.Services;
using LauncherApp.Core.Themes;
using Button = System.Windows.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;
using TextBox = System.Windows.Controls.TextBox;

namespace LauncherApp.App.Views;

/// <summary>
/// Aba "Detalhes": a cor de cada peça de um tema (botões, painéis, barra lateral, vitrine, capas, menus).
/// Cada linha mostra a cor atual, de onde ela vem e um campo hex; o quadradinho abre um seletor com
/// sugestões e controles de vermelho, verde, azul e opacidade. Tudo é salvo por tema e aplicado na hora.
/// </summary>
public partial class CustomizePage
{
    private static readonly JsonSerializerOptions ClipboardJson = new() { WriteIndented = true };

    private readonly Dictionary<string, DetailRow> _rows = [];
    private readonly List<(TokenGroup Group, FrameworkElement Header)> _groupHeaders = [];
    private readonly DispatcherTimer _colorSave = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private string? _detailsBuiltFor;
    private string? _detailMessage;
    private (string Theme, string Key, string Hex)? _pendingColor;

    // Seletor de cor (um só, reaproveitado por todas as linhas)
    private Popup? _popup;
    private TextBlock? _popupTitle;
    private Border? _popupSample;
    private WrapPanel? _popupThemeColors;
    private TextBox? _popupHex;
    private readonly Slider[] _channels = new Slider[4];
    private readonly TextBlock[] _channelValues = new TextBlock[4];
    private string? _popupKey;
    private bool _popupSync;

    private sealed record DetailRow(ThemeToken Token, FrameworkElement Container, Border Swatch, TextBlock Sub, TextBox Hex, Button Reset);

    private string? DetailThemeId => (DetailTheme.SelectedItem as ComboBoxItem)?.Tag as string;

    private void InitDetails() => _colorSave.Tick += (_, _) => FlushColor();

    /// <summary>Atualiza a aba: monta as linhas quando muda o tema editado e, sempre, as cores de cada uma.</summary>
    private void RefreshDetails(AppearanceSettings a, bool rebuild)
    {
        if (DetailTheme.Items.Count == 0 || _detailsBuiltFor is null)
        {
            var keep = DetailThemeId ?? (a.UsesWallpaperTheme ? ThemeCatalog.Wallpaper : a.MainTheme);
            var wasBuilding = _building;
            _building = true;
            DetailTheme.Items.Clear();
            foreach (var t in ThemeCatalog.All)
            {
                DetailTheme.Items.Add(new ComboBoxItem { Content = ThemeName(t.Id), Tag = t.Id });
            }

            // O tema do Wallpaper Engine também aceita cores trocadas à mão, por cima das tiradas do papel de parede.
            DetailTheme.Items.Add(new ComboBoxItem { Content = ThemeName(ThemeCatalog.Wallpaper), Tag = ThemeCatalog.Wallpaper });

            DetailTheme.SelectedItem = DetailTheme.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == keep) ?? DetailTheme.Items[0];
            _building = wasBuilding;
        }

        if (DetailThemeId is not { } id)
        {
            return;
        }

        if (rebuild || _detailsBuiltFor != id)
        {
            BuildDetailRows();
            _detailsBuiltFor = id;
        }

        var palette = ThemeManager.PaletteFor(id, a);
        var overrides = ThemeManager.OverridesFor(id, a);
        foreach (var row in _rows.Values)
        {
            var key = row.Token.Key;
            var hex = palette[key];
            ((Border)row.Swatch.Child).Background = new SolidColorBrush(ToColor(hex));
            if (!row.Hex.IsKeyboardFocusWithin)
            {
                row.Hex.Text = hex;
            }

            var changed = overrides.ContainsKey(key);
            row.Reset.Visibility = changed ? Visibility.Visible : Visibility.Hidden;
            row.Sub.Text = changed ? LocalizationService.Get("Details_Changed")
                : row.Token.InheritsFrom is { } parent ? LocalizationService.Format("Details_Inherits", TokenName(parent))
                : string.Empty;
            row.Sub.SetResourceReference(TextBlock.ForegroundProperty, changed ? "Theme.Accent" : "Theme.Ink2");
            row.Sub.Visibility = row.Sub.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        DetailStatus.Text = _detailMessage
            ?? (overrides.Count == 0 ? LocalizationService.Get("Details_None") : LocalizationService.Format("Details_Count", overrides.Count));
        ApplyDetailFilter();
    }

    private static string TokenName(string key) => LocalizationService.Get("Token_" + key);

    private void BuildDetailRows()
    {
        CloseColorPopup();
        DetailGroups.Children.Clear();
        _rows.Clear();
        _groupHeaders.Clear();
        foreach (var group in ThemeTokens.All.GroupBy(t => t.Group))
        {
            var header = new TextBlock { Text = LocalizationService.Get("TokenGroup_" + group.Key), Style = (Style)FindResource("SectionTitle") };
            DetailGroups.Children.Add(header);
            _groupHeaders.Add((group.Key, header));
            foreach (var token in group)
            {
                var row = BuildRow(token);
                _rows[token.Key] = row;
                DetailGroups.Children.Add(row.Container);
            }
        }
    }

    private DetailRow BuildRow(ThemeToken token)
    {
        var key = token.Key;
        var swatch = new Border
        {
            Width = 44,
            Height = 28,
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Background = Checker,
            Child = new Border { CornerRadius = new CornerRadius(5) },
        };
        swatch.SetResourceReference(Border.BorderBrushProperty, "Theme.Stroke");
        var pick = new Button
        {
            Content = swatch,
            Style = (Style)FindResource("BareButton"),
            ToolTip = LocalizationService.Get("Details_Pick"),
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties(pick, TokenName(key));
        pick.Click += (_, _) => OpenColorPopup(pick, key);

        var name = new TextBlock { Text = TokenName(key), FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
        name.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink");
        name.SetResourceReference(TextBlock.FontFamilyProperty, "Theme.FontBody");
        var sub = new TextBlock { FontSize = 11, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        sub.SetResourceReference(TextBlock.FontFamilyProperty, "Theme.FontBody");
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, sub } };

        var hex = new TextBox { Width = 112, MaxLength = 9, VerticalAlignment = VerticalAlignment.Center, ToolTip = LocalizationService.Get("Details_Hex") };
        AutomationProperties(hex, TokenName(key) + " hex");
        hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitHex(key, hex);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                hex.Text = DetailThemeId is { } t ? ThemeManager.PaletteFor(t, Current)[key] : hex.Text;
            }
        };
        hex.LostFocus += (_, _) => CommitHex(key, hex);

        var reset = new Button
        {
            Content = "↺",
            Width = 32,
            Height = 32,
            Padding = new Thickness(0), // o espaço padrão do botão cortava a seta
            Margin = new Thickness(8, 0, 0, 0),
            FontSize = 16,
            ToolTip = LocalizationService.Get("Details_Reset"),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties(reset, LocalizationService.Get("Details_Reset") + ": " + TokenName(key));
        reset.Click += (_, _) => SetColor(key, null);

        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8), MinHeight = 38 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(labels, 1);
        Grid.SetColumn(hex, 2);
        Grid.SetColumn(reset, 3);
        grid.Children.Add(pick);
        grid.Children.Add(labels);
        grid.Children.Add(hex);
        grid.Children.Add(reset);
        return new DetailRow(token, grid, swatch, sub, hex, reset);
    }

    private void ApplyDetailFilter()
    {
        var query = DetailSearch.Text?.Trim() ?? string.Empty;
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        bool Matches(string text) => query.Length == 0
            || compare.IndexOf(text, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

        foreach (var (group, header) in _groupHeaders)
        {
            var groupName = LocalizationService.Get("TokenGroup_" + group);
            var any = false;
            foreach (var row in _rows.Values.Where(r => r.Token.Group == group))
            {
                var visible = Matches(groupName) || Matches(TokenName(row.Token.Key)) || Matches(row.Token.Key);
                row.Container.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                any |= visible;
            }

            header.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void CommitHex(string key, TextBox box)
    {
        if (_building || DetailThemeId is not { } id)
        {
            return;
        }

        var text = box.Text.Trim();
        if (text.Length == 0)
        {
            SetColor(key, null);
            return;
        }

        if (!text.StartsWith('#'))
        {
            text = "#" + text;
        }

        var current = ThemeManager.PaletteFor(id, Current)[key];
        if (ThemeColors.IsHex(text))
        {
            if (!string.Equals(text, current, StringComparison.OrdinalIgnoreCase))
            {
                SetColor(key, text.ToUpperInvariant());
            }
        }
        else
        {
            box.Text = current;
        }
    }

    /// <summary>Troca (ou, com null, devolve ao tema) uma cor do tema editado, salva e aplica.</summary>
    private void SetColor(string key, string? hex)
    {
        if (DetailThemeId is not { } id)
        {
            return;
        }

        _colorSave.Stop();
        _pendingColor = null;
        _detailMessage = null;
        var a = Current;
        Save(a with { ThemeOverrides = WithColor(a.ThemeOverrides, id, key, hex) });
    }

    private static Dictionary<string, Dictionary<string, string>> WithColor(
        Dictionary<string, Dictionary<string, string>> all, string themeId, string key, string? hex)
    {
        var copy = all.ToDictionary(kv => kv.Key, kv => new Dictionary<string, string>(kv.Value));
        var colors = copy.TryGetValue(themeId, out var existing) ? existing : [];
        if (hex is null)
        {
            colors.Remove(key);
        }
        else
        {
            colors[key] = hex;
        }

        if (colors.Count == 0)
        {
            copy.Remove(themeId);
        }
        else
        {
            copy[themeId] = colors;
        }

        return copy;
    }

    private void OnDetailThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_building)
        {
            return;
        }

        _detailMessage = null;
        RefreshDetails(Current, rebuild: false);
        UpdatePreview(Current);
    }

    private void OnDetailSearch(object sender, TextChangedEventArgs e)
    {
        if (DetailGroups is not null)
        {
            ApplyDetailFilter();
        }
    }

    private void OnDetailRestore(object sender, RoutedEventArgs e)
    {
        if (DetailThemeId is { } id)
        {
            var copy = new Dictionary<string, Dictionary<string, string>>(Current.ThemeOverrides);
            copy.Remove(id);
            _detailMessage = null;
            Save(Current with { ThemeOverrides = copy });
        }
    }

    private void OnDetailCopy(object sender, RoutedEventArgs e)
    {
        if (DetailThemeId is not { } id)
        {
            return;
        }

        var payload = new Dictionary<string, object>
        {
            ["launcherappTheme"] = id,
            ["colors"] = ThemeManager.OverridesFor(id, Current),
        };
        try
        {
            Clipboard.SetText(JsonSerializer.Serialize(payload, ClipboardJson));
            _detailMessage = LocalizationService.Get("Details_Copied");
        }
        catch (System.Runtime.InteropServices.ExternalException)
        {
            // Área de transferência ocupada por outro programa: nada a fazer.
        }

        RefreshDetails(Current, rebuild: false);
    }

    private void OnDetailPaste(object sender, RoutedEventArgs e)
    {
        if (DetailThemeId is not { } id)
        {
            return;
        }

        Dictionary<string, string>? colors = null;
        try
        {
            using var doc = JsonDocument.Parse(Clipboard.GetText());
            if (doc.RootElement.TryGetProperty("colors", out var c) && c.ValueKind == JsonValueKind.Object)
            {
                colors = ThemeTokens.Clean(c.EnumerateObject()
                    .Where(p => p.Value.ValueKind == JsonValueKind.String)
                    .ToDictionary(p => p.Name, p => p.Value.GetString() ?? string.Empty));
            }
        }
        catch (Exception ex) when (ex is JsonException or System.Runtime.InteropServices.ExternalException or ArgumentException)
        {
            colors = null;
        }

        if (colors is null)
        {
            _detailMessage = LocalizationService.Get("Details_PasteInvalid");
            RefreshDetails(Current, rebuild: false);
            return;
        }

        var copy = new Dictionary<string, Dictionary<string, string>>(Current.ThemeOverrides);
        if (colors.Count == 0)
        {
            copy.Remove(id);
        }
        else
        {
            copy[id] = colors;
        }

        _detailMessage = null;
        Save(Current with { ThemeOverrides = copy });
    }

    // ---------- Seletor de cor ----------

    private void OpenColorPopup(FrameworkElement anchor, string key)
    {
        if (DetailThemeId is not { } id)
        {
            return;
        }

        EnsurePopup();
        FlushColor();
        _popupKey = key;
        _popupTitle!.Text = TokenName(key);
        var palette = ThemeManager.PaletteFor(id, Current);
        FillThemeColors(palette);
        ShowInPopup(palette[key]);
        _popup!.PlacementTarget = anchor;
        _popup.IsOpen = true;
    }

    private void CloseColorPopup()
    {
        FlushColor();
        if (_popup is not null)
        {
            _popup.IsOpen = false;
        }
    }

    private void EnsurePopup()
    {
        if (_popup is not null)
        {
            return;
        }

        var stack = new StackPanel { Width = 300 };

        _popupTitle = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 10), TextTrimming = TextTrimming.CharacterEllipsis };
        _popupTitle.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink");
        stack.Children.Add(_popupTitle);

        _popupSample = new Border { Height = 36, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 0, 12) };
        stack.Children.Add(new Border { Background = Checker, CornerRadius = new CornerRadius(6), Child = _popupSample, Margin = new Thickness(0, 0, 0, 0) });

        stack.Children.Add(Caption("Details_Suggestions"));
        var suggestions = new WrapPanel();
        foreach (var hex in Presets.Concat(["#FFFFFF", "#C8C8C8", "#7A7A7A", "#2E2E2E", "#000000", "#00000000"]))
        {
            suggestions.Children.Add(Chip(hex));
        }

        stack.Children.Add(suggestions);
        stack.Children.Add(Caption("Details_ThemeColors"));
        _popupThemeColors = new WrapPanel();
        stack.Children.Add(_popupThemeColors);

        string[] names = ["R", "G", "B", LocalizationService.Get("Details_Alpha")];
        for (var i = 0; i < 4; i++)
        {
            var label = new TextBlock { Text = names[i], Width = 70, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
            var value = new TextBlock { Width = 34, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            value.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink");
            var slider = new Slider { Minimum = 0, Maximum = 255, SmallChange = 1, LargeChange = 16, IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties(slider, names[i]);
            slider.ValueChanged += (_, _) => OnChannelChanged();
            _channels[i] = slider;
            _channelValues[i] = value;
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(label, Dock.Left);
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(label);
            row.Children.Add(value);
            row.Children.Add(slider);
            stack.Children.Add(row);
        }

        var hexRow = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var reset = new Wpf.Ui.Controls.Button { Content = LocalizationService.Get("Details_Reset"), Margin = new Thickness(8, 0, 0, 0) };
        reset.Click += (_, _) =>
        {
            if (_popupKey is { } key)
            {
                SetColor(key, null);
                if (DetailThemeId is { } id)
                {
                    ShowInPopup(ThemeManager.PaletteFor(id, Current)[key]);
                }
            }
        };
        DockPanel.SetDock(reset, Dock.Right);
        _popupHex = new TextBox { MaxLength = 9, ToolTip = LocalizationService.Get("Details_Hex") };
        _popupHex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _popupKey is { } key)
            {
                var text = _popupHex.Text.Trim();
                text = text.StartsWith('#') ? text : "#" + text;
                if (ThemeColors.IsHex(text))
                {
                    ShowInPopup(text.ToUpperInvariant());
                    SetColor(key, text.ToUpperInvariant());
                }

                e.Handled = true;
            }
        };
        hexRow.Children.Add(reset);
        hexRow.Children.Add(_popupHex);
        stack.Children.Add(hexRow);

        var frame = new Border
        {
            Padding = new Thickness(16),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Child = stack,
        };
        frame.SetResourceReference(Border.BackgroundProperty, "Theme.MenuBg");
        frame.SetResourceReference(Border.BorderBrushProperty, "Theme.MenuBorder");
        frame.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "Theme.FontBody");

        _popup = new Popup
        {
            Child = frame,
            StaysOpen = false,
            Placement = PlacementMode.Bottom,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
        };
        _popup.Closed += (_, _) => FlushColor();

        // Dentro da página, para herdar os recursos do tema.
        DetailsPanel.Children.Add(_popup);
    }

    private TextBlock Caption(string key)
    {
        var t = new TextBlock { Text = LocalizationService.Get(key), FontSize = 12, Margin = new Thickness(0, 10, 0, 6) };
        t.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        return t;
    }

    private Button Chip(string hex)
    {
        var chip = new Button
        {
            Width = 24,
            Height = 24,
            Margin = new Thickness(0, 0, 6, 6),
            Style = (Style)FindResource("BareButton"),
            ToolTip = hex,
            Content = new Border
            {
                Background = Checker,
                CornerRadius = new CornerRadius(12),
                Child = new Border
                {
                    Background = new SolidColorBrush(ToColor(hex)),
                    CornerRadius = new CornerRadius(12),
                    BorderThickness = new Thickness(1),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x80, 0x80, 0x80, 0x80)),
                },
            },
        };
        AutomationProperties(chip, hex);
        chip.Click += (_, _) =>
        {
            if (_popupKey is { } key)
            {
                ShowInPopup(hex);
                SetColor(key, hex);
            }
        };
        return chip;
    }

    private void FillThemeColors(IReadOnlyDictionary<string, string> palette)
    {
        _popupThemeColors!.Children.Clear();
        foreach (var hex in ThemeTokens.All.Where(t => t.InheritsFrom is null).Select(t => palette[t.Key]).Distinct(StringComparer.OrdinalIgnoreCase).Take(20))
        {
            _popupThemeColors.Children.Add(Chip(hex));
        }
    }

    private void ShowInPopup(string hex)
    {
        var (a, r, g, b) = ThemeColors.Parse(hex);
        _popupSync = true;
        _channels[0].Value = r;
        _channels[1].Value = g;
        _channels[2].Value = b;
        _channels[3].Value = a;
        _popupSync = false;
        UpdatePopupReadout();
    }

    private string PopupHex()
    {
        var (r, g, b, a) = ((byte)_channels[0].Value, (byte)_channels[1].Value, (byte)_channels[2].Value, (byte)_channels[3].Value);
        return a == 255 ? ThemeColors.ToHex(r, g, b) : $"#{a:X2}{r:X2}{g:X2}{b:X2}";
    }

    private void UpdatePopupReadout()
    {
        var hex = PopupHex();
        _popupSample!.Background = new SolidColorBrush(ToColor(hex));
        _popupHex!.Text = hex;
        for (var i = 0; i < 4; i++)
        {
            _channelValues[i].Text = i == 3
                ? Math.Round(_channels[3].Value / 255 * 100).ToString(CultureInfo.CurrentCulture) + "%"
                : ((int)_channels[i].Value).ToString(CultureInfo.CurrentCulture);
        }
    }

    /// <summary>Arrastar um controle aplica a cor ao vivo, com um pequeno atraso para não salvar a cada pixel.</summary>
    private void OnChannelChanged()
    {
        if (_popupSync || _popupKey is not { } key || DetailThemeId is not { } id)
        {
            return;
        }

        UpdatePopupReadout();
        _pendingColor = (id, key, PopupHex());
        _colorSave.Stop();
        _colorSave.Start();
    }

    private void FlushColor()
    {
        _colorSave.Stop();
        if (_pendingColor is not { } p)
        {
            return;
        }

        _pendingColor = null;
        var a = Current;
        Save(a with { ThemeOverrides = WithColor(a.ThemeOverrides, p.Theme, p.Key, p.Hex) });
    }

    private static Color ToColor(string hex)
    {
        var (a, r, g, b) = ThemeColors.Parse(hex);
        return Color.FromArgb(a, r, g, b);
    }

    /// <summary>Xadrez cinza atrás das amostras, para a transparência aparecer.</summary>
    private static readonly Brush Checker = MakeChecker();

    private static Brush MakeChecker()
    {
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0xFF, 0xFF, 0xFF)), null, new RectangleGeometry(new Rect(0, 0, 12, 12))));
        group.Children.Add(new GeometryDrawing(
            new SolidColorBrush(Color.FromRgb(0xCC, 0xCC, 0xCC)),
            null,
            new GeometryGroup { Children = { new RectangleGeometry(new Rect(0, 0, 6, 6)), new RectangleGeometry(new Rect(6, 6, 6, 6)) } }));
        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 12, 12),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        return brush;
    }
}
