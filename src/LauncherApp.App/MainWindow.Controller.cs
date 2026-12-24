using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.App.Views;
using LauncherApp.App.Views.Dialogs;
using LauncherApp.Core.Input;

namespace LauncherApp.App;

/// <summary>O controle na janela principal: botões que valem na janela toda, a tela cheia e a faixa que explica os botões.</summary>
public partial class MainWindow
{
    private GamepadNavigator? _navigator;

    private RadioButton[] Sections => [LibraryNav, CollectionsNav, RunningNav, UpdatesNav, SpaceNav, CustomizeNav, SettingsNav];

    private void StartGamepad()
    {
        _navigator = new GamepadNavigator(this);
        var pad = GamepadService.Instance;
        pad.ConnectionChanged += (_, _) =>
        {
            BuildHints();
            TellAboutControllerMode();
        };
        LocalizationService.LanguageChanged += (_, _) => BuildHints();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.F11 && !e.IsRepeat)
            {
                e.Handled = true;
                ToggleControllerMode();
            }
        };
        pad.Start();

        // Aberto pelo "Iniciar com o Windows" a janela fica na bandeja: nada de tela cheia.
        if (App.Settings.Current.StartInControllerMode && ShowInTaskbar)
        {
            ToggleControllerMode();
        }
    }

    /// <summary>Um item da biblioteca (capa ou linha da lista), onde A abre o jogo.</summary>
    public bool IsLibraryItem(object? element) =>
        LibraryNav.IsChecked == true && element is FrameworkElement { DataContext: AppItemViewModel } and (System.Windows.Controls.Button or ListBoxItem);

    /// <summary>Leva o foco para o que importa na página: o item escolhido ou o primeiro controle.</summary>
    public void FocusContent()
    {
        if (LibraryStore.Instance.IsFirstRun)
        {
            FirstRunDone.Focus();
        }
        else if (LibraryNav.IsChecked == true && _library is not null)
        {
            _library.FocusSelected();
        }
        else
        {
            (ContentFrame.Content as Page)?.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        }
    }

    /// <param name="item">O item com o foco, se for um.</param>
    public void OnGamepadButton(GamepadButtons button, AppItemViewModel? item, FrameworkElement? focused)
    {
        if (button == GamepadButtons.Menu)
        {
            ToggleControllerMode();
            return;
        }

        if (LibraryStore.Instance.IsFirstRun)
        {
            return;
        }

        var library = LibraryNav.IsChecked == true ? _library : null;
        var target = item ?? library?.ViewModel.Selected;
        switch (button)
        {
            case GamepadButtons.B:
                GoBack(library, focused);
                break;
            case GamepadButtons.X when library?.ViewModel.IsSelecting == true:
                library.OpenMarkedMenu(focused is not null && item is not null ? focused : ContentFrame);
                GamepadNavigator.WhenReady(() => _navigator?.SendKey(Key.Down));
                break;
            case GamepadButtons.X when target is not null:
                ItemActions.ShowMenu(
                    focused is not null && item is not null ? focused : ContentFrame, target, focused?.Tag as long?, library is null ? null : () => library.StartSelecting(target));
                GamepadNavigator.WhenReady(() => _navigator?.SendKey(Key.Down)); // já com a primeira opção marcada
                break;
            case GamepadButtons.Y when target is not null:
                LibraryStore.Instance.ShowNotice(LocalizationService.Format(target.IsFavorite ? "Notice_Unfavorited" : "Notice_Favorited", target.Name));
                _ = LibraryStore.Instance.SetFavoriteAsync(target, !target.IsFavorite);
                break;
            case GamepadButtons.LeftShoulder or GamepadButtons.RightShoulder:
                var section = Array.FindIndex(Sections, s => s.IsChecked == true) + (button == GamepadButtons.LeftShoulder ? -1 : 1);
                Sections[(section + Sections.Length) % Sections.Length].IsChecked = true;
                GamepadNavigator.WhenReady(FocusContent);
                break;
            case GamepadButtons.LeftTrigger or GamepadButtons.RightTrigger when library is not null:
                library.ViewModel.MoveKind(button == GamepadButtons.LeftTrigger ? -1 : 1);
                GamepadNavigator.WhenReady(FocusContent);
                break;
            case GamepadButtons.View:
                LibraryNav.IsChecked = true;
                if (_library is { } page && GamepadKeyboard.Show(LocalizationService.Get("Search_Title"), page.ViewModel.SearchText) is { } text)
                {
                    page.ViewModel.SearchText = text.Trim();
                    GamepadNavigator.WhenReady(FocusContent);
                }

                break;
        }
    }

    /// <summary>B: fecha um erro, limpa a busca, volta para os itens ou volta para a biblioteca, o que vier primeiro.</summary>
    private void GoBack(LibraryPage? library, FrameworkElement? focused)
    {
        if (LibraryStore.Instance.DismissError())
        {
            return;
        }

        if (library is null)
        {
            LibraryNav.IsChecked = true;
        }
        else if (library.ViewModel.IsSelecting)
        {
            library.ViewModel.StopSelecting();
        }
        else if (library.ViewModel.SearchText.Length > 0)
        {
            library.ViewModel.SearchText = "";
        }
        else if (IsLibraryItem(focused))
        {
            return;
        }

        GamepadNavigator.WhenReady(FocusContent);
    }

    /// <summary>Entra no modo controle ou sai dele, voltando a janela para como estava.</summary>
    public void ToggleControllerMode()
    {
        if (!ControllerMode.IsOn)
        {
            SavePlacement();
            LibraryStore.Instance.CloseNotice(TipText());
            var screen = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
            ControllerMode.Set(true, screen.Bounds.Height / VisualTreeHelper.GetDpi(this).DpiScaleY);

            // Passa por Normal: uma janela já maximizada continuaria sem cobrir a barra de tarefas.
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;

            // O WPF-UI recua o conteúdo de toda janela maximizada; em tela cheia isso vira uma moldura em volta.
            if (FindFrame(this) is { } frame)
            {
                frame.Padding = default;
            }
        }
        else
        {
            var state = _openState;
            WindowState = WindowState.Normal;
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            ControllerMode.Set(false);
            WindowState = state;
        }

        TitleBar.Visibility = TitleBackdrop.Visibility = ControllerMode.IsOn ? Visibility.Collapsed : Visibility.Visible;
        Root.LayoutTransform = ControllerMode.IsOn ? new ScaleTransform(ControllerMode.Scale, ControllerMode.Scale) : Transform.Identity;
        ApplyLayout();
        BuildHints();
        GamepadNavigator.WhenReady(FocusContent);
    }

    private static Wpf.Ui.Controls.ClientAreaBorder? FindFrame(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as Wpf.Ui.Controls.ClientAreaBorder ?? FindFrame(child)) is { } frame)
            {
                return frame;
            }
        }

        return null;
    }

    /// <summary>Na primeira vez que um controle aparece, conta que o modo existe. Depois não repete.</summary>
    private void TellAboutControllerMode()
    {
        if (!GamepadService.Instance.IsConnected || App.Settings.Current.GamepadTipShown || ControllerMode.IsOn || LibraryStore.Instance.IsFirstRun)
        {
            return;
        }

        App.Settings.TrySave(App.Settings.Current with { GamepadTipShown = true });
        LibraryStore.Instance.ShowNotice(
            TipText(),
            LocalizationService.Get("Controller_Enter"),
            () =>
            {
                if (!ControllerMode.IsOn)
                {
                    ToggleControllerMode();
                }
            },
            TimeSpan.FromSeconds(15));
    }

    private static string TipText() => LocalizationService.Format("Notice_Gamepad", GlyphOf(GamepadButtons.Menu));

    /// <summary>A faixa de baixo do modo controle: o que cada botão faz na página atual.</summary>
    private void BuildHints()
    {
        PadHints.Visibility = ControllerMode.IsOn ? Visibility.Visible : Visibility.Collapsed;
        PadHintItems.Children.Clear();
        if (!ControllerMode.IsOn)
        {
            return;
        }

        var inLibrary = LibraryNav.IsChecked == true;
        var selecting = inLibrary && _library?.ViewModel.IsSelecting == true;
        AddHint(selecting ? "Hint_Mark" : inLibrary ? "Hint_Open" : "Hint_Choose", GamepadButtons.A);
        AddHint("Hint_Back", GamepadButtons.B);
        if (inLibrary)
        {
            AddHint("Hint_Options", GamepadButtons.X);
            AddHint("Hint_Favorite", GamepadButtons.Y);
            AddHint("Hint_Filter", GamepadButtons.LeftTrigger, GamepadButtons.RightTrigger);
        }

        AddHint("Hint_Section", GamepadButtons.LeftShoulder, GamepadButtons.RightShoulder);
        AddHint("Hint_Search", GamepadButtons.View);
        PadExitGlyph.Text = GlyphOf(GamepadButtons.Menu);
    }

    private void AddHint(string text, params GamepadButtons[] buttons)
    {
        foreach (var button in buttons)
        {
            var glyph = new TextBlock { Text = GlyphOf(button), Style = (Style)PadHints.FindResource("PadGlyph") };
            PadHintItems.Children.Add(new Border { Child = glyph, Style = (Style)PadHints.FindResource("PadGlyphFrame") });
        }

        PadHintItems.Children.Add(new TextBlock { Text = LocalizationService.Get(text), Style = (Style)PadHints.FindResource("PadHint") });
    }

    /// <summary>O que está escrito no botão, conforme o controle ligado.</summary>
    private static string GlyphOf(GamepadButtons button)
    {
        var sony = GamepadService.Instance.Kind == GamepadKind.PlayStation;
        return button switch
        {
            GamepadButtons.A => sony ? "✕" : "A",
            GamepadButtons.B => sony ? "○" : "B",
            GamepadButtons.X => sony ? "□" : "X",
            GamepadButtons.Y => sony ? "△" : "Y",
            GamepadButtons.LeftShoulder => sony ? "L1" : "LB",
            GamepadButtons.RightShoulder => sony ? "R1" : "RB",
            GamepadButtons.LeftTrigger => sony ? "L2" : "LT",
            GamepadButtons.RightTrigger => sony ? "R2" : "RT",
            GamepadButtons.Menu => sony ? "Options" : "☰",
            GamepadButtons.View => sony ? "Create" : "⧉",
            _ => "",
        };
    }

    private void OnExitControllerMode(object sender, RoutedEventArgs e) => ToggleControllerMode();
}
