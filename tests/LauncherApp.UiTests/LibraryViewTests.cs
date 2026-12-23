using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using LauncherApp.Core.Models;

namespace LauncherApp.UiTests;

public class LibraryViewTests
{
    [UiFact]
    public void Hiding_with_the_keyboard_can_be_undone()
    {
        using var app = new AppSession();
        app.Seed("Alfa", "Beta", "Gama");
        app.Start();

        FocusCard(app, "Beta");
        Keyboard.Type(VirtualKeyShort.DELETE);
        app.Until(() => Card(app, "Beta") is null, "a Beta sair da estante");
        app.Until(() => IsHidden(app, "Beta"), "a Beta ficar escondida");
        app.Until(() => Card(app, "Gama")!.Properties.HasKeyboardFocus.Value, "o foco ir para quem ocupou o lugar");

        var undo = app.Find("NoticeButton");
        Assert.Equal("Desfazer", undo.Name);
        undo.AsButton().Invoke();
        app.Until(() => Card(app, "Beta") is not null, "a Beta voltar");
        Assert.False(IsHidden(app, "Beta"));
    }

    [UiFact]
    public void An_error_stays_until_it_is_closed()
    {
        using var app = new AppSession();
        app.Seed("Alfa", "Beta"); // os executáveis não existem
        app.Start();

        FocusCard(app, "Alfa");
        Keyboard.Type(VirtualKeyShort.ENTER);
        var close = app.Find("NoticeClose");
        Thread.Sleep(TimeSpan.FromSeconds(8)); // um aviso comum some em 6
        Assert.NotNull(app.Main.FindFirstDescendant("NoticeClose"));

        close.AsButton().Invoke();
        app.Until(() => app.Main.FindFirstDescendant("NoticeClose") is null, "o erro sair da tela");
    }

    [UiFact]
    public void Arrows_move_between_covers_and_enter_opens_the_app_which_goes_to_recents()
    {
        using var app = new AppSession();
        app.Seed("Alfa", "Gama");
        app.Library.AddManual(
            new AppEntry { Source = AppSource.Manual, SourceId = "Beta", Name = "Beta", ExePath = Path.Combine(Environment.SystemDirectory, "whoami.exe") },
            null,
            DateTimeOffset.Now);
        app.Start();

        FocusCard(app, "Alfa");
        Keyboard.Type(VirtualKeyShort.RIGHT);
        app.Until(() => Hero(app) == "Beta" && Card(app, "Beta")!.Properties.HasKeyboardFocus.Value, "a seta levar à Beta");
        Keyboard.Type(VirtualKeyShort.END);
        app.Until(() => Hero(app) == "Gama", "End levar à última capa");
        Keyboard.Type(VirtualKeyShort.LEFT);
        app.Until(() => Hero(app) == "Beta", "a seta voltar à Beta");

        Assert.Null(app.Main.FindFirstDescendant(c => c.ByName("Usados recentemente")));
        Keyboard.Type(VirtualKeyShort.ENTER);
        app.Until(() => Cards(app).Count(c => c.Name == "Beta") == 2, "a Beta aparecer também em Recentes");
        Assert.NotNull(app.Library.GetAll().Single(i => i.DisplayName == "Beta").LastPlayed);
    }

    [UiFact]
    public void Sorting_by_size_changes_the_order_and_is_remembered()
    {
        using var app = new AppSession();
        app.Library.Initialize();
        foreach (var (name, size) in new[] { ("Alfa", 10L), ("Beta", 3000L), ("Gama", 200L) })
        {
            app.Library.AddManual(new AppEntry { Source = AppSource.Manual, SourceId = name, Name = name, ExePath = $@"C:\Teste\{name}.exe", SizeBytes = size }, null, DateTimeOffset.Now);
        }

        app.Start();
        app.Until(() => Order(app) == "Alfa, Beta, Gama", "a ordem por nome");
        app.Find("SortButton").AsButton().Invoke();
        app.FindInPopups("Tamanho").AsMenuItem().Invoke();
        app.Until(() => Order(app) == "Beta, Gama, Alfa", "a ordem por tamanho");
        app.CloseApp();

        app.Start();
        app.Until(() => Order(app) == "Beta, Gama, Alfa", "a ordem escolhida voltar");
    }

    /// <summary>Com 400 itens, só as fileiras perto da parte visível existem, e nenhuma capa fica cortada na lateral.</summary>
    [UiFact]
    public void A_large_library_only_draws_what_is_near_the_screen()
    {
        using var app = new AppSession();
        app.Seed(Enumerable.Range(1, 400).Select(i => $"Item {i:000}").ToArray());
        app.Start();

        FocusCard(app, "Item 001");
        Assert.InRange(Cards(app).Count, 1, 150);
        AssertInsideWindow(app);

        for (var i = 0; i < 12; i++)
        {
            Keyboard.Type(VirtualKeyShort.DOWN);
            Wait.UntilInputIsProcessed();
        }

        app.Until(() => Card(app, Hero(app)) is { } card && card.Properties.HasKeyboardFocus.Value && !card.Properties.IsOffscreen.Value, "a capa escolhida estar na tela com o foco");
        Assert.True(string.CompareOrdinal(Hero(app), "Item 012") > 0, "as setas não desceram: " + Hero(app));
        Assert.InRange(Cards(app).Count, 1, 150);

        var width = app.Main.BoundingRectangle.Width;
        app.Main.Patterns.Transform.Pattern.Resize(960, 640);
        app.Until(() => app.Main.BoundingRectangle.Width < width, "a janela encolher");
        app.Until(() => { AssertInsideWindow(app); return true; }, "as fileiras se ajustarem à largura");

        app.Find("SearchBox").AsTextBox().Text = "Item 399";
        app.Until(() => Cards(app) is [{ Name: "Item 399" }], "a busca achar o item");
    }

    [UiFact]
    public void Source_filter_only_lists_sources_with_items()
    {
        using var app = new AppSession();
        app.Seed("Alfa", "Beta");
        app.Start();
        FocusCard(app, "Alfa");

        var filter = app.Main.FindAllDescendants(c => c.ByControlType(ControlType.ComboBox)).Single().AsComboBox();
        filter.Expand();
        app.Until(() => filter.Items.Length == 2, "o filtro ter todas as origens e a manual");
        Assert.EndsWith("(2)", filter.Items[1].Name);
        filter.Collapse();
    }

    [UiFact]
    public void Item_leaves_recents_from_its_menu_and_can_come_back()
    {
        using var app = new AppSession();
        app.Seed("Alfa", "Beta");
        app.Library.RecordPlay(app.Library.GetAll().Single(i => i.DisplayName == "Beta").Entry.Key, DateTimeOffset.Now.AddHours(-1), TimeSpan.Zero);
        app.Start();
        app.Until(() => Hero(app) == "Beta" && Cards(app).Count(c => c.Name == "Beta") == 2, "a Beta estar em Recentes");

        app.FindByName("Mais ações").AsButton().Invoke();
        app.FindInPopups("Tirar de Recentes").AsMenuItem().Invoke();
        app.Until(() => Cards(app).Count(c => c.Name == "Beta") == 1, "a Beta sair de Recentes");

        app.Find("NoticeButton").AsButton().Invoke();
        app.Until(() => Cards(app).Count(c => c.Name == "Beta") == 2, "a Beta voltar");
    }

    [UiFact]
    public void Components_stay_out_of_the_way_until_asked_for()
    {
        using var app = new AppSession();
        app.Seed("Alfa");
        app.Library.AddManual(new AppEntry { Source = AppSource.Manual, SourceId = "Beta", Name = "Beta", Kind = AppKind.Component }, null, DateTimeOffset.Now);
        app.Start();
        app.Until(() => Card(app, "Alfa") is not null, "o card Alfa");
        Assert.Null(Card(app, "Beta"));

        var search = app.Find("SearchBox").AsTextBox();
        search.Text = "bet";
        app.Until(() => Card(app, "Beta") is not null && Card(app, "Alfa") is null, "a busca achar o componente");
        search.Text = "";
        app.Until(() => Card(app, "Beta") is null, "o componente sair de novo");

        var filter = app.Main.FindAllDescendants(c => c.ByControlType(ControlType.ComboBox)).Single().AsComboBox();
        filter.Expand();
        app.Until(() => filter.Items.Length == 3, "o filtro ter os componentes");
        filter.Items[2].Select();
        app.Until(() => Card(app, "Beta") is not null && Card(app, "Alfa") is null, "só os componentes aparecerem");
        AppSession.Shot("componentes");
    }

    private static List<AutomationElement> Cards(AppSession app) =>
        [.. app.Main.FindAllDescendants(c => c.ByControlType(ControlType.Button)).Where(b => b.Properties.Name.ValueOrDefault is { } n && IsSeeded(n))];

    private static bool IsSeeded(string name) => name is "Alfa" or "Beta" or "Gama" || name.StartsWith("Item ", StringComparison.Ordinal);

    private static AutomationElement? Card(AppSession app, string name) => Cards(app).FirstOrDefault(c => c.Name == name);

    private static string Order(AppSession app) => string.Join(", ", Cards(app).OrderBy(c => c.BoundingRectangle.X).Select(c => c.Name));

    private static string Hero(AppSession app) => app.Main.FindFirstDescendant("HeroTitle")?.Name ?? "";

    private static bool IsHidden(AppSession app, string name) => app.Library.GetAll().Single(i => i.DisplayName == name).Hidden;

    private static void FocusCard(AppSession app, string name)
    {
        app.Until(() => Card(app, name) is not null, "o card " + name);
        app.Main.SetForeground();
        app.Until(
            () =>
            {
                Card(app, name)!.Focus();
                return Card(app, name)!.Properties.HasKeyboardFocus.Value;
            },
            "o foco no card " + name);
    }

    private static void AssertInsideWindow(AppSession app)
    {
        var window = app.Main.BoundingRectangle;
        var cut = Cards(app).Where(c => c.BoundingRectangle is { IsEmpty: false } r && r.Right > window.Right).Select(c => c.Name).ToList();
        Assert.True(cut.Count == 0, "capas cortadas: " + string.Join(", ", cut));
    }
}
