using System.Drawing;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.UiTests;

public class GamepadTests
{
    /// <summary>Na janela comum, em cada tela principal: andar, abrir o menu e trocar de página.</summary>
    [UiFact]
    public void Gamepad_moves_around_the_window()
    {
        foreach (var layout in Enum.GetValues<LibraryLayout>())
        {
            using var app = Open(layout);
            app.Press("Down"); // o primeiro toque mostra onde o foco está
            app.Press("Right");
            app.Until(() => Hero(app) == "Beta", $"a direita levar à Beta ({layout})");
            AppSession.Shot($"controle-janela-{layout}");

            app.Press("X");
            app.FindInPopups("Propriedades");
            AppSession.Shot($"controle-menu-{layout}");
            app.Press("B");
            app.Press("Right");
            app.Until(() => Hero(app) == "Gama", $"o menu fechar e a direita levar à Gama ({layout})");

            app.Press("Y");
            app.Until(() => app.Library.GetAll().Single(i => i.DisplayName == "Gama").Favorite, $"a Gama virar favorita ({layout})");

            app.Press("RightShoulder");
            app.Until(() => IsOn(app, "CollectionsNav"), $"o RB abrir as coleções ({layout})");
            app.Press("B");
            app.Until(() => IsOn(app, "LibraryNav"), $"o B voltar para a biblioteca ({layout})");
        }
    }

    [UiFact]
    public void A_opens_the_chosen_item()
    {
        using var app = new AppSession();
        app.Library.Initialize();
        app.Library.AddManual(
            new AppEntry { Source = AppSource.Manual, SourceId = "w", Name = "Quem sou", Kind = AppKind.App, ExePath = Path.Combine(Environment.SystemDirectory, "whoami.exe") },
            null,
            DateTimeOffset.Now);
        app.ConnectGamepad();
        app.Start();
        app.FindByName("Quem sou");
        WaitForGamepad(app);
        app.Press("Down");
        app.Press("A");
        app.Until(() => app.Library.GetAll().Single().LastPlayed is not null, "o A abrir o item");
    }

    [UiFact]
    public void Controller_mode_fills_the_screen_and_gives_the_window_back()
    {
        using var app = Open(LibraryLayout.Painel);
        var window = app.Main.BoundingRectangle;

        app.Press("Menu");
        app.Find("PadExit");
        app.Until(() => app.Main.BoundingRectangle.Contains(Screen(app)), "a janela cobrir a tela toda");
        app.Press("Right");
        app.Until(() => Hero(app) == "Beta", "a direita andar pelo Palco");
        AppSession.Shot("modo-controle");

        app.Press("X");
        app.FindInPopups("Propriedades");
        AppSession.Shot("modo-controle-menu");
        app.Press("B");

        // Do item para os botões da vitrine, e de volta.
        app.Press("Up");
        AppSession.Shot("modo-controle-vitrine");
        app.Press("B");

        Search(app);
        app.Until(() => Hero(app) == "Gama", "a busca achar a Gama");
        app.Press("B");
        app.Until(() => Card(app, "Alfa") is not null, "o B limpar a busca");

        app.Press("RightTrigger", 2);
        app.Until(() => Card(app, "Alfa") is null && Card(app, "Bloco") is not null, "o RT mostrar só os aplicativos");
        app.Press("RightTrigger");
        app.Until(() => Card(app, "Alfa") is not null, "o RT voltar a mostrar tudo");

        app.Press("LeftShoulder");
        app.Until(() => IsOn(app, "SettingsNav"), "o LB abrir as configurações");
        app.Press("Down", 3);
        AppSession.Shot("modo-controle-configuracoes");

        app.Press("Menu");
        app.Until(() => app.Main.BoundingRectangle == window, "a janela voltar ao lugar");
        app.Press("B");
        app.Until(() => app.Find("ShowListButton").BoundingRectangle is { IsEmpty: false }, "o Painel voltar");
    }

    [UiFact]
    public void A_and_B_open_and_close_a_dialog()
    {
        using var app = Open(LibraryLayout.Prateleira);
        app.Press("RightShoulder");
        app.Until(() => IsOn(app, "CollectionsNav"), "o RB abrir as coleções");

        // O primeiro controle da página é "Nova coleção": A abre a pergunta e B fecha.
        app.Press("A");
        app.FindInDialogs("DialogConfirm");
        AppSession.Shot("controle-dialogo");
        app.Press("B");
        app.Until(() => app.Main.ModalWindows.Length == 0, "o B fechar o diálogo");
    }

    /// <summary>Escreve "g" no teclado da tela: ele abre no "q"; o "g" fica uma linha abaixo, quatro teclas à direita.</summary>
    private static void Search(AppSession app)
    {
        app.Press("View");
        var text = app.FindInDialogs("KeyboardText");
        app.Until(() => text.Name == "|", "o teclado abrir vazio");
        Thread.Sleep(300);
        app.Press("A");
        app.Until(() => text.Name == "q|", "o A escrever a letra");
        app.Press("X");
        app.Until(() => text.Name == "|", "o X apagar");
        app.Press("Down");
        app.Press("Right", 4);
        app.Press("A");
        app.Until(() => text.Name == "g|", "as direções andarem pelas letras");
        AppSession.Shot("modo-controle-teclado");
        app.Press("Menu");
    }

    private static AppSession Open(LibraryLayout layout)
    {
        var app = new AppSession { Layout = layout.ToString() };
        app.Seed(AppKind.Game, "Alfa", "Beta", "Gama");
        app.Seed(AppKind.App, "Bloco");
        app.ConnectGamepad();
        app.Start();
        app.Until(() => Card(app, "Alfa") is not null, $"o card Alfa ({layout})");
        WaitForGamepad(app);
        return app;
    }

    /// <summary>Antes de o app achar o controle, um botão apertado não conta. O aviso da primeira vez mostra que ele achou.</summary>
    private static void WaitForGamepad(AppSession app)
    {
        app.Main.SetForeground();
        app.Until(() => app.Main.FindFirstDescendant(c => c.ByName("Modo controle").And(c.ByControlType(ControlType.Button))) is not null, "o aviso do controle");
    }

    private static Rectangle Screen(AppSession app) => app.Main.Automation.GetDesktop().BoundingRectangle;

    private static bool IsOn(AppSession app, string page) => app.Find(page).Patterns.SelectionItem.Pattern.IsSelected.Value;

    private static AutomationElement? Card(AppSession app, string name) =>
        app.Main.FindFirstDescendant(c => c.ByName(name).And(c.ByControlType(ControlType.Button)));

    private static string Hero(AppSession app) => app.Main.FindFirstDescendant("HeroTitle")?.Name ?? "";
}
