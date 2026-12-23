using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Wpf.Ui.Controls;
using Button = Wpf.Ui.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;

namespace LauncherApp.App.Views.Dialogs;

/// <summary>
/// Janela de diálogo simples no visual do app: título, conteúdo e botões.
/// O botão de cancelar é o padrão do Esc e fica em destaque em ações perigosas.
/// </summary>
public sealed class DialogWindow : FluentWindow
{
    private DialogWindow(string title, UIElement body, string? primaryText, string closeText, bool danger, Func<bool>? canConfirm)
    {
        Title = title;
        SizeToContent = SizeToContent.Height;
        Width = 560 * Services.ControllerMode.Scale;
        ResizeMode = ResizeMode.NoResize;
        if (Application.Current.MainWindow is { } main && main != this)
        {
            Owner = main;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ShowInTaskbar = false;
        }
        else
        {
            // Na abertura ainda não há janela principal, e o WPF já trata esta como se fosse.
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        ExtendsContentIntoTitleBar = true;
        WindowBackdropType = WindowBackdropType.None;
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Contained);
        SetResourceReference(BackgroundProperty, "Theme.SolidBg");

        var heading = new TextBlock { Text = title, FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 16), TextWrapping = TextWrapping.Wrap };
        System.Windows.Automation.AutomationProperties.SetAutomationId(heading, "DialogTitle");
        heading.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink");
        heading.SetResourceReference(TextBlock.FontFamilyProperty, "Theme.FontDisplay");

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
        var close = new Button { Content = closeText, MinWidth = 110, IsCancel = true, Appearance = danger ? ControlAppearance.Primary : ControlAppearance.Secondary };
        close.Click += (_, _) => DialogResult = false;

        if (primaryText is not null)
        {
            var primary = new Button
            {
                Name = "DialogConfirm",
                Content = primaryText,
                MinWidth = 110,
                Margin = new Thickness(0, 0, 8, 0),
                IsDefault = !danger,
                Appearance = danger ? ControlAppearance.Danger : ControlAppearance.Primary,
            };
            primary.Click += (_, _) =>
            {
                if (canConfirm?.Invoke() != false)
                {
                    DialogResult = true;
                }
            };
            buttons.Children.Add(primary);
        }

        buttons.Children.Add(close);

        var root = new StackPanel { Margin = new Thickness(28, 40, 28, 24) };
        root.Children.Add(heading);
        root.Children.Add(body);
        root.Children.Add(buttons);

        root.LayoutTransform = new System.Windows.Media.ScaleTransform(Services.ControllerMode.Scale, Services.ControllerMode.Scale);

        Content = new Grid { Children = { new TitleBar { ShowMaximize = false, ShowMinimize = false }, root } };
        Loaded += (_, _) => (danger ? close : (UIElement)root).Focus();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                DialogResult = false;
            }
        };
    }

    public static bool Show(string title, UIElement body, string? primaryText, string? closeText = null, bool danger = false, Func<bool>? canConfirm = null) =>
        new DialogWindow(title, body, primaryText, closeText ?? Services.LocalizationService.Get("Dialog_Cancel"), danger, canConfirm).ShowDialog() == true;

    /// <summary>Pede um texto curto (nome de coleção). Null se o usuário cancelar ou deixar vazio.</summary>
    public static string? Prompt(string title, string label, string initial = "", bool allowEmpty = false)
    {
        var box = new Wpf.Ui.Controls.TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(box, label);
        var caption = new TextBlock { Text = label };
        caption.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        var body = new StackPanel { Children = { caption, box } };
        box.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
        return Show(title, body, Services.LocalizationService.Get("Dialog_Save"), canConfirm: () => allowEmpty || !string.IsNullOrWhiteSpace(box.Text))
            ? box.Text.Trim()
            : null;
    }

    /// <summary>Linhas "rótulo: valor" alinhadas, usadas em Propriedades e Desinstalar.</summary>
    public static Grid KeyValues(IEnumerable<(string Key, string? Value)> rows)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var r = 0;
        foreach (var (key, value) in rows.Where(x => !string.IsNullOrWhiteSpace(x.Value)))
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var k = new TextBlock { Text = key, Margin = new Thickness(0, 4, 12, 4) };
            k.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
            var v = new System.Windows.Controls.TextBox
            {
                Text = value,
                IsReadOnly = true,
                BorderThickness = new Thickness(0),
                Background = System.Windows.Media.Brushes.Transparent,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 4),
                Padding = new Thickness(0),
            };
            v.SetResourceReference(System.Windows.Controls.Control.ForegroundProperty, "Theme.Ink");
            Grid.SetRow(k, r);
            Grid.SetRow(v, r);
            Grid.SetColumn(v, 1);
            grid.Children.Add(k);
            grid.Children.Add(v);
            r++;
        }

        return grid;
    }
}
