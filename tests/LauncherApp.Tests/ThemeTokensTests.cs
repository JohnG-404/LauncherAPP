using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using LauncherApp.Core.Themes;

namespace LauncherApp.Tests;

public class ThemeTokensTests
{
    [Fact]
    public void Without_changes_the_basic_colors_are_the_theme_palette()
    {
        foreach (var theme in ThemeCatalog.All)
        {
            var palette = ThemeCatalog.Palette(theme.Id);
            var resolved = ThemeTokens.Resolve(theme.Id);
            foreach (var (key, hex) in palette)
            {
                Assert.Equal(hex, resolved[key]);
            }

            Assert.All(ThemeTokens.All, t => Assert.True(ThemeColors.IsHex(resolved[t.Key]), $"{theme.Id}.{t.Key}"));
        }
    }

    [Fact]
    public void Every_palette_color_is_editable_and_keys_are_unique()
    {
        var keys = ThemeTokens.All.Select(t => t.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        Assert.All(ThemeCatalog.Palette(ThemeCatalog.Neutro).Keys, k => Assert.Contains(k, keys));
    }

    [Fact]
    public void Pieces_follow_their_basic_color_until_changed()
    {
        var accent = ThemeTokens.Resolve(ThemeCatalog.Neutro, null, new Dictionary<string, string> { ["Accent"] = "#ff0000" });
        Assert.Equal("#FF0000", accent["Accent"]);
        Assert.Equal("#FF0000", accent["ChipActiveBg"]);
        Assert.Equal("#FF0000", accent["HeroPlayBg"]);
        Assert.Equal("#FF0000", accent["PrimaryButtonBg"]);

        var both = ThemeTokens.Resolve(ThemeCatalog.Neutro, null, new Dictionary<string, string> { ["Accent"] = "#FF0000", ["ChipActiveBg"] = "#00FF00" });
        Assert.Equal("#00FF00", both["ChipActiveBg"]);
        Assert.Equal("#FF0000", both["HeroPlayBg"]);

        var hero = ThemeTokens.Resolve(ThemeCatalog.Neutro, null, new Dictionary<string, string> { ["HeroInk"] = "#000000" });
        Assert.Equal("#1F000000", hero["HeroButton"]);
        Assert.Equal("#000000", hero["HeroButtonInk"]);
    }

    [Fact]
    public void Invalid_changes_are_ignored()
    {
        var resolved = ThemeTokens.Resolve(ThemeCatalog.Caderno, null, new Dictionary<string, string> { ["Bg"] = "azul", ["Nope"] = "#123456" });
        Assert.Equal(ThemeCatalog.Palette(ThemeCatalog.Caderno)["Bg"], resolved["Bg"]);
        Assert.False(resolved.ContainsKey("Nope"));

        var clean = ThemeTokens.Clean(new Dictionary<string, string> { ["Bg"] = "#abcdef", ["Ink"] = "x", ["Nope"] = "#123456", ["HeroOverlay"] = "#80112233" });
        Assert.Equal(new Dictionary<string, string> { ["Bg"] = "#ABCDEF", ["HeroOverlay"] = "#80112233" }, clean);
    }

    [Fact]
    public void A_piece_only_inherits_from_a_color_defined_before_it()
    {
        var seen = new HashSet<string>(ThemeCatalog.Palette(ThemeCatalog.Neutro).Keys);
        foreach (var token in ThemeTokens.All)
        {
            if (token.InheritsFrom is { } parent)
            {
                Assert.True(seen.Contains(parent) && ThemeTokens.Exists(parent), $"{token.Key} herda de {parent}");
            }

            seen.Add(token.Key);
        }
    }

    [Fact]
    public void Every_color_and_group_has_a_name_in_both_languages()
    {
        foreach (var file in new[] { "Strings.pt-BR.xaml", "Strings.en.xaml" })
        {
            var keys = XDocument.Load(Path.Combine(AppFolder(), "Resources", file)).Root!.Elements()
                .Select(e => e.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value)
                .ToHashSet();
            Assert.All(ThemeTokens.All, t => Assert.Contains("Token_" + t.Key, keys));
            Assert.All(Enum.GetNames<TokenGroup>(), g => Assert.Contains("TokenGroup_" + g, keys));
        }
    }

    /// <summary>Um "Theme.X" que não existe deixa a peça sem cor (transparente) sem erro nenhum; aqui ele quebra o teste.</summary>
    [Fact]
    public void Every_theme_resource_used_by_the_app_exists()
    {
        var folder = AppFolder();
        var defined = new HashSet<string>(ThemeTokens.All.Select(t => t.Key)) { "TextureBrush", "AccentColor", "SolidBg", "PageBg", "PageTopBg", "PageShelvesBg", "StageOverlay", "Items", "SelectedItem" };
        foreach (var theme in Directory.GetFiles(Path.Combine(folder, "Themes"), "*.xaml"))
        {
            foreach (var e in XDocument.Load(theme).Root!.Elements())
            {
                if (e.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value is { } key && key.StartsWith("Theme.", StringComparison.Ordinal))
                {
                    defined.Add(key["Theme.".Length..]);
                }
            }
        }

        var used = Directory.GetFiles(folder, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".xaml", StringComparison.Ordinal) || f.EndsWith(".cs", StringComparison.Ordinal))
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "\"Theme\\.([A-Za-z0-9]+)\"|DynamicResource Theme\\.([A-Za-z0-9]+)")
                .Select(m => (File: Path.GetFileName(f), Key: m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)))
            .Where(x => !defined.Contains(x.Key))
            .Select(x => $"{x.File}: Theme.{x.Key}")
            .Distinct()
            .ToList();
        Assert.Empty(used);
    }

    private static string AppFolder([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", "src", "LauncherApp.App"));
}
