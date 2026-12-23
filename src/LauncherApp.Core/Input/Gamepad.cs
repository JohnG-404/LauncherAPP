namespace LauncherApp.Core.Input;

/// <summary>Os botões do controle, com os nomes do Xbox. Os gatilhos e o analógico esquerdo também contam como botões.</summary>
[Flags]
public enum GamepadButtons
{
    None = 0,
    Up = 1 << 0,
    Down = 1 << 1,
    Left = 1 << 2,
    Right = 1 << 3,
    A = 1 << 4,
    B = 1 << 5,
    X = 1 << 6,
    Y = 1 << 7,
    LeftShoulder = 1 << 8,
    RightShoulder = 1 << 9,
    LeftTrigger = 1 << 10,
    RightTrigger = 1 << 11,

    /// <summary>Menu (☰) no Xbox, Options no PlayStation.</summary>
    Menu = 1 << 12,

    /// <summary>Exibir (⧉) no Xbox, Share/Create no PlayStation.</summary>
    View = 1 << 13,

    Directions = Up | Down | Left | Right,
}

public enum GamepadKind
{
    Xbox,
    PlayStation,
}

/// <summary>Uma leitura do controle.</summary>
/// <param name="Scroll">Analógico direito na vertical: de -1 (para baixo) a 1 (para cima).</param>
public readonly record struct GamepadState(GamepadButtons Buttons, double Scroll = 0, GamepadKind Kind = GamepadKind.Xbox);

/// <summary>Traduz o que cada tipo de controle informa para os botões acima.</summary>
public static class GamepadMapping
{
    /// <summary>O quanto o analógico precisa sair do centro para valer como direção.</summary>
    private const double StickThreshold = 0.5;
    private const double ScrollDeadZone = 0.2;
    private const byte TriggerThreshold = 60;

    private static readonly (ushort Bit, GamepadButtons Button)[] XInput =
    [
        (0x0001, GamepadButtons.Up), (0x0002, GamepadButtons.Down), (0x0004, GamepadButtons.Left), (0x0008, GamepadButtons.Right),
        (0x0010, GamepadButtons.Menu), (0x0020, GamepadButtons.View),
        (0x0100, GamepadButtons.LeftShoulder), (0x0200, GamepadButtons.RightShoulder),
        (0x1000, GamepadButtons.A), (0x2000, GamepadButtons.B), (0x4000, GamepadButtons.X), (0x8000, GamepadButtons.Y),
    ];

    /// <summary>Quadrado, X, círculo, triângulo, L1, R1, L2, R2, Share/Create e Options, na ordem do DualShock 4 e do DualSense.</summary>
    private static readonly GamepadButtons[] PlayStation =
    [
        GamepadButtons.X, GamepadButtons.A, GamepadButtons.B, GamepadButtons.Y,
        GamepadButtons.LeftShoulder, GamepadButtons.RightShoulder, GamepadButtons.LeftTrigger, GamepadButtons.RightTrigger,
        GamepadButtons.View, GamepadButtons.Menu,
    ];

    /// <summary>Controles de Xbox e compatíveis (XINPUT_GAMEPAD).</summary>
    public static GamepadState FromXInput(ushort buttons, byte leftTrigger, byte rightTrigger, short leftX, short leftY, short rightY)
    {
        var pressed = Stick(leftX / 32767d, leftY / 32767d);
        foreach (var (bit, button) in XInput)
        {
            pressed |= (buttons & bit) != 0 ? button : GamepadButtons.None;
        }

        pressed |= leftTrigger > TriggerThreshold ? GamepadButtons.LeftTrigger : GamepadButtons.None;
        pressed |= rightTrigger > TriggerThreshold ? GamepadButtons.RightTrigger : GamepadButtons.None;
        return new GamepadState(pressed, DeadZone(rightY / 32767d));
    }

    /// <summary>DualShock 4 e DualSense, que não falam XInput.</summary>
    /// <param name="hat">O direcional: 0 solto e, de 1 a 8, de cima em sentido horário, de 45 em 45 graus.</param>
    /// <param name="axes">De 0 a 1, com 0,5 no centro e o zero em cima.</param>
    /// <param name="scrollAxis">Qual dos eixos é o analógico direito na vertical (<see cref="FindScrollAxis"/>); null sem ele.</param>
    public static GamepadState FromPlayStation(IReadOnlyList<bool> buttons, int hat, IReadOnlyList<double> axes, int? scrollAxis)
    {
        var pressed = axes.Count >= 2 ? Stick(axes[0] * 2 - 1, 1 - axes[1] * 2) : GamepadButtons.None;
        for (var i = 0; i < Math.Min(buttons.Count, PlayStation.Length); i++)
        {
            pressed |= buttons[i] ? PlayStation[i] : GamepadButtons.None;
        }

        pressed |= hat switch
        {
            1 => GamepadButtons.Up,
            2 => GamepadButtons.Up | GamepadButtons.Right,
            3 => GamepadButtons.Right,
            4 => GamepadButtons.Down | GamepadButtons.Right,
            5 => GamepadButtons.Down,
            6 => GamepadButtons.Down | GamepadButtons.Left,
            7 => GamepadButtons.Left,
            8 => GamepadButtons.Up | GamepadButtons.Left,
            _ => GamepadButtons.None,
        };
        var scroll = scrollAxis is { } axis && axis < axes.Count ? DeadZone(1 - axes[axis] * 2) : 0;
        return new GamepadState(pressed, scroll, GamepadKind.PlayStation);
    }

    /// <summary>
    /// O analógico direito na vertical vem no eixo 3 ou no 5, conforme o driver, e o outro é um gatilho. Parado, o analógico
    /// fica no meio e o gatilho no zero. Null enquanto não dá para saber.
    /// </summary>
    public static int? FindScrollAxis(IReadOnlyList<double> axes)
    {
        if (axes.Count < 6)
        {
            return null;
        }

        return (Centered(axes[3]), Centered(axes[5])) switch
        {
            (true, false) => 3,
            (false, true) => 5,
            _ => null,
        };

        static bool Centered(double value) => Math.Abs(value - 0.5) < 0.1;
    }

    /// <summary>O analógico vale como uma direção só, a mais forte: na diagonal ele não anda em dobro.</summary>
    private static GamepadButtons Stick(double x, double y)
    {
        if (Math.Max(Math.Abs(x), Math.Abs(y)) < StickThreshold)
        {
            return GamepadButtons.None;
        }

        return Math.Abs(x) > Math.Abs(y)
            ? x > 0 ? GamepadButtons.Right : GamepadButtons.Left
            : y > 0 ? GamepadButtons.Up : GamepadButtons.Down;
    }

    private static double DeadZone(double value) => Math.Abs(value) < ScrollDeadZone ? 0 : Math.Clamp(value, -1, 1);
}
