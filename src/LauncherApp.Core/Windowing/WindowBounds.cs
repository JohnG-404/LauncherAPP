namespace LauncherApp.Core.Windowing;

/// <summary>Um retângulo na tela: uma janela, ou a área útil de um monitor.</summary>
public sealed record WindowBounds(double Left, double Top, double Width, double Height)
{
    private const double TitleBarHeight = 32;
    private const double MinVisibleWidth = 120;

    /// <summary>
    /// A posição guardada, se ainda serve nos monitores de agora: um pedaço da barra de título, que é por onde se arrasta
    /// a janela, precisa estar visível. O tamanho não passa do monitor. Null quando o monitor não existe mais.
    /// </summary>
    public WindowBounds? FitTo(IEnumerable<WindowBounds> monitors, double minWidth, double minHeight)
    {
        if (!new[] { Left, Top, Width, Height }.All(double.IsFinite) || Width <= 0 || Height <= 0)
        {
            return null;
        }

        var best = monitors.Select(m => (Monitor: m, Visible: Overlap(Left, Width, m.Left, m.Width)))
            .Where(x => x.Visible >= MinVisibleWidth && Top >= x.Monitor.Top - 8 && Top + TitleBarHeight <= x.Monitor.Top + x.Monitor.Height)
            .OrderByDescending(x => x.Visible)
            .FirstOrDefault().Monitor;
        return best is null
            ? null
            : this with { Width = Math.Max(minWidth, Math.Min(Width, best.Width)), Height = Math.Max(minHeight, Math.Min(Height, best.Height)) };
    }

    private static double Overlap(double a, double aLength, double b, double bLength) => Math.Min(a + aLength, b + bLength) - Math.Max(a, b);
}
