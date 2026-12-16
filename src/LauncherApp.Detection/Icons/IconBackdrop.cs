namespace LauncherApp.Detection.Icons;

/// <summary>
/// Garante que o ícone apareça sobre o fundo da capa. O fundo sai da cor do próprio ícone; num logo de uma
/// cor só (ex.: League of Legends, GitHub) os dois ficam quase iguais. Aí o fundo escurece ou clareia.
/// </summary>
public static class IconBackdrop
{
    /// <summary>Contraste a partir do qual um pixel se destaca do fundo (o mínimo da WCAG para elementos gráficos).</summary>
    private const double MinContrast = 3;

    /// <summary>Parte do ícone que precisa se destacar para o fundo original servir.</summary>
    private const double EnoughShare = 0.35;

    /// <summary>Quanto o brilho do canto da capa clareia o fundo atrás do ícone, em média.</summary>
    private const double Glow = 0.15;

    public static (byte R, byte G, byte B) Adjust(byte[] bgra, (byte R, byte G, byte B) background)
    {
        // O ícone precisa aparecer na cor base e na parte clareada pelo brilho.
        var current = Math.Min(ReadableShare(bgra, background), ReadableShare(bgra, Lighten(background, Glow)));
        if (current >= EnoughShare)
        {
            return background;
        }

        var darker = Scale(background, 0.35);
        if (ReadableShare(bgra, darker) >= EnoughShare)
        {
            return darker;
        }

        // Meio-tom, e não quase branco: alguns temas escrevem texto claro sobre a capa.
        var lighter = Lighten(background, 0.5);
        return ReadableShare(bgra, lighter) > current ? lighter : background;
    }

    /// <summary>Fração dos pixels opacos com contraste suficiente; 1 quando não há pixel opaco.</summary>
    public static double ReadableShare(byte[] bgra, (byte R, byte G, byte B) background)
    {
        var back = Luminance(background.R, background.G, background.B);
        var opaque = 0;
        var readable = 0;
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            if (bgra[i + 3] < 200)
            {
                continue;
            }

            opaque++;
            var pixel = Luminance(bgra[i + 2], bgra[i + 1], bgra[i]);
            if ((Math.Max(pixel, back) + 0.05) / (Math.Min(pixel, back) + 0.05) >= MinContrast)
            {
                readable++;
            }
        }

        return opaque == 0 ? 1 : (double)readable / opaque;
    }

    private static (byte R, byte G, byte B) Scale((byte R, byte G, byte B) c, double f) =>
        ((byte)(c.R * f), (byte)(c.G * f), (byte)(c.B * f));

    private static (byte R, byte G, byte B) Lighten((byte R, byte G, byte B) c, double t) =>
        ((byte)(c.R + ((255 - c.R) * t)), (byte)(c.G + ((255 - c.G) * t)), (byte)(c.B + ((255 - c.B) * t)));

    private static double Luminance(byte r, byte g, byte b) =>
        (0.2126 * Channel(r)) + (0.7152 * Channel(g)) + (0.0722 * Channel(b));

    private static double Channel(byte value)
    {
        var v = value / 255.0;
        return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }
}
