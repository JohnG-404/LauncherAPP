using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.UiTests;

public class LayoutTests
{
    [UiFact]
    public void Choosing_a_layout_changes_the_library_and_is_remembered()
    {
        using var app = new AppSession();
        app.Seed(AppKind.Game, "Alfa", "Beta");
        app.Start();
        app.Until(() => Card(app, "Alfa") is not null, "o card Alfa");

        Choose(app, "LayoutPainel");
        app.Until(() => app.Find("HeroTitle").BoundingRectangle.X > Card(app, "Beta")!.BoundingRectangle.Right, "os detalhes à direita");

        Choose(app, "LayoutPalco");
        app.Until(() => NavigationOnTop(app), "a navegação ir para o alto");
        app.CloseApp();

        app.Start();
        app.Until(() => NavigationOnTop(app), "o Palco voltar");
    }

    /// <summary>Item sem launcher não ganha um botão apagado, na vitrine da Prateleira nem no Painel.</summary>
    [UiFact]
    public void Items_without_a_launcher_have_no_origin_button()
    {
        foreach (var layout in new[] { LibraryLayout.Prateleira, LibraryLayout.Painel })
        {
            using var app = new AppSession { Layout = layout.ToString() };
            app.Seed(AppKind.Game, "Alfa");
            app.Start();
            app.Until(() => Hero(app) == "Alfa", $"a Alfa nos detalhes ({layout})");

            Assert.NotNull(app.Main.FindFirstDescendant(c => c.ByName("Abrir pasta")));
            Assert.Null(app.Main.FindFirstDescendant(c => c.ByName("Sem launcher")));
        }
    }

    /// <summary>Nas duas telas novas as setas andam pelos itens e o escolhido é o que os detalhes mostram.</summary>
    [UiFact]
    public void Arrows_choose_items_in_the_other_layouts()
    {
        foreach (var layout in new[] { LibraryLayout.Palco, LibraryLayout.Painel })
        {
            using var app = new AppSession { Layout = layout.ToString() };
            app.Seed(AppKind.Game, "Alfa", "Beta", "Gama");
            app.Start();
            app.Until(() => Card(app, "Alfa") is not null, $"o card Alfa ({layout})");
            app.Main.SetForeground();
            app.Until(
                () =>
                {
                    Card(app, "Alfa")!.Focus();
                    return Card(app, "Alfa")!.Properties.HasKeyboardFocus.Value;
                },
                $"o foco na Alfa ({layout})");

            Keyboard.Type(VirtualKeyShort.RIGHT);
            app.Until(() => Hero(app) == "Beta", $"a seta levar à Beta ({layout})");
            Keyboard.Type(VirtualKeyShort.END);
            app.Until(() => Hero(app) == "Gama", $"End levar à Gama ({layout})");
            Keyboard.Type(VirtualKeyShort.LEFT);
            app.Until(() => Hero(app) == "Beta", $"a seta voltar à Beta ({layout})");
        }
    }

    /// <summary>Na menor janela possível, os botões do topo continuam dentro dela.</summary>
    [UiFact]
    public void The_smallest_window_keeps_the_top_buttons_inside()
    {
        foreach (var layout in Enum.GetValues<LibraryLayout>())
        {
            using var app = new AppSession { Layout = layout.ToString() };
            app.Seed(AppKind.Game, "Alfa", "Beta");
            app.Start();
            app.Until(() => Card(app, "Alfa") is not null, $"o card Alfa ({layout})");

            var width = app.Main.BoundingRectangle.Width;
            app.Main.Patterns.Transform.Pattern.Resize(960, 640);
            app.Until(() => app.Main.BoundingRectangle.Width < width, "a janela encolher");
            app.Until(
                () => app.Find("ShowListButton").BoundingRectangle is { IsEmpty: false } button && button.Right <= app.Main.BoundingRectangle.Right,
                $"o último botão do topo caber ({layout})");
        }
    }

    /// <summary>A busca só encolhe quando falta espaço: com vão sobrando antes dos botões da direita, ela fica inteira.</summary>
    [UiFact]
    public void The_search_box_takes_the_free_space_before_the_gap()
    {
        using var app = new AppSession();
        app.Seed(AppKind.Game, "Alfa", "Beta");
        app.Start();
        app.Until(() => Card(app, "Alfa") is not null, "o card Alfa");

        app.Until(
            () =>
            {
                var search = app.Find("SearchBox").BoundingRectangle;
                var rescan = app.FindByName("Reescanear").BoundingRectangle;
                var middle = new[] { "SortButton", "HistoryButton", "SurpriseButton", "SelectButton" }
                    .Select(id => app.Main.FindFirstDescendant(id)?.BoundingRectangle)
                    .Max(r => r is { IsEmpty: false } box ? box.Right : 0);
                return search.Width >= 295 || rescan.Left - middle <= 24;
            },
            "a busca usar o espaço livre do topo");
    }

    private static void Choose(AppSession app, string layout)
    {
        app.Find("CustomizeNav").Patterns.SelectionItem.Pattern.Select();
        app.Find(layout).AsButton().Invoke();
        app.Find("LibraryNav").Patterns.SelectionItem.Pattern.Select();
    }

    /// <summary>No Palco as páginas ficam lado a lado no alto; nas outras telas, uma embaixo da outra.</summary>
    private static bool NavigationOnTop(AppSession app) =>
        app.Find("CustomizeNav").BoundingRectangle.X > app.Find("LibraryNav").BoundingRectangle.Right;

    private static AutomationElement? Card(AppSession app, string name) =>
        app.Main.FindFirstDescendant(c => c.ByName(name).And(c.ByControlType(ControlType.Button)));

    private static string Hero(AppSession app) => app.Main.FindFirstDescendant("HeroTitle")?.Name ?? "";
}
