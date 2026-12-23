using LauncherApp.Core.Windowing;

namespace LauncherApp.Tests;

public class WindowBoundsTests
{
    private static readonly WindowBounds Primary = new(0, 0, 1920, 1040);
    private static readonly WindowBounds Left = new(-1280, 0, 1280, 984);

    private static WindowBounds? Fit(WindowBounds saved, params WindowBounds[] monitors) => saved.FitTo(monitors, 960, 600);

    [Fact]
    public void Keeps_a_position_that_is_still_on_a_monitor()
    {
        var onLeft = new WindowBounds(-1200, 50, 1000, 700);
        Assert.Equal(onLeft, Fit(onLeft, Primary, Left));

        var halfOut = new WindowBounds(1500, 100, 1280, 800);
        Assert.Equal(halfOut, Fit(halfOut, Primary));
    }

    [Theory]
    [InlineData(-1200, 50)] // o monitor da esquerda foi desligado
    [InlineData(1900, 50)] // só uma beirada aparece
    [InlineData(100, 1030)] // barra de título abaixo da tela
    [InlineData(100, -300)] // barra de título acima da tela
    [InlineData(double.NaN, 0)]
    public void Rejects_a_position_nobody_could_reach(double left, double top) =>
        Assert.Null(Fit(new WindowBounds(left, top, 1000, 700), Primary));

    [Fact]
    public void Shrinks_to_a_smaller_monitor_but_not_below_the_minimum()
    {
        Assert.Equal(new WindowBounds(0, 0, 1280, 984), Fit(new WindowBounds(0, 0, 2400, 1300), new WindowBounds(0, 0, 1280, 984)));
        Assert.Equal(new WindowBounds(0, 0, 960, 600), Fit(new WindowBounds(0, 0, 1280, 800), new WindowBounds(0, 0, 800, 560)));
    }
}
