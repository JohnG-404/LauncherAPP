using LauncherApp.Detection.Icons;

namespace LauncherApp.Tests;

public class IconBackdropTests
{
    private static byte[] Solid(byte r, byte g, byte b) =>
        Enumerable.Range(0, 16).SelectMany(_ => new[] { b, g, r, (byte)255 }).ToArray();

    [Fact]
    public void Keeps_background_when_icon_stands_out()
    {
        (byte, byte, byte) back = (0x34, 0x37, 0x41);
        Assert.Equal(back, IconBackdrop.Adjust(Solid(255, 255, 255), back));
        Assert.Equal(back, IconBackdrop.Adjust(new byte[64], back)); // transparente
    }

    [Theory]
    [InlineData(0x24, 0x29, 0x2E, 0x34, 0x37, 0x41)] // logo preto em fundo cinza escuro
    [InlineData(0xC2, 0x8F, 0x2C, 0x75, 0x5C, 0x23)] // dourado em fundo dourado
    [InlineData(0xD1, 0x36, 0x39, 0x75, 0x23, 0x2A)] // vermelho em fundo vermelho
    [InlineData(0x58, 0x65, 0xF2, 0x23, 0x2B, 0x75)] // azul em fundo azul
    public void Single_color_logo_gets_a_readable_background(byte r, byte g, byte b, byte br, byte bg, byte bb)
    {
        var icon = Solid(r, g, b);
        Assert.Equal(1, IconBackdrop.ReadableShare(icon, IconBackdrop.Adjust(icon, (br, bg, bb))));
    }

    [Fact]
    public void Counts_the_cover_glow_when_checking_contrast()
    {
        // Passa na cor base, mas não na parte clareada pelo brilho (VALORANT, Teamfight Tactics).
        (byte, byte, byte) back = (117, 35, 41);
        var icon = Solid(0xFF, 0x46, 0x55);
        Assert.Equal(1, IconBackdrop.ReadableShare(icon, back));
        Assert.NotEqual(back, IconBackdrop.Adjust(icon, back));
    }

    [Fact]
    public void Cached_icon_is_stale_when_the_program_is_newer()
    {
        using var dir = new TempDir();
        var exe = Path.Combine(dir.Path, "app.exe");
        var png = Path.Combine(dir.Path, "app.png");
        File.WriteAllText(exe, "1");
        File.WriteAllText(png, "1");

        File.SetLastWriteTimeUtc(png, DateTime.UtcNow.AddHours(1));
        Assert.False(IconFreshness.IsStale(exe, png));

        File.SetLastWriteTimeUtc(exe, DateTime.UtcNow.AddHours(2));
        Assert.True(IconFreshness.IsStale(exe, png));
        Assert.False(IconFreshness.IsStale(Path.Combine(dir.Path, "nao-existe.exe"), png));
    }
}
