using LauncherApp.Core.Library;

namespace LauncherApp.App.Services;

/// <summary>
/// O modo controle: tela cheia, tudo maior e a biblioteca no Palco, para usar de longe. A janela entra e sai dele
/// (<see cref="MainWindow"/>); a tela principal escolhida em Personalizar não muda e volta na saída.
/// </summary>
public static class ControllerMode
{
    /// <summary>Altura para a qual as telas foram desenhadas. Num monitor mais alto, tudo cresce na mesma proporção.</summary>
    private const double DesignHeight = 820;

    public static bool IsOn { get; private set; }

    /// <summary>Quantas vezes maior que na janela comum; 1 fora do modo.</summary>
    public static double Scale { get; private set; } = 1;

    public static LibraryLayout Layout => IsOn ? LibraryLayout.Palco : App.Settings.Current.Appearance.Layout;

    public static event EventHandler? Changed;

    public static void Set(bool on, double screenHeight = 0)
    {
        IsOn = on;
        Scale = on ? Math.Clamp(screenHeight / DesignHeight, 1, 3) : 1;
        Changed?.Invoke(null, EventArgs.Empty);
    }
}
