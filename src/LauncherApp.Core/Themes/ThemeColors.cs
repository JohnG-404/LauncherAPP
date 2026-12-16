using System.Globalization;

namespace LauncherApp.Core.Themes;

/// <summary>Conta de cores em "#RRGGBB" ou "#AARRGGBB": misturar, luminância e contraste (WCAG).</summary>
public static class ThemeColors
{
    public static bool IsHex(string? value) =>
        value is { Length: 7 or 9 } && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);

    public static (byte A, byte R, byte G, byte B) Parse(string hex)
    {
        if (!IsHex(hex))
        {
            throw new FormatException($"Cor inválida: {hex}");
        }

        var v = uint.Parse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return hex.Length == 7
            ? ((byte)255, (byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : ((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public static string ToHex(byte r, byte g, byte b) => $"#{r:X2}{g:X2}{b:X2}";

    /// <summary>A mesma cor com outra opacidade (0–1).</summary>
    public static string WithAlpha(string hex, double alpha)
    {
        var (_, r, g, b) = Parse(hex);
        return $"#{(byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255):X2}{r:X2}{g:X2}{b:X2}";
    }

    /// <summary>Mistura <paramref name="a"/> com <paramref name="b"/>; t=0 é a, t=1 é b.</summary>
    public static string Mix(string a, string b, double t)
    {
        var (_, ar, ag, ab) = Parse(a);
        var (_, br, bg, bb) = Parse(b);
        return ToHex(Lerp(ar, br, t), Lerp(ag, bg, t), Lerp(ab, bb, t));
    }

    public static double Luminance(string hex)
    {
        var (_, r, g, b) = Parse(hex);
        return (0.2126 * Channel(r)) + (0.7152 * Channel(g)) + (0.0722 * Channel(b));
    }

    public static double Contrast(string a, string b)
    {
        var x = Luminance(a);
        var y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    /// <summary>Texto escuro sobre cor clara, branco sobre cor escura.</summary>
    public static string InkOn(string background, string dark) => Luminance(background) > 0.3 ? dark : "#FFFFFF";

    private static byte Lerp(byte from, byte to, double t) => (byte)Math.Clamp(Math.Round(from + ((to - from) * t)), 0, 255);

    private static double Channel(byte value)
    {
        var v = value / 255.0;
        return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }
}
