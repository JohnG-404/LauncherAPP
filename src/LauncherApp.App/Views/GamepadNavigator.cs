using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.App.Views.Dialogs;
using LauncherApp.Core.Input;

namespace LauncherApp.App.Views;

/// <summary>
/// Leva os botões do controle para a tela. As direções viram setas do teclado, então capas, menus, listas e diálogos
/// andam pelas mesmas regras dos dois. O que é da janela principal (trocar de página, voltar, tela cheia) vai para
/// <see cref="MainWindow"/>.
/// </summary>
public sealed class GamepadNavigator
{
    /// <summary>Quanto a página rola por leitura com o analógico direito todo para um lado.</summary>
    private const double ScrollStep = 20;

    private readonly MainWindow _main;
    private bool _sendingKey;
    private System.Drawing.Point _mouse;

    public GamepadNavigator(MainWindow main)
    {
        _main = main;
        var pad = GamepadService.Instance;
        pad.Pressed += OnPressed;
        pad.Scrolled += OnScrolled;
        pad.InUseChanged += (_, _) =>
        {
            _mouse = System.Windows.Forms.Cursor.Position;
            Mouse.OverrideCursor = pad.InUse ? Cursors.None : null;
            UpdateRing();
        };

        // Em qualquer janela do app: os diálogos também têm foco, mouse e teclado.
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((_, _) => UpdateRing()), handledEventsToo: true);
        EventManager.RegisterClassHandler(typeof(Window), Mouse.PreviewMouseMoveEvent, new MouseEventHandler((_, _) => OnMouseMove()));
        EventManager.RegisterClassHandler(typeof(Window), Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) => pad.SetInUse(false)));
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.PreviewKeyDownEvent, new KeyEventHandler((_, _) =>
        {
            if (!_sendingKey)
            {
                pad.SetInUse(false);
            }
        }));
    }

    /// <summary>Foca um elemento assim que a tela que acabou de mudar estiver pronta.</summary>
    public static void WhenReady(Action action) => Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Input, action);

    /// <summary>O Windows avisa "o mouse mexeu" também quando é a tela que muda embaixo dele: só vale se ele saiu do lugar.</summary>
    private void OnMouseMove()
    {
        if (GamepadService.Instance.InUse && System.Windows.Forms.Cursor.Position != _mouse)
        {
            GamepadService.Instance.SetInUse(false);
        }
    }

    private static void UpdateRing() => FocusRing.Show(
        GamepadService.Instance.InUse && Keyboard.FocusedElement is Control { IsVisible: true } control and not (Window or MenuItem or ContextMenu or ComboBoxItem or ScrollViewer)
            ? control
            : null);

    private static Window? ActiveWindow => Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);

    private void OnPressed(GamepadPress press)
    {
        if (ActiveWindow is not { } window)
        {
            return; // uma janela do Windows na frente, como o seletor de arquivos
        }

        var focused = Keyboard.FocusedElement;
        if (focused is MenuItem or ContextMenu or ComboBoxItem or ComboBox { IsDropDownOpen: true })
        {
            InList(press);
        }
        else if ((press.Button & GamepadButtons.Directions) != 0)
        {
            Move(window, focused, press);
        }
        else if (press.Button == GamepadButtons.A)
        {
            Activate(window, focused);
        }
        else if (window == _main)
        {
            _main.OnGamepadButton(press.Button, (focused as FrameworkElement)?.DataContext as AppItemViewModel, focused as FrameworkElement);
        }
        else if (press.Button == GamepadButtons.Menu)
        {
            // Conclui sem precisar andar até o botão, como no teclado da tela.
            Press(Descendants(window).OfType<Button>().FirstOrDefault(b => b is { IsDefault: true, IsVisible: true, IsEnabled: true }));
        }
        else if (press.Button is GamepadButtons.B or GamepadButtons.X)
        {
            SendKey(press.Button == GamepadButtons.B ? Key.Escape : Key.Back); // X apaga uma letra no teclado da tela
        }
    }

    /// <summary>Menu ou lista aberta: só andar, escolher e fechar.</summary>
    private void InList(GamepadPress press)
    {
        if ((press.Button & GamepadButtons.Directions) != 0)
        {
            SendKey(KeyOf(press.Button));
        }
        else if (press.Button is GamepadButtons.A or GamepadButtons.B)
        {
            SendKey(press.Button == GamepadButtons.A ? Key.Enter : Key.Escape);
        }
    }

    private void Move(Window window, IInputElement? focused, GamepadPress press)
    {
        if (!IsUsable(window, focused))
        {
            FocusStart(window);
            return;
        }

        var element = (UIElement)focused!;
        var direction = press.Button switch
        {
            GamepadButtons.Up => FocusNavigationDirection.Up,
            GamepadButtons.Down => FocusNavigationDirection.Down,
            GamepadButtons.Left => FocusNavigationDirection.Left,
            _ => FocusNavigationDirection.Right,
        };
        var vertical = direction is FocusNavigationDirection.Up or FocusNavigationDirection.Down;

        // Nestes a seta mudaria o valor ou andaria pelo texto, e não haveria como sair deles.
        if (element is TextBoxBase or PasswordBox or ComboBox || element is Slider && vertical)
        {
            element.MoveFocus(new TraversalRequest(direction));
            return;
        }

        SendKey(KeyOf(press.Button));

        // Na ponta de uma fileira a seta para; um toque novo passa para o que houver daquele lado. Segurando, não: quem
        // está correndo pelas capas não quer cair fora delas.
        if (!press.IsRepeat && element is not Slider && ReferenceEquals(Keyboard.FocusedElement, focused)
            && !(direction == FocusNavigationDirection.Down && _main.IsLibraryItem(element)))
        {
            element.MoveFocus(new TraversalRequest(direction));
        }
    }

    private void Activate(Window window, IInputElement? focused)
    {
        if (!IsUsable(window, focused))
        {
            FocusStart(window);
            return;
        }

        switch (focused)
        {
            case ComboBox combo:
                combo.IsDropDownOpen = true;
                break;
            case TextBox { IsReadOnly: false } box:
                if (GamepadKeyboard.Show(NameOf(box), box.Text) is { } text)
                {
                    box.Text = text;
                }

                break;
            case PasswordBox box:
                if (GamepadKeyboard.Show(NameOf(box), box.Password) is { } password)
                {
                    box.Password = password;
                }

                break;
            case RadioButton radio:
                radio.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
                break;
            case ToggleButton toggle:
                toggle.SetCurrentValue(ToggleButton.IsCheckedProperty, toggle.IsChecked != true);
                break;
            case Button { IsEnabled: true } button when !_main.IsLibraryItem(button):
                Press(button);
                break;
            default:
                SendKey(Key.Enter); // numa capa, Enter abre
                break;
        }
    }

    private static void Press(Button? button)
    {
        if (button is not null)
        {
            (UIElementAutomationPeer.CreatePeerForElement(button)?.GetPattern(PatternInterface.Invoke) as IInvokeProvider)?.Invoke();
        }
    }

    private void OnScrolled(double amount)
    {
        if (ActiveWindow is not { } window || Keyboard.FocusedElement is MenuItem or ContextMenu)
        {
            return;
        }

        GamepadService.Instance.SetInUse(true);
        var scroll = Ancestors(Keyboard.FocusedElement as DependencyObject).OfType<ScrollViewer>().FirstOrDefault(s => s.ScrollableHeight > 0)
            ?? FindScroll(window);
        scroll?.ScrollToVerticalOffset(scroll.VerticalOffset - amount * ScrollStep);
    }

    /// <summary>O foco está em algo desta janela que ainda aparece?</summary>
    private static bool IsUsable(Window window, IInputElement? focused) =>
        focused is Control { IsVisible: true } element and not (Window or Frame or ScrollViewer) && Window.GetWindow(element) == window;

    private void FocusStart(Window window)
    {
        if (window == _main)
        {
            _main.FocusContent();
            return;
        }

        // Num diálogo, o botão principal; sem ele, o de fechar.
        var buttons = Descendants(window).OfType<Button>().Where(b => b is { IsVisible: true, IsEnabled: true }).ToList();
        (buttons.Find(b => b.IsDefault) ?? buttons.Find(b => b.IsCancel))?.Focus();
    }

    private static string NameOf(FrameworkElement element) =>
        System.Windows.Automation.AutomationProperties.GetName(element) is { Length: > 0 } name ? name : LocalizationService.Get("Keyboard_Title");

    private static Key KeyOf(GamepadButtons direction) => direction switch
    {
        GamepadButtons.Up => Key.Up,
        GamepadButtons.Down => Key.Down,
        GamepadButtons.Left => Key.Left,
        _ => Key.Right,
    };

    /// <summary>Aperta e solta uma tecla dentro do app, sem passar pelo Windows.</summary>
    public void SendKey(Key key)
    {
        _sendingKey = true;
        try
        {
            foreach (var step in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.PreviewKeyUpEvent })
            {
                if ((Keyboard.FocusedElement as DependencyObject ?? ActiveWindow) is { } target && PresentationSource.FromDependencyObject(target) is { } source)
                {
                    InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = step });
                }
            }
        }
        finally
        {
            _sendingKey = false;
        }
    }

    private static IEnumerable<DependencyObject> Ancestors(DependencyObject? element)
    {
        for (var e = element; e is Visual; e = VisualTreeHelper.GetParent(e))
        {
            yield return e;
        }
    }

    private static ScrollViewer? FindScroll(DependencyObject root) =>
        Descendants(root).OfType<ScrollViewer>().FirstOrDefault(s => s is { IsVisible: true, ScrollableHeight: > 0 });

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var inner in Descendants(child))
            {
                yield return inner;
            }
        }
    }
}
