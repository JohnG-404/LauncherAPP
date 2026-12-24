using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LauncherApp.App.Services;
using LauncherApp.Core.Themes;
using LauncherApp.Detection.Wallpapers;
using Microsoft.Win32;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LauncherApp.App.Views;

/// <summary>
/// Abas "Meu tema" (imagens próprias de fundo e vitrine) e "Wallpaper Engine" (papéis de parede instalados,
/// só lidos do disco, nunca copiados).
/// </summary>
public partial class CustomizePage
{
    private readonly Dictionary<string, Border> _weRings = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _dimSave = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private IReadOnlyList<WallpaperProject>? _weBuiltFor;
    private (WallpaperSettings, WallpaperColors, IReadOnlyList<DesktopWallpaper>)? _weShown;
    private (int Background, int Hero) _pendingDim;

    private void InitMedia()
    {
        _dimSave.Tick += (_, _) =>
        {
            if (System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed)
            {
                return; // ainda arrastando
            }

            _dimSave.Stop();
            Save(Current with { BackgroundDim = _pendingDim.Background, HeroDim = _pendingDim.Hero });
        };
    }

    private void RefreshMedia(AppearanceSettings a)
    {
        if (!_dimSave.IsEnabled)
        {
            _pendingDim = (a.BackgroundDim, a.HeroDim);
        }

        BuildSlot(BackgroundSlot, MediaSlot.Background, a.BackgroundImage, a.BackgroundDim);
        BuildSlot(HeroSlot, MediaSlot.Hero, a.HeroImage, a.HeroDim);
        OnlyMine.IsChecked = a.OnlyMine;
        RefreshWallpaperTab(a);
    }

    // ---------- Meu tema ----------

    private void BuildSlot(Panel host, MediaSlot slot, string? image, int dim)
    {
        host.Children.Clear();

        var thumb = new Border { Width = 192, Height = 108, CornerRadius = new CornerRadius(6), ClipToBounds = true, BorderThickness = new Thickness(1) };
        thumb.SetResourceReference(Border.BorderBrushProperty, "Theme.Stroke");
        thumb.SetResourceReference(Border.BackgroundProperty, "Theme.Surface2");
        if (image is not null && LoadThumb(image, 384) is { } bitmap)
        {
            thumb.Child = new Grid
            {
                Children =
                {
                    new Image { Source = bitmap, Stretch = Stretch.UniformToFill },
                    new Border { Background = Brushes.Black, Opacity = dim / 100.0 },
                },
            };
        }
        else
        {
            var empty = new TextBlock { Text = LocalizationService.Get("Mine_Empty"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
            thumb.Child = empty;
        }

        var choose = new Wpf.Ui.Controls.Button { Content = LocalizationService.Get("Mine_Choose"), Icon = new Wpf.Ui.Controls.SymbolIcon(Wpf.Ui.Controls.SymbolRegular.Image24) };
        choose.Click += (_, _) => ChooseImage(slot);
        var remove = new Wpf.Ui.Controls.Button { Content = LocalizationService.Get("Mine_Remove"), Margin = new Thickness(8, 0, 0, 0), IsEnabled = image is not null };
        remove.Click += (_, _) => RemoveImage(slot);

        var dimLabel = new TextBlock { Margin = new Thickness(0, 14, 0, 2), Text = LocalizationService.Format("Mine_Dim", dim) };
        dimLabel.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        var slider = new Slider { Minimum = 0, Maximum = 90, Value = dim, Width = 220, HorizontalAlignment = HorizontalAlignment.Left, IsSnapToTickEnabled = true, TickFrequency = 5 };
        System.Windows.Automation.AutomationProperties.SetName(slider, LocalizationService.Format("Mine_Dim", dim));
        slider.ValueChanged += (_, e) =>
        {
            if (_building)
            {
                return;
            }

            var value = (int)e.NewValue;
            dimLabel.Text = LocalizationService.Format("Mine_Dim", value);
            _pendingDim = slot == MediaSlot.Background ? (value, _pendingDim.Hero) : (_pendingDim.Background, value);
            _dimSave.Stop();
            _dimSave.Start(); // salva quando parar de arrastar
        };

        var controls = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        controls.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { choose, remove } });
        controls.Children.Add(dimLabel);
        controls.Children.Add(slider);

        host.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { thumb, controls } });
    }

    private void ChooseImage(MediaSlot slot)
    {
        var dialog = new OpenFileDialog
        {
            Title = LocalizationService.Get(slot == MediaSlot.Background ? "Mine_Background" : "Mine_Hero"),
            Filter = LocalizationService.Get("Mine_Filter") + "|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true || !MediaService.IsSupportedImage(dialog.FileName))
        {
            return;
        }

        try
        {
            var copy = MediaService.ImportImage(dialog.FileName, slot);
            Save(slot == MediaSlot.Background ? Current with { BackgroundImage = copy } : Current with { HeroImage = copy });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Windows.MessageBox.Show(LocalizationService.Format("Mine_CopyFailed", ex.Message), "LauncherAPP");
        }
    }

    private void RemoveImage(MediaSlot slot)
    {
        Save(slot == MediaSlot.Background ? Current with { BackgroundImage = null } : Current with { HeroImage = null });
        MediaService.DeleteOld(slot == MediaSlot.Background ? "fundo-" : "vitrine-", keep: null);
    }

    private void OnOnlyMine(object sender, RoutedEventArgs e)
    {
        if (!_building)
        {
            Save(Current with { OnlyMine = OnlyMine.IsChecked == true });
        }
    }

    // ---------- Wallpaper Engine ----------

    private void RefreshWallpaperTab(AppearanceSettings a)
    {
        var media = MediaService.Instance;
        var we = a.Wallpaper;
        var wallpapers = media.Wallpapers;
        var installed = media.InstallDir is not null;

        WeStatus.Text = installed
            ? LocalizationService.Format("We_Found", wallpapers.Count)
            : wallpapers.Count > 0 ? LocalizationService.Format("We_FoundNoApp", wallpapers.Count) : LocalizationService.Get("We_NotFound");
        WeStore.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;

        WeEnabled.IsChecked = we.Enabled;
        WeOptions.IsEnabled = we.Enabled;
        WeOptions.Opacity = we.Enabled ? 1 : 0.5;
        _weShown = (we, ThemeManager.WallpaperColors, media.Monitors);
        BuildWallpaperLook(we);
        BuildMonitors(we, media.Monitors);
        WeMute.IsChecked = we.Mute;
        WePause.IsChecked = we.PauseWhenGame;
        WeFollow.IsChecked = we.FollowDesktop;

        if (!ReferenceEquals(_weBuiltFor, wallpapers))
        {
            BuildWallpaperGrid(wallpapers);
        }

        foreach (var (folder, ring) in _weRings)
        {
            var selected = string.Equals(folder, we.Folder, StringComparison.OrdinalIgnoreCase);
            ring.BorderThickness = new Thickness(selected ? 3 : 1);
            ring.SetResourceReference(Border.BorderBrushProperty, selected ? "Theme.Accent" : "Theme.Stroke");
        }

        UpdateWallpaperMessage();
    }

    private void OnMediaChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (_weShown == (Current.Wallpaper, ThemeManager.WallpaperColors, MediaService.Instance.Monitors))
        {
            UpdateWallpaperMessage();
            return;
        }

        // As cores chegam depois da escolha, quando a arte termina de ser lida; os monitores, quando o config.json é lido.
        _building = true;
        try
        {
            RefreshWallpaperTab(Current);
        }
        finally
        {
            _building = false;
        }
    });

    /// <summary>O que está aparecendo agora. Muda também quando a arte termina de carregar, depois da escolha.</summary>
    private void UpdateWallpaperMessage()
    {
        var media = MediaService.Instance;
        var we = Current.Wallpaper;
        var current = we.Folder is null ? null : WallpaperLibrary.Read(we.Folder, isOwn: false);
        var art = media.Art is { } loaded && string.Equals(loaded.Folder, we.Folder, StringComparison.OrdinalIgnoreCase) ? loaded : null;
        WeMessage.Text = current is null
            ? LocalizationService.Get("We_NoneChosen")
            : current.Animates ? LocalizationService.Format(MediaService.WindowsAnimationsOff ? "We_ChosenPaused" : "We_ChosenAnimated", current.Title, TypeName(current.Type))
            : art?.Image is { } image ? LocalizationService.Format("We_ChosenFull", current.Title, TypeName(current.Type), image.PixelWidth, image.PixelHeight)
            : LocalizationService.Format("We_ChosenStill", current.Title, TypeName(current.Type));
    }

    /// <summary>Cores lidas do papel de parede e o que dá para escolher por cima delas: tom, estilo, escurecimento e cobertura dos painéis.</summary>
    private void BuildWallpaperLook(WallpaperSettings we)
    {
        WeLook.Children.Clear();

        var colors = ThemeManager.WallpaperColors;
        var look = ThemeManager.WallpaperLook(we);
        var shown = look.Light
            ? new[] { (colors.LightBase, "We_ColorBase"), (colors.LightAccent, "We_ColorAccent"), (colors.LightSecond, "We_ColorSecond") }
            : [(colors.Base, "We_ColorBase"), (colors.Accent, "We_ColorAccent"), (colors.Second, "We_ColorSecond")];
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        foreach (var (hex, label) in shown[2].Item1 == shown[1].Item1 ? shown[..2] : shown)
        {
            var (_, r, g, b) = ThemeColors.Parse(hex);
            var dot = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = new SolidColorBrush(Color.FromRgb(r, g, b)), BorderThickness = new Thickness(1) };
            dot.SetResourceReference(Border.BorderBrushProperty, "Theme.Stroke");
            var text = new TextBlock { Text = $"{LocalizationService.Get(label)} {hex}", Margin = new Thickness(8, 0, 20, 0), VerticalAlignment = VerticalAlignment.Center };
            text.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
            row.Children.Add(dot);
            row.Children.Add(text);
        }

        WeLook.Children.Add(row);

        var auto = LocalizationService.Get("We_Auto");
        WeLook.Children.Add(Choice(
            "We_Tone",
            [
                (WallpaperTone.Auto.ToString(), $"{auto} ({LocalizationService.Get(colors.IsLight ? "We_ToneLight" : "We_ToneDark").ToLower(CultureInfo.CurrentCulture)})"),
                (WallpaperTone.Dark.ToString(), LocalizationService.Get("We_ToneDark")),
                (WallpaperTone.Light.ToString(), LocalizationService.Get("We_ToneLight")),
            ],
            we.Tone.ToString(),
            id => Current.Wallpaper with { Tone = Enum.Parse<WallpaperTone>(id) }));
        WeLook.Children.Add(Choice(
            "We_Style",
            [("", $"{auto} ({StyleName(ThemeManager.WallpaperLook(we with { Style = null }).Style)})"), .. WallpaperStyle.All.Select(s => (s, StyleName(s)))],
            WallpaperStyle.Exists(we.Style) ? we.Style! : "",
            id => Current.Wallpaper with { Style = id.Length == 0 ? null : id }));

        var autoLook = new CheckBox { Content = LocalizationService.Get("We_AutoLook"), IsChecked = we.UsesAutoLook, Margin = new Thickness(0, 14, 0, 0) };
        autoLook.SetResourceReference(ForegroundProperty, "Theme.Ink");
        System.Windows.Automation.AutomationProperties.SetAutomationId(autoLook, "WeAutoLook");

        // Mexer num dos dois guarda os valores que estão na tela: o outro não pula.
        var (dim, glass) = ((int)Math.Round(look.Dim * 100), (int)Math.Round(look.Glass * 100));
        autoLook.Click += (_, _) => Save(Current with { Wallpaper = Current.Wallpaper with { AutoLook = autoLook.IsChecked == true, Dim = dim, Glass = glass } });
        WeLook.Children.Add(autoLook);
        WeLook.Children.Add(LookSlider("We_Dim", dim, 0, 90, v => Current.Wallpaper with { AutoLook = false, Dim = v, Glass = glass }));
        WeLook.Children.Add(LookSlider("We_Glass", glass, 20, 95, v => Current.Wallpaper with { AutoLook = false, Dim = dim, Glass = v }));
    }

    /// <summary>De qual monitor copiar. Mostra o que está em cada um, porque o número do Wallpaper Engine nem sempre é o do Windows.</summary>
    private void BuildMonitors(WallpaperSettings we, IReadOnlyList<DesktopWallpaper> monitors)
    {
        WeMonitor.Children.Clear();
        if (monitors.Count < 2)
        {
            return;
        }

        var options = monitors.Select(m =>
        {
            var title = m.Folder is null ? null : WallpaperLibrary.Read(m.Folder, isOwn: false)?.Title;
            var name = LocalizationService.Format("We_MonitorN", m.Index + 1);
            return (m.Monitor, title is null ? name : $"{name}: {title}");
        }).ToList();
        WeMonitor.Children.Add(Choice(
            "We_Monitor",
            options,
            monitors.Any(m => m.Monitor == we.Monitor) ? we.Monitor! : monitors[0].Monitor,
            id => Current.Wallpaper with { Monitor = id, FollowDesktop = true }));
    }

    private static string StyleName(string id) => LocalizationService.Get(id == ThemeCatalog.Wallpaper ? "We_StyleGlass" : "ThemeName_" + id);

    private StackPanel Choice(string key, IReadOnlyList<(string Id, string Text)> options, string selected, Func<string, WallpaperSettings> apply)
    {
        var label = new TextBlock { Margin = new Thickness(0, 12, 0, 4), Text = LocalizationService.Get(key) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        var box = new ComboBox { Width = 320, HorizontalAlignment = HorizontalAlignment.Left };
        System.Windows.Automation.AutomationProperties.SetName(box, label.Text);
        System.Windows.Automation.AutomationProperties.SetAutomationId(box, key.Replace("_", "", StringComparison.Ordinal) + "Box");
        foreach (var (id, text) in options)
        {
            box.Items.Add(new ComboBoxItem { Content = text, Tag = id, IsSelected = id == selected });
        }

        box.SelectionChanged += (_, _) =>
        {
            if (!_building && box.SelectedItem is ComboBoxItem { Tag: string id } && id != selected)
            {
                // Depois que a lista fechar: salvar refaz esta parte da página.
                Dispatcher.BeginInvoke(() => Save(Current with { Wallpaper = apply(id) }));
            }
        };
        return new StackPanel { Children = { label, box } };
    }

    private StackPanel LookSlider(string key, int value, int min, int max, Func<int, WallpaperSettings> apply)
    {
        var label = new TextBlock { Margin = new Thickness(0, 12, 0, 2), Text = LocalizationService.Format(key, value) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        var slider = new Slider { Minimum = min, Maximum = max, Value = value, Width = 260, HorizontalAlignment = HorizontalAlignment.Left, IsSnapToTickEnabled = true, TickFrequency = 5 };
        System.Windows.Automation.AutomationProperties.SetName(slider, LocalizationService.Format(key, value));
        slider.ValueChanged += (_, e) =>
        {
            if (!_building)
            {
                label.Text = LocalizationService.Format(key, (int)e.NewValue);
            }
        };

        // Salva ao soltar: cada gravação reaplica o tema na janela inteira.
        slider.PreviewMouseLeftButtonUp += (_, _) => SaveLook(slider, value, apply);
        slider.KeyUp += (_, _) => SaveLook(slider, value, apply);
        return new StackPanel { Children = { label, slider } };
    }

    private void SaveLook(Slider slider, int start, Func<int, WallpaperSettings> apply)
    {
        if (_building || (int)slider.Value == start)
        {
            return;
        }

        var updated = apply((int)slider.Value);
        if (updated != Current.Wallpaper)
        {
            Save(Current with { Wallpaper = updated });
        }
    }

    private void BuildWallpaperGrid(IReadOnlyList<WallpaperProject> wallpapers)
    {
        _weBuiltFor = wallpapers;
        _weRings.Clear();
        WeGrid.Children.Clear();

        var pending = new List<(Image Target, string File)>();
        foreach (var w in wallpapers)
        {
            var image = new Image { Stretch = Stretch.UniformToFill };
            if (w.PreviewFile is { } preview)
            {
                pending.Add((image, preview));
            }

            var badge = new Border { Padding = new Thickness(6, 1, 6, 1), CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(6) };
            badge.SetResourceReference(Border.BackgroundProperty, w.Animates ? "Theme.Accent" : "Theme.Surface2");
            var badgeText = new TextBlock { Text = TypeName(w.Type) + (w.IsOwn ? " · " + LocalizationService.Get("We_Own") : ""), FontSize = 10 };
            badgeText.SetResourceReference(TextBlock.ForegroundProperty, w.Animates ? "Theme.OnAccent" : "Theme.Ink");
            badge.Child = badgeText;

            var title = new TextBlock { Text = w.Title, Margin = new Thickness(2, 6, 2, 0), TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12 };
            title.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink");

            var ring = new Border { CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1) };
            ring.SetResourceReference(Border.BorderBrushProperty, "Theme.Stroke");
            var thumb = new Grid { Height = 90, ClipToBounds = true };
            thumb.SetResourceReference(Panel.BackgroundProperty, "Theme.Surface2");
            thumb.Children.Add(image);
            thumb.Children.Add(badge);
            thumb.Children.Add(ring);
            _weRings[w.Folder] = ring;

            var card = new StackPanel { Width = 160, Children = { thumb, title } };
            var button = new System.Windows.Controls.Button
            {
                Content = card,
                Margin = new Thickness(0, 0, 12, 14),
                Style = (Style)FindResource("BareButton"),
                ToolTip = w.Title,
            };
            System.Windows.Automation.AutomationProperties.SetName(button, w.Title);
            var folder = w.Folder;
            button.Click += (_, _) => ChooseWallpaper(folder);
            WeGrid.Children.Add(button);
        }

        if (wallpapers.Count == 0)
        {
            var empty = new TextBlock { Text = LocalizationService.Get("We_Empty"), TextWrapping = TextWrapping.Wrap };
            empty.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
            WeGrid.Children.Add(empty);
        }

        _ = LoadThumbsAsync(pending, wallpapers);
    }

    /// <summary>As prévias podem ser centenas: lê fora da tela, pequenas, e coloca conforme ficam prontas.</summary>
    private async Task LoadThumbsAsync(List<(Image Target, string File)> pending, IReadOnlyList<WallpaperProject> builtFor)
    {
        foreach (var chunk in pending.Chunk(12))
        {
            var loaded = await Task.Run(() => chunk.Select(p => (p.Target, Bitmap: LoadThumb(p.File, 320))).ToList());
            if (!ReferenceEquals(_weBuiltFor, builtFor))
            {
                return; // a lista foi relida enquanto carregava
            }

            foreach (var (target, bitmap) in loaded)
            {
                target.Source = bitmap;
            }
        }
    }

    /// <summary>Miniatura congelada (primeiro quadro, se for GIF), sem prender o arquivo.</summary>
    private static BitmapSource? LoadThumb(string file, int width)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(file);
            bitmap.DecodePixelWidth = width;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string TypeName(WallpaperType type) => LocalizationService.Get("We_Type" + type);

    /// <summary>Escolher um na lista para de acompanhar a área de trabalho: senão ela trocaria de volta.</summary>
    private void ChooseWallpaper(string folder, bool follow = false)
    {
        var a = Current;
        Save(a with { Wallpaper = a.Wallpaper with { Enabled = true, Folder = folder, FollowDesktop = follow } });
    }

    private void OnWeOption(object sender, RoutedEventArgs e)
    {
        if (_building)
        {
            return;
        }

        var a = Current;
        Save(a with
        {
            Wallpaper = a.Wallpaper with
            {
                Enabled = WeEnabled.IsChecked == true,
                Mute = WeMute.IsChecked == true,
                PauseWhenGame = WePause.IsChecked == true,
                FollowDesktop = WeFollow.IsChecked == true,
            },
        });
    }

    private async void OnWeUseDesktop(object sender, RoutedEventArgs e)
    {
        var folder = await MediaService.Instance.CurrentDesktopWallpaperAsync();
        if (folder is null || !Directory.Exists(folder))
        {
            WeMessage.Text = LocalizationService.Get("We_DesktopUnknown");
            return;
        }

        ChooseWallpaper(folder, follow: true);
    }

    private void OnWeRefresh(object sender, RoutedEventArgs e)
    {
        MediaService.Instance.RefreshWallpapers();
        Refresh();
    }

    private void OnWeStore(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("steam://store/" + WallpaperLibrary.AppId) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Process.Start(new ProcessStartInfo("https://store.steampowered.com/app/" + WallpaperLibrary.AppId) { UseShellExecute = true });
        }
    }
}
