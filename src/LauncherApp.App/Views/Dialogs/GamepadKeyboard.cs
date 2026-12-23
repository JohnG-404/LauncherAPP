using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using LauncherApp.App.Services;
using Button = Wpf.Ui.Controls.Button;

namespace LauncherApp.App.Views.Dialogs;

/// <summary>Teclado na tela, para escrever com o controle: as direções escolhem a letra, A escreve, X apaga e Menu conclui.</summary>
public static class GamepadKeyboard
{
    private static readonly string[] Rows = ["1234567890", "qwertyuiop", "asdfghjklç", "zxcvbnm.-_"];

    /// <summary>O texto escrito, ou null se o usuário cancelar.</summary>
    public static string? Show(string title, string initial)
    {
        var text = initial;
        var upper = false;
        var preview = new TextBlock { FontSize = 22, MinHeight = 32, TextTrimming = TextTrimming.CharacterEllipsis };
        preview.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink");
        System.Windows.Automation.AutomationProperties.SetAutomationId(preview, "KeyboardText");
        var frame = new Border { Child = preview, Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 0, 0, 14), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8) };
        frame.SetResourceReference(Border.BorderBrushProperty, "Theme.PanelBorder");

        var letters = new List<Button>();
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = Rows[0].Length };
        foreach (var letter in string.Concat(Rows))
        {
            var key = Key(letter.ToString(), () => Set(text + (upper ? char.ToUpperInvariant(letter) : letter)));
            key.FontSize = 18;
            letters.Add(key);
            grid.Children.Add(key);
        }

        var actions = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1 };
        actions.Children.Add(Key(LocalizationService.Get("Keyboard_Upper"), () =>
        {
            upper = !upper;
            foreach (var key in letters)
            {
                var letter = (string)key.Content;
                key.Content = upper ? letter.ToUpperInvariant() : letter.ToLowerInvariant();
            }
        }));
        actions.Children.Add(Key(LocalizationService.Get("Keyboard_Space"), () => Set(text + " ")));
        actions.Children.Add(Key(LocalizationService.Get("Keyboard_Erase"), Erase));
        actions.Children.Add(Key(LocalizationService.Get("Keyboard_Clear"), () => Set("")));

        var sony = GamepadService.Instance.Kind == Core.Input.GamepadKind.PlayStation;
        var hint = new TextBlock { Text = LocalizationService.Format("Keyboard_Hint", sony ? "□" : "X", sony ? "Options" : "☰"), Margin = new Thickness(3, 12, 0, 0) };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        var body = new StackPanel { Children = { frame, grid, actions, hint } };
        body.Loaded += (_, _) =>
        {
            // O X do controle chega aqui como Backspace, esteja o foco em qual tecla estiver.
            if (Window.GetWindow(body) is { } window)
            {
                window.PreviewKeyDown += (_, e) =>
                {
                    if (e.Key == System.Windows.Input.Key.Back)
                    {
                        e.Handled = true;
                        Erase();
                    }
                };
            }

            body.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () => letters[10].Focus());
        };
        Set(initial);
        return DialogWindow.Show(title, body, LocalizationService.Get("Keyboard_Done")) ? text : null;

        void Set(string value)
        {
            text = value;
            preview.Text = value + "|";
        }

        void Erase() => Set(text.Length > 0 ? text[..^1] : text);
    }

    private static Button Key(string label, Action press)
    {
        var button = new Button { Content = label, Margin = new Thickness(3), Height = 42, HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(0) };
        button.Click += (_, _) => press();
        return button;
    }
}
