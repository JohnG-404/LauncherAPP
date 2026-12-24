namespace LauncherApp.Core.Themes;

/// <summary>
/// Cor em OKLCH (Björn Ottosson): claridade, intensidade e matiz como o olho percebe. Diferente do HSV, duas cores com o
/// mesmo L parecem igualmente claras, então dá para trocar o matiz de um tema sem mudar a leitura.
/// </summary>
/// <param name="L">0 (preto) a 1 (branco).</param>
/// <param name="C">0 (cinza) a uns 0,32 (a cor mais viva que a tela mostra).</param>
/// <param name="H">Matiz em graus, 0 a 360.</param>
public readonly record struct Oklch(double L, double C, double H)
{
    private static readonly double[] Linear = [.. Enumerable.Range(0, 256).Select(i => i / 255.0).Select(v => v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4))];

    public static Oklch From(string hex)
    {
        var (_, r, g, b) = ThemeColors.Parse(hex);
        return From(r, g, b);
    }

    public static Oklch From(byte r, byte g, byte b)
    {
        double lr = Linear[r], lg = Linear[g], lb = Linear[b];
        var l = Math.Cbrt((0.4122214708 * lr) + (0.5363325363 * lg) + (0.0514459929 * lb));
        var m = Math.Cbrt((0.2119034982 * lr) + (0.6806995451 * lg) + (0.1073969566 * lb));
        var s = Math.Cbrt((0.0883024619 * lr) + (0.2817188376 * lg) + (0.6299787005 * lb));
        var a = (1.9779984951 * l) - (2.4285922050 * m) + (0.4505937099 * s);
        var bb = (0.0259040371 * l) + (0.7827717662 * m) - (0.8086757660 * s);
        var h = Math.Atan2(bb, a) * 180 / Math.PI;
        return new Oklch((0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s), Math.Sqrt((a * a) + (bb * bb)), h < 0 ? h + 360 : h);
    }

    /// <summary>A cor na tela. Se for viva demais para o monitor, perde intensidade e mantém claridade e matiz.</summary>
    public string ToHex()
    {
        var c = C;
        for (var i = 0; i < 40 && !InGamut(Rgb(L, c, H)); i++)
        {
            c *= 0.94;
        }

        var (r, g, b) = Rgb(L, c, H);
        return ThemeColors.ToHex(Byte(r), Byte(g), Byte(b));
    }

    /// <summary>Distância entre dois matizes, 0 a 180.</summary>
    public static double HueDistance(double a, double b)
    {
        var d = Math.Abs(a - b) % 360;
        return d > 180 ? 360 - d : d;
    }

    private static (double R, double G, double B) Rgb(double l, double c, double h)
    {
        double a = c * Math.Cos(h * Math.PI / 180), b = c * Math.Sin(h * Math.PI / 180);
        var x = Math.Pow(l + (0.3963377774 * a) + (0.2158037573 * b), 3);
        var y = Math.Pow(l - (0.1055613458 * a) - (0.0638541728 * b), 3);
        var z = Math.Pow(l - (0.0894841775 * a) - (1.2914855480 * b), 3);
        return (
            (4.0767416621 * x) - (3.3077115913 * y) + (0.2309699292 * z),
            (-1.2684380046 * x) + (2.6097574011 * y) - (0.3413193965 * z),
            (-0.0041960863 * x) - (0.7034186147 * y) + (1.7076147010 * z));
    }

    private static bool InGamut((double R, double G, double B) c) =>
        c.R is >= -0.0005 and <= 1.0005 && c.G is >= -0.0005 and <= 1.0005 && c.B is >= -0.0005 and <= 1.0005;

    private static byte Byte(double v)
    {
        v = Math.Clamp(v, 0, 1);
        return (byte)Math.Round(255 * (v <= 0.0031308 ? v * 12.92 : (1.055 * Math.Pow(v, 1 / 2.4)) - 0.055));
    }
}
