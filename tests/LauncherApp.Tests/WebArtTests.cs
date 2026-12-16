using LauncherApp.Core.Models;
using LauncherApp.Data;
using LauncherApp.Detection.Art;
using LauncherApp.Detection.Icons;

namespace LauncherApp.Tests;

public class WebArtTests
{
    [Theory]
    [InlineData("GIMP 3.2.4", "GIMP")]
    [InlineData("Microsoft 365 - en-us", "Microsoft 365")]
    [InlineData("Rustup: the Rust toolchain installer", "Rustup")]
    [InlineData("Arena Breakout: Infinite", "Arena Breakout: Infinite")]
    [InlineData("Overwatch®", "Overwatch")]
    [InlineData("Git LFS version 3.7.1", "Git LFS")]
    [InlineData("Python 3.12.4 (64-bit)", "Python")]
    [InlineData("Unity 6000.3.10f1", "Unity")]
    [InlineData("Path of Exile 2", "Path of Exile 2")]
    public void Clean_name_drops_version_locale_and_description(string name, string expected) =>
        Assert.Equal(expected, ArtNames.Clean(name));

    [Theory]
    [InlineData("NVIDIA Corporation", "NVIDIA")]
    [InlineData("Google LLC", "Google")]
    [InlineData("Riot Games, Inc.", "Riot Games")]
    [InlineData("Valve", "Valve")]
    public void Publisher_drops_company_suffix(string publisher, string expected) =>
        Assert.Equal(expected, ArtNames.Publisher(publisher));

    [Fact]
    public void Title_match_ignores_parenthesis_case_and_publisher_prefix()
    {
        Assert.True(ArtNames.TitleMatches("Blender (software)", "Blender"));
        Assert.True(ArtNames.TitleMatches("Osu!", "osu!"));
        Assert.True(ArtNames.TitleMatches("Edge", "Microsoft Edge", "Microsoft Corporation"));
        Assert.False(ArtNames.TitleMatches("Photograph", "Fotos"));
        Assert.False(ArtNames.TitleMatches("Steam engine", "Steam"));
    }

    [Fact]
    public void Wikipedia_search_and_page_are_parsed()
    {
        Assert.Equal(["Osu!", "Osu! Tatakae! Ouendan"], WebArtSources.ParseWikipediaSearch("""
            {"query":{"search":[{"title":"Osu!"},{"title":"Osu! Tatakae! Ouendan"}]}}
            """));

        var page = WebArtSources.ParseWikipediaPage("""
            {"query":{"pages":[{"title":"Valorant","pageprops":{"wikibase_item":"Q65059034"},
             "original":{"source":"https://upload.wikimedia.org/wikipedia/en/b/ba/Valorant_cover.jpg","width":256,"height":363}}]}}
            """);
        Assert.Equal(new WikiPage("Valorant", "Q65059034", "https://upload.wikimedia.org/wikipedia/en/b/ba/Valorant_cover.jpg", 256, 363), page);

        Assert.Null(WebArtSources.ParseWikipediaPage("""{"query":{"pages":[{"title":"Blender","pageprops":{"disambiguation":"","wikibase_item":"Q1"}}]}}"""));
        Assert.Null(WebArtSources.ParseWikipediaPage("""{"query":{"pages":[{"title":"Xyz","missing":true}]}}"""));
    }

    [Fact]
    public void Wikidata_prefers_preferred_rank_and_skips_deprecated()
    {
        var art = WebArtSources.ParseWikidata("""
            {"entities":{"Q1":{"claims":{
              "P154":[{"rank":"deprecated","mainsnak":{"datavalue":{"value":"Old.svg"}}},
                      {"rank":"normal","mainsnak":{"datavalue":{"value":"Logo.svg"}}}],
              "P2910":[{"rank":"normal","mainsnak":{"datavalue":{"value":"Icon a.png"}}},
                       {"rank":"preferred","mainsnak":{"datavalue":{"value":"Icon b.svg"}}}],
              "P856":[{"rank":"normal","mainsnak":{"datavalue":{"value":"https://example.org/"}}}]}}}}
            """, "Q1");

        Assert.Equal(new WikidataArt("Icon b.svg", "Logo.svg", "https://example.org/"), art);
        Assert.Equal(
            "https://commons.wikimedia.org/wiki/Special:FilePath/Icon_b.svg?width=512",
            WebArtSources.CommonsFile("Icon b.svg", 512));
    }

    [Fact]
    public void Steam_store_search_needs_matching_name()
    {
        const string json = """{"total":2,"items":[{"id":1,"name":"Control Ultimate Edition"},{"id":3015010,"name":"CONTROL Resonant"}]}""";
        Assert.Equal("3015010", WebArtSources.ParseSteamStoreSearch(json, "CONTROL Resonant"));
        Assert.Null(WebArtSources.ParseSteamStoreSearch(json, "Fortnite"));

        Assert.Equal(
            "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/3015010/abc/header.jpg",
            WebArtSources.ParseSteamHeader("""{"3015010":{"success":true,"data":{"header_image":"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/3015010/abc/header.jpg"}}}""", "3015010"));
    }

    [Fact]
    public void Site_icons_are_sorted_by_size_and_skip_svg()
    {
        const string html = """
            <link rel="icon" href="/favicon-32.png" sizes="32x32">
            <link rel="icon" type="image/svg+xml" href="/icon.svg">
            <link rel='apple-touch-icon' href='https://cdn.example.org/touch.png'>
            <link rel="icon" sizes="192x192 512x512" href="img/big.png">
            <link rel="mask-icon" href="/mask.png">
            """;
        var icons = WebArtSources.ParseSiteIcons(html, new Uri("https://example.org/app/"));

        Assert.Equal(
            ["https://example.org/app/img/big.png", "https://cdn.example.org/touch.png", "https://example.org/favicon-32.png"],
            icons.Select(i => i.Url.ToString()));
        Assert.Equal([512, 180, 32], icons.Select(i => i.Size));
    }

    [Fact]
    public void Icon_resource_size_reads_ico_and_group_headers()
    {
        // ICONDIR com 16 px e 256 px (0 = 256)
        var ico = new byte[6 + (2 * 16)];
        ico[2] = 1;
        ico[4] = 2;
        ico[6] = 16;
        ico[7] = 16;
        ico[22] = 0;
        ico[23] = 0;
        Assert.Equal(256, IconQuality.MaxIconSize(ico, group: false));

        // GRPICONDIR só com 32 px
        var group = new byte[6 + 14];
        group[2] = 1;
        group[4] = 1;
        group[6] = 32;
        group[7] = 32;
        Assert.Equal(32, IconQuality.MaxIconSize(group, group: true));

        Assert.Equal(0, IconQuality.MaxIconSize([1, 2, 3], group: false));
    }

    [Fact]
    public void Small_icon_inside_frame_has_low_content_ratio()
    {
        var size = 100;
        var bgra = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var i = ((y * size) + x) * 4;
                var frame = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                var dot = x is >= 45 and < 55 && y is >= 45 and < 55;
                bgra[i + 3] = (byte)(dot ? 255 : frame ? 40 : 0);
            }
        }

        var ratio = IconQuality.ContentRatio(new IconPixels(size, size, bgra));
        Assert.True(ratio < IconQuality.MinContentRatio, $"ratio {ratio}");
    }

    [Fact]
    public void Fingerprint_distance_tolerates_small_differences()
    {
        var a = Solid(64, 200, 100, 50);
        var b = Solid(64, 202, 101, 49);
        var c = Solid(64, 20, 220, 30);
        Assert.True(IconQuality.Distance(IconQuality.Fingerprint(a), IconQuality.Fingerprint(b)) < 0.08);
        Assert.True(IconQuality.Distance(IconQuality.Fingerprint(a), IconQuality.Fingerprint(c)) > 0.5);
    }

    [Fact]
    public void Normalize_resizes_to_256_and_rounds_opaque_squares()
    {
        var card = IconFraming.NormalizeForCard(Solid(128, 10, 20, 30));
        Assert.NotNull(card);
        Assert.Equal(256, card.Value.Width);
        Assert.Equal(0, card.Value.Bgra[3]); // canto arredondado
        var center = ((128 * 256) + 128) * 4;
        Assert.Equal(255, card.Value.Bgra[center + 3]);
        Assert.InRange(card.Value.Bgra[center], 9, 11);

        var down = IconFraming.Resize(Solid(512, 50, 60, 70), 256);
        Assert.Equal(256, down.Width);
        Assert.Equal(60, down.Bgra[1]);
    }

    [Fact]
    public void Web_art_is_saved_and_display_icon_prefers_custom_then_web()
    {
        using var temp = new TempDir();
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.Initialize(); // segunda vez não faz nada

        var at = new DateTimeOffset(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
        Assert.Null(repo.GetWebArt("osu", "icon"));
        repo.SaveWebArt(new WebArtRecord("osu", "icon", null, null, null, at));
        Assert.Equal(new WebArtRecord("osu", "icon", null, null, null, at), repo.GetWebArt("osu", "icon"));
        repo.SaveWebArt(new WebArtRecord("osu", "icon", @"C:\a.png", "wikimedia", "https://x", at));
        Assert.Equal(@"C:\a.png", repo.GetWebArt("osu", "icon")!.Path);

        repo.ApplyScan([new AppEntry { Source = AppSource.Registry, SourceId = "osu", Name = "osu!" }], at);
        var key = AppKeys.For(AppSource.Registry, "osu");
        repo.SetIconPath(key, @"C:\local.png");
        Assert.Equal(@"C:\local.png", repo.GetAll()[0].DisplayIcon);

        repo.SetWebIcon(key, @"C:\web.png");
        Assert.Equal(@"C:\web.png", repo.GetAll()[0].DisplayIcon);

        repo.SetWebIcon(key, "");
        Assert.Equal(@"C:\local.png", repo.GetAll()[0].DisplayIcon);

        repo.SetCustomIcon(key, @"C:\mine.png");
        Assert.Equal(@"C:\mine.png", repo.GetAll()[0].DisplayIcon);
    }

    private static IconPixels Solid(int size, byte b, byte g, byte r)
    {
        var bgra = new byte[size * size * 4];
        for (var i = 0; i < bgra.Length; i += 4)
        {
            bgra[i] = b;
            bgra[i + 1] = g;
            bgra[i + 2] = r;
            bgra[i + 3] = 255;
        }

        return new IconPixels(size, size, bgra);
    }
}
