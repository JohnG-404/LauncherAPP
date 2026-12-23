namespace LauncherApp.Core.Input;

/// <summary>Um botão apertado, ou uma direção que se repete por continuar apertada.</summary>
public readonly record struct GamepadPress(GamepadButtons Button, bool IsRepeat);

/// <summary>Transforma leituras seguidas do controle em toques. Só as direções se repetem enquanto estão apertadas.</summary>
public sealed class GamepadReader
{
    public static readonly TimeSpan FirstRepeat = TimeSpan.FromMilliseconds(420);
    public static readonly TimeSpan NextRepeat = TimeSpan.FromMilliseconds(110);

    private static readonly GamepadButtons[] Buttons =
        [.. Enum.GetValues<GamepadButtons>().Where(b => b is not (GamepadButtons.None or GamepadButtons.Directions))];

    private GamepadButtons _held;
    private GamepadButtons _repeating;
    private TimeSpan _repeatAt;
    private bool _fresh = true;

    /// <summary>
    /// A próxima leitura só serve de ponto de partida. Usado ao voltar para a janela: o botão ainda apertado, do jogo que
    /// acabou de fechar, não pode valer aqui.
    /// </summary>
    public void Reset()
    {
        _fresh = true;
        _repeating = GamepadButtons.None;
    }

    public IReadOnlyList<GamepadPress> Update(GamepadButtons now, TimeSpan time)
    {
        var pressed = _fresh ? GamepadButtons.None : now & ~_held;
        _fresh = false;
        _held = now;

        var presses = new List<GamepadPress>();
        foreach (var button in Buttons)
        {
            if ((pressed & button) == 0)
            {
                continue;
            }

            presses.Add(new GamepadPress(button, false));
            if ((button & GamepadButtons.Directions) != 0)
            {
                _repeating = button;
                _repeatAt = time + FirstRepeat;
            }
        }

        if ((_repeating & now) == 0)
        {
            _repeating = GamepadButtons.None;
        }
        else if (time >= _repeatAt)
        {
            presses.Add(new GamepadPress(_repeating, true));
            _repeatAt = time + NextRepeat;
        }

        return presses;
    }
}
