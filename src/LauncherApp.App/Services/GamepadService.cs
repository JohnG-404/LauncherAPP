using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using LauncherApp.Core.Input;
using GamepadButtons = LauncherApp.Core.Input.GamepadButtons;
using Windows.Gaming.Input;

namespace LauncherApp.App.Services;

/// <summary>
/// Lê o controle enquanto uma janela do app está em primeiro plano. Com um jogo na frente ou o app na bandeja a leitura
/// para: o que se aperta no jogo não mexe na biblioteca.
/// </summary>
public sealed class GamepadService
{
    /// <summary>Com um controle ligado, perto de 60 leituras por segundo; sem nenhum, só procura de vez em quando.</summary>
    private static readonly TimeSpan Reading = TimeSpan.FromMilliseconds(16);
    private static readonly TimeSpan Searching = TimeSpan.FromSeconds(1);

    private readonly Dispatcher _dispatcher = Application.Current.Dispatcher;
    private readonly ManualResetEventSlim _reading = new();
    private readonly IGamepadSource[] _sources;
    private volatile bool _restart;
    private int _scrollPending;
    private Thread? _thread;

    private GamepadService()
    {
        // Os testes de tela não têm um controle de verdade: eles escrevem os botões num arquivo da pasta de dados deles.
        _sources = Core.AppPaths.IsCustom ? [new FileGamepad()] : [new XInputGamepad(), new PlayStationGamepad()];
    }

    public static GamepadService Instance { get; } = new();

    public bool IsConnected { get; private set; }

    public GamepadKind Kind { get; private set; }

    /// <summary>O último comando veio do controle, e não do mouse ou do teclado.</summary>
    public bool InUse { get; private set; }

    /// <summary>Um controle foi ligado ou desligado, ou trocado por um de outro tipo.</summary>
    public event EventHandler? ConnectionChanged;

    public event EventHandler? InUseChanged;

    public event Action<GamepadPress>? Pressed;

    /// <summary>Analógico direito fora do centro, a cada leitura: de -1 (para baixo) a 1 (para cima).</summary>
    public event Action<double>? Scrolled;

    /// <summary>Liga a leitura (se a opção estiver ligada) e passa a acompanhar a opção e a janela em primeiro plano.</summary>
    public void Start()
    {
        Application.Current.Activated += (_, _) => Update(active: true);
        Application.Current.Deactivated += (_, _) => Update(active: false);
        App.Settings.Changed += (_, _) => Update(IsActive);
    }

    /// <summary>O usuário pegou no mouse ou no teclado.</summary>
    public void SetInUse(bool value)
    {
        if (InUse != value)
        {
            InUse = value;
            InUseChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private static bool IsActive => Application.Current.Windows.OfType<Window>().Any(w => w.IsActive);

    private void Update(bool active)
    {
        var enabled = App.Settings.Current.UseGamepad;
        if ((active && enabled) != _reading.IsSet)
        {
            if (_reading.IsSet)
            {
                _reading.Reset();
            }
            else
            {
                _restart = true;
                _reading.Set();
                if (_thread is null)
                {
                    _thread = new Thread(ReadLoop) { IsBackground = true, Name = "Controle" };
                    _thread.Start();
                }
            }
        }

        if (!enabled)
        {
            SetInUse(false);
            SetConnection(null);
        }
    }

    /// <summary>Fora da thread da tela: um toque rápido não se perde enquanto ela está ocupada desenhando.</summary>
    private void ReadLoop()
    {
        var clock = Stopwatch.StartNew();
        var reader = new GamepadReader();
        GamepadKind? last = null;
        while (true)
        {
            _reading.Wait();
            if (_restart)
            {
                _restart = false;
                reader.Reset();
                last = null; // a opção pode ter sido desligada e ligada: conta de novo que há um controle
            }

            var time = clock.Elapsed;
            var state = ReadFirst(time);
            if (state?.Kind != last)
            {
                last = state?.Kind;
                var kind = last;
                Post(() => SetConnection(kind));
            }

            if (state is not { } now)
            {
                reader.Reset();
                Thread.Sleep(Searching);
                continue;
            }

            foreach (var press in reader.Update(now.Buttons, time))
            {
                Post(() =>
                {
                    SetInUse(true);
                    Pressed?.Invoke(press);
                });
            }

            // Uma rolagem de cada vez: com a tela ocupada, elas não se acumulam para sair todas juntas depois.
            if (now.Scroll != 0 && Interlocked.Exchange(ref _scrollPending, 1) == 0)
            {
                Post(() =>
                {
                    Interlocked.Exchange(ref _scrollPending, 0);
                    Scrolled?.Invoke(now.Scroll);
                });
            }

            Thread.Sleep(Reading);
        }
    }

    /// <summary>Leva para a thread da tela, se a janela ainda estiver em uso quando chegar a vez.</summary>
    private void Post(Action action) => _dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
    {
        if (_reading.IsSet)
        {
            action();
        }
    });

    /// <summary>Um controle por vez; o de Xbox vem antes.</summary>
    private GamepadState? ReadFirst(TimeSpan time)
    {
        foreach (var source in _sources)
        {
            if (source.Read(time) is { } state)
            {
                return state;
            }
        }

        return null;
    }

    private void SetConnection(GamepadKind? kind)
    {
        if (IsConnected == kind is not null && (kind is null || kind == Kind))
        {
            return;
        }

        IsConnected = kind is not null;
        Kind = kind ?? Kind;
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private interface IGamepadSource
    {
        /// <summary>O estado do primeiro controle ligado; null sem nenhum.</summary>
        GamepadState? Read(TimeSpan time);
    }

    /// <summary>Controles de Xbox e compatíveis.</summary>
    private sealed class XInputGamepad : IGamepadSource
    {
        private const int Slots = 4;
        private int? _slot;
        private TimeSpan _nextSearch;
        private bool _missing;

        public GamepadState? Read(TimeSpan time)
        {
            if (_missing)
            {
                return null;
            }

            try
            {
                if (_slot is { } slot)
                {
                    if (XInputGetState(slot, out var state) == 0)
                    {
                        return Map(state);
                    }

                    _slot = null;
                }

                // Perguntar por uma entrada vazia é lento no Windows: não dá para fazer isso a cada leitura.
                if (time < _nextSearch)
                {
                    return null;
                }

                _nextSearch = time + Searching;
                for (var i = 0; i < Slots; i++)
                {
                    if (XInputGetState(i, out var state) == 0)
                    {
                        _slot = i;
                        return Map(state);
                    }
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
            {
                _missing = true; // Windows sem os componentes de mídia
            }

            return null;
        }

        private static GamepadState Map(in XInputState s) =>
            GamepadMapping.FromXInput(s.Buttons, s.LeftTrigger, s.RightTrigger, s.LeftX, s.LeftY, s.RightY);

        [StructLayout(LayoutKind.Sequential)]
        private struct XInputState
        {
            public uint Packet;
            public ushort Buttons;
            public byte LeftTrigger;
            public byte RightTrigger;
            public short LeftX;
            public short LeftY;
            public short RightX;
            public short RightY;
        }

#pragma warning disable SYSLIB1054
        [DllImport("xinput1_4.dll")]
        private static extern int XInputGetState(int user, out XInputState state);
#pragma warning restore SYSLIB1054
    }

    /// <summary>DualShock 4 e DualSense, por cabo ou Bluetooth, sem outro programa no meio.</summary>
    private sealed class PlayStationGamepad : IGamepadSource
    {
        private const ushort Sony = 0x054C;
        private RawGameController? _controller;
        private bool[] _buttons = [];
        private GameControllerSwitchPosition[] _switches = [];
        private double[] _axes = [];
        private int? _scrollAxis;
        private TimeSpan _nextSearch;
        private bool _missing;

        public GamepadState? Read(TimeSpan time)
        {
            if (_missing)
            {
                return null;
            }

            try
            {
                if (time >= _nextSearch)
                {
                    _nextSearch = time + Searching;
                    Find();
                }

                if (_controller is null)
                {
                    return null;
                }

                // Antes do primeiro sinal do controle tudo vem zerado, e zero num analógico é "todo para um lado".
                if (_controller.GetCurrentReading(_buttons, _switches, _axes) == 0)
                {
                    return new GamepadState(GamepadButtons.None, Kind: GamepadKind.PlayStation);
                }

                _scrollAxis ??= GamepadMapping.FindScrollAxis(_axes);
                return GamepadMapping.FromPlayStation(_buttons, _switches.Length > 0 ? (int)_switches[0] : 0, _axes, _scrollAxis);
            }
            catch (Exception ex) when (ex is COMException or TypeLoadException or InvalidOperationException)
            {
                _controller = null;
                _missing = ex is TypeLoadException;
                return null;
            }
        }

        private void Find()
        {
            var found = RawGameController.RawGameControllers.FirstOrDefault(c => c.HardwareVendorId == Sony && c.ButtonCount >= 10 && c.AxisCount >= 2);
            if (found is null || found.NonRoamableId == _controller?.NonRoamableId)
            {
                _controller = found is null ? null : _controller;
                return;
            }

            _controller = found;
            _buttons = new bool[found.ButtonCount];
            _switches = new GameControllerSwitchPosition[found.SwitchCount];
            _axes = new double[found.AxisCount];
            _scrollAxis = null;
        }
    }

    /// <summary>"gamepad.txt" na pasta de dados dos testes, com os nomes dos botões apertados ("A" ou "Down, A").</summary>
    private sealed class FileGamepad : IGamepadSource
    {
        private readonly string _path = Path.Combine(Core.AppPaths.DataDir, "gamepad.txt");
        private GamepadState? _last;

        public GamepadState? Read(TimeSpan time)
        {
            try
            {
                _last = !File.Exists(_path) ? null
                    : new GamepadState(Enum.TryParse<GamepadButtons>(File.ReadAllText(_path), out var buttons) ? buttons : GamepadButtons.None);
            }
            catch (IOException)
            {
                // o teste está escrevendo: vale a leitura anterior
            }

            return _last;
        }
    }
}
