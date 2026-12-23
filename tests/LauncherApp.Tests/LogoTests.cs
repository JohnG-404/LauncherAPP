using LauncherApp.Detection.Art;
using LauncherApp.Detection.Icons;

namespace LauncherApp.Tests;

public class LogoTests
{
    [Theory]
    [InlineData("Discord", "Discord Inc.", "discord")]
    [InlineData("Steam Client Service", "Valve Corporation", "steam")]
    [InlineData("Docker Desktop", "Docker Inc.", "docker")]
    [InlineData("OneDrive", "Microsoft Corporation", "microsoft-onedrive")]
    [InlineData("Microsoft Visual Studio Code (User)", "Microsoft Corporation", "visual-studio-code")]
    [InlineData("osu!", "ppy Pty Ltd", "osu")]
    [InlineData("Python 3.12", "Python Software Foundation", "python")]
    [InlineData("Rustup: the Rust toolchain installer", null, "rust")]
    [InlineData("GitHub CLI", "GitHub, Inc.", "github")]
    public void Catalog_finds_the_app_logo(string name, string? publisher, string slug) =>
        Assert.Equal(slug, LogoCatalog.FindProduct(ArtNames.Clean(name), publisher));

    [Theory]
    [InlineData("Arquivos", "Microsoft Corporation")]
    [InlineData("Files", null)] // genérico: fora da lista
    [InlineData("Git LFS", "GitHub, Inc.")] // não é o Git
    [InlineData("Craft Anything", "Learning Machines LLC")]
    [InlineData("Launcher", null)]
    [InlineData("Marcador de Mídias", "marcador")]
    public void Catalog_does_not_guess(string name, string? publisher) =>
        Assert.Null(LogoCatalog.FindProduct(name, publisher));

    [Theory]
    [InlineData("NVIDIA FrameView SDK", "NVIDIA Corporation", "nvidia")]
    [InlineData("Microsoft ODBC Driver 17 for SQL Server", "Microsoft Corporation", "microsoft-sql-server")]
    [InlineData("Microsoft System CLR Types for SQL Server 2019", "Microsoft Corporation", "microsoft-sql-server")]
    [InlineData("Microsoft Web Deploy 4.0", "Microsoft Corporation", "microsoft")]
    [InlineData("Git LFS", "GitHub, Inc.", "github")]
    [InlineData("Craft Anything", "Learning Machines LLC", null)]
    [InlineData("JavaScript Tool", null, null)]
    public void Components_use_the_family_or_maker_logo(string name, string? publisher, string? slug) =>
        Assert.Equal(slug, LogoCatalog.FindFamily(name, publisher));

    [Fact]
    public void Every_alias_points_to_a_logo_in_the_catalog()
    {
        var folder = Path.Combine(XamlResourceTests.AppFolder(), "..", "LauncherApp.Detection", "Art", "Data");
        var logos = File.ReadAllLines(Path.Combine(folder, "logos.txt")).ToHashSet();
        var aliases = File.ReadAllLines(Path.Combine(folder, "aliases.txt")).Where(l => l.Contains('=') && l[0] != '#');
        Assert.All(aliases, l => Assert.Contains(l[(l.LastIndexOf('=') + 1)..], logos));
    }

    [Fact]
    public void Written_name_is_wide_and_symbol_is_not()
    {
        Assert.True(IconFraming.ContentAspect(Box(100, 0, 40, 100, 20)) > IconFraming.WideRatio);
        Assert.Equal(1, IconFraming.ContentAspect(Box(100, 30, 30, 40, 40)));
        Assert.Equal(0, IconFraming.ContentAspect(Box(10, 0, 0, 0, 0)));
    }

    [Fact]
    public void Only_a_full_plate_gets_round_corners()
    {
        var plate = Box(64, 0, 0, 64, 64);
        Assert.True(IconFraming.IsOpaqueSquare(plate));

        // Como o logo da Microsoft: cantos opacos e um vão no meio.
        for (var y = 0; y < 64; y++)
        {
            plate.Bgra[(((y * 64) + 32) * 4) + 3] = 0;
        }

        Assert.False(IconFraming.IsOpaqueSquare(plate));
    }

    [Fact]
    public void Black_logo_becomes_white_and_colored_logo_is_kept()
    {
        var black = Box(64, 0, 20, 64, 30);
        var card = IconFraming.NormalizeForCard(black)!.Value;
        var center = ((128 * 256) + 128) * 4;
        Assert.Equal([255, 255, 255, 255], card.Bgra[center..(center + 4)]);

        for (var i = 0; i < black.Bgra.Length; i += 4)
        {
            black.Bgra[i + 2] = 200; // vermelho
        }

        card = IconFraming.NormalizeForCard(black)!.Value;
        Assert.Equal([0, 0, 200, 255], card.Bgra[center..(center + 4)]);
    }

    private static IconPixels Box(int size, int left, int top, int width, int height)
    {
        var bgra = new byte[size * size * 4];
        for (var y = top; y < top + height; y++)
        {
            for (var x = left; x < left + width; x++)
            {
                bgra[(((y * size) + x) * 4) + 3] = 255;
            }
        }

        return new IconPixels(size, size, bgra);
    }
}
