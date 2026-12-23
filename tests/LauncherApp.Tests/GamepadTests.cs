using LauncherApp.Core.Input;

namespace LauncherApp.Tests;

public class GamepadTests
{
    private static readonly double[] Rest = [0.5, 0.5, 0.5, 0, 0, 0.5];

    private static TimeSpan Ms(double value) => TimeSpan.FromMilliseconds(value);

    [Fact]
    public void A_button_counts_once_while_held()
    {
        var reader = Started();
        Assert.Equal([new GamepadPress(GamepadButtons.A, false)], reader.Update(GamepadButtons.A, Ms(16)));
        Assert.Empty(reader.Update(GamepadButtons.A, Ms(2000)));
        Assert.Empty(reader.Update(GamepadButtons.None, Ms(2016)));
        Assert.Single(reader.Update(GamepadButtons.A, Ms(2032)));
    }

    [Fact]
    public void A_held_direction_repeats_after_a_pause()
    {
        var reader = Started();
        Assert.Equal([new GamepadPress(GamepadButtons.Right, false)], reader.Update(GamepadButtons.Right, Ms(0)));
        Assert.Empty(reader.Update(GamepadButtons.Right, Ms(400)));
        Assert.Equal([new GamepadPress(GamepadButtons.Right, true)], reader.Update(GamepadButtons.Right, Ms(420)));
        Assert.Empty(reader.Update(GamepadButtons.Right, Ms(500)));
        Assert.Single(reader.Update(GamepadButtons.Right, Ms(530)));
        Assert.Empty(reader.Update(GamepadButtons.None, Ms(700)));
    }

    /// <summary>O B que fechou o jogo ainda está apertado quando a janela volta: ele não pode voltar de tela aqui.</summary>
    [Fact]
    public void A_button_already_held_when_the_window_returns_is_ignored()
    {
        var reader = Started();
        reader.Reset();
        Assert.Empty(reader.Update(GamepadButtons.B, Ms(0)));
        Assert.Equal([new GamepadPress(GamepadButtons.Down, false)], reader.Update(GamepadButtons.B | GamepadButtons.Down, Ms(16)));
        reader.Update(GamepadButtons.None, Ms(32));
        Assert.Single(reader.Update(GamepadButtons.B, Ms(48)));
    }

    [Fact]
    public void A_direction_held_since_before_does_not_repeat()
    {
        var reader = new GamepadReader();
        Assert.Empty(reader.Update(GamepadButtons.Down, Ms(0)));
        Assert.Empty(reader.Update(GamepadButtons.Down, Ms(5000)));
    }

    [Theory]
    [InlineData(0x1000, GamepadButtons.A)]
    [InlineData(0x2000, GamepadButtons.B)]
    [InlineData(0x0010, GamepadButtons.Menu)]
    [InlineData(0x0201, GamepadButtons.RightShoulder | GamepadButtons.Up)]
    public void Reads_xbox_buttons(ushort bits, GamepadButtons expected) =>
        Assert.Equal(expected, GamepadMapping.FromXInput(bits, 0, 0, 0, 0, 0).Buttons);

    [Fact]
    public void Reads_xbox_sticks_and_triggers()
    {
        Assert.Equal(GamepadButtons.Up, GamepadMapping.FromXInput(0, 0, 0, 12000, 30000, 0).Buttons); // na diagonal, só a mais forte
        Assert.Equal(GamepadButtons.None, GamepadMapping.FromXInput(0, 20, 20, 9000, -9000, 3000).Buttons);
        Assert.Equal(GamepadButtons.LeftTrigger | GamepadButtons.Left, GamepadMapping.FromXInput(0, 255, 0, short.MinValue, 0, 0).Buttons);
        Assert.Equal(-1, GamepadMapping.FromXInput(0, 0, 0, 0, 0, short.MinValue).Scroll);
        Assert.Equal(0, GamepadMapping.FromXInput(0, 0, 0, 0, 0, 3000).Scroll);
    }

    [Fact]
    public void Reads_playstation_buttons()
    {
        var buttons = new bool[14];
        buttons[1] = true; // X
        buttons[9] = true; // Options
        var state = GamepadMapping.FromPlayStation(buttons, hat: 5, Rest, scrollAxis: 5);
        Assert.Equal(GamepadButtons.A | GamepadButtons.Menu | GamepadButtons.Down, state.Buttons);
        Assert.Equal(GamepadKind.PlayStation, state.Kind);
        Assert.Equal(0, state.Scroll);
    }

    [Fact]
    public void Finds_the_playstation_right_stick_in_either_order()
    {
        Assert.Equal(5, GamepadMapping.FindScrollAxis(Rest));
        Assert.Equal(3, GamepadMapping.FindScrollAxis([0.5, 0.5, 0.5, 0.5, 0, 0]));
        Assert.Null(GamepadMapping.FindScrollAxis([0.5, 0.5]));
        Assert.Equal(1, GamepadMapping.FromPlayStation(new bool[14], 0, [0.5, 0.5, 0.5, 0, 0, 0], 5).Scroll);
        Assert.Equal(GamepadButtons.Up, GamepadMapping.FromPlayStation(new bool[14], 0, [0.5, 0, 0.5, 0, 0, 0.5], 5).Buttons);
    }

    private static GamepadReader Started()
    {
        var reader = new GamepadReader();
        reader.Update(GamepadButtons.None, Ms(0));
        return reader;
    }
}
