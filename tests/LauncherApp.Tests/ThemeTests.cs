using LauncherApp.Core.Themes;

namespace LauncherApp.Tests;

public class ThemeTests
{
    [Fact]
    public void Contrast_matches_wcag_extremes()
    {
        Assert.Equal(21, ThemeColors.Contrast("#000000", "#FFFFFF"), 1);
        Assert.Equal(1, ThemeColors.Contrast("#8AB4F8", "#8AB4F8"), 3);
    }

    [Fact]
    public void Mix_and_alpha()
    {
        Assert.Equal("#808080", ThemeColors.Mix("#000000", "#FFFFFF", 0.5));
        Assert.Equal("#80FFB000", ThemeColors.WithAlpha("#FFB000", 0.5));
        Assert.Equal((128, 255, 176, 0), ThemeColors.Parse("#80FFB000"));
    }

    [Fact]
    public void Every_theme_defines_the_same_palette_keys()
    {
        var keys = ThemeCatalog.Palette(ThemeCatalog.Neutro).Keys.OrderBy(k => k).ToList();
        foreach (var theme in ThemeCatalog.All)
        {
            var palette = ThemeCatalog.Palette(theme.Id);
            Assert.Equal(keys, palette.Keys.OrderBy(k => k).ToList());
            Assert.All(palette.Values, v => Assert.True(ThemeColors.IsHex(v), $"{theme.Id}: {v}"));
        }
    }

    [Fact]
    public void Accent_mode_picks_the_right_color()
    {
        var each = new Dictionary<string, string> { [ThemeCatalog.Nave] = "#ff4fd8" };
        Assert.Equal("#FFB000", ThemeCatalog.AccentFor(ThemeCatalog.Terminal, AccentMode.Original, "#FF0000", each));
        Assert.Equal("#FF0000", ThemeCatalog.AccentFor(ThemeCatalog.Terminal, AccentMode.One, "#ff0000", each));
        Assert.Equal("#FF4FD8", ThemeCatalog.AccentFor(ThemeCatalog.Nave, AccentMode.Each, null, each));
        Assert.Equal("#FFB000", ThemeCatalog.AccentFor(ThemeCatalog.Terminal, AccentMode.Each, null, each));
    }

    [Fact]
    public void Terminal_palette_follows_the_accent()
    {
        var green = ThemeCatalog.Palette(ThemeCatalog.Terminal, "#33FF66");
        Assert.Equal("#33FF66", green["Ink"]);
        Assert.Equal(ThemeColors.Mix("#33FF66", "#000000", 0.89), green["Bg"]);
    }

    [Fact]
    public void Dark_accent_warns_on_dark_themes_and_light_accent_on_caderno()
    {
        var dark = ThemeCatalog.LowContrast(AccentMode.One, "#1A1A2E", null);
        Assert.Contains(ThemeCatalog.Neutro, dark);
        Assert.Contains(ThemeCatalog.Nave, dark);
        Assert.DoesNotContain(ThemeCatalog.Caderno, dark);

        var light = ThemeCatalog.LowContrast(AccentMode.One, "#FFF176", null);
        Assert.Contains(ThemeCatalog.Caderno, light);
        Assert.Empty(ThemeCatalog.LowContrast(AccentMode.Original, "#000000", null));
    }

    [Fact]
    public void On_accent_ink_flips_for_dark_colors()
    {
        Assert.Equal("#FFFFFF", ThemeCatalog.Palette(ThemeCatalog.Neutro, "#2B4C9B")["OnAccent"]);
        Assert.Equal("#0F1115", ThemeCatalog.Palette(ThemeCatalog.Neutro, "#8AB4F8")["OnAccent"]);
    }
}
