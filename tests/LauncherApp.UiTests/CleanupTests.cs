using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.UiTests;

/// <summary>Organizar e limpar a biblioteca: vários itens de uma vez, espaço em disco e coleções automáticas.</summary>
public class CleanupTests
{
    [UiFact]
    public void Many_items_are_marked_hidden_and_brought_back()
    {
        foreach (var layout in Enum.GetValues<LibraryLayout>())
        {
            using var app = new AppSession { Layout = layout.ToString() };
            app.Seed(AppKind.Game, "Alfa", "Beta", "Gama", "Delta");
            app.Start();
            app.Until(() => Card(app, "Alfa") is not null, $"o card Alfa ({layout})");
            app.Main.SetForeground();

            using (Keyboard.Pressing(VirtualKeyShort.CONTROL))
            {
                Card(app, "Alfa")!.Click();
            }

            app.Until(() => app.Find("SelectionCount").Name == "1 selecionado" && IsMarked(app, "Alfa"), $"o Ctrl+clique marcar ({layout})");
            using (Keyboard.Pressing(VirtualKeyShort.SHIFT))
            {
                Card(app, "Delta")!.Click();
            }

            app.Until(() => app.Find("SelectionCount").Name == "3 selecionados" && IsMarked(app, "Beta"), $"o Shift+clique marcar o intervalo ({layout})");
            Card(app, "Beta")!.Click(); // com a seleção aberta, um clique sozinho também marca e desmarca
            app.Until(() => app.Find("SelectionCount").Name == "2 selecionados" && !IsMarked(app, "Beta"), $"o clique desmarcar ({layout})");
            AppSession.Shot($"selecao-{layout}");

            app.Find("MarkHideButton").AsButton().Invoke();
            app.Until(() => Hidden(app) == "Alfa, Delta", $"os dois ficarem escondidos ({layout})");
            app.Until(() => app.Main.FindFirstDescendant("SelectionCount") is null, $"a seleção terminar ({layout})");
            app.Find("NoticeButton").AsButton().Invoke();
            app.Until(() => Hidden(app) == "" && Card(app, "Alfa") is not null, $"o Desfazer devolver os dois ({layout})");
        }
    }

    [UiFact]
    public void Marks_go_to_favorites_and_collections_from_the_keyboard()
    {
        using var app = new AppSession();
        app.Seed("Alfa", "Beta", "Gama");
        app.Library.CreateCollection("Trabalho");
        app.Start();
        app.Until(() => Card(app, "Alfa") is not null, "o card Alfa");
        app.Main.SetForeground();
        app.Until(
            () =>
            {
                Card(app, "Alfa")!.Focus();
                return Card(app, "Alfa")!.Properties.HasKeyboardFocus.Value;
            },
            "o foco na Alfa");

        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        app.Until(() => app.Find("SelectionCount").Name == "3 selecionados", "o Ctrl+A marcar tudo");
        Keyboard.Type(VirtualKeyShort.ENTER);
        app.Until(() => app.Find("SelectionCount").Name == "2 selecionados", "o Enter desmarcar em vez de abrir");
        app.Find("MarkCollectionButton").AsButton().Invoke();
        app.FindInPopups("Trabalho").AsMenuItem().Invoke();
        app.Until(() => app.Library.GetCollections()[0].AppKeys.Count == 2, "os dois entrarem na coleção");

        // O botão do topo não aparece na tela pequena da CI.
        app.Until(() => app.Main.FindFirstDescendant("SelectionCount") is null, "a seleção terminar");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        app.Until(() => app.Find("SelectionCount").Name == "3 selecionados", "o Ctrl+A marcar tudo de novo");
        app.Find("MarkFavoriteButton").AsButton().Invoke();
        app.Until(() => app.Library.GetAll().All(i => i.Favorite), "todos virarem favoritos");

        app.Until(() => app.Main.FindFirstDescendant("SelectionCount") is null, "a seleção terminar de novo");
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        app.Find("SelectionCount");
        Keyboard.Type(VirtualKeyShort.ESCAPE);
        app.Until(() => app.Main.FindFirstDescendant("SelectionCount") is null, "o Esc sair da seleção");
        Assert.Equal(AppSession.NoCrash, app.CrashLog());
    }

    /// <summary>A lista mede a pasta de quem não informa o tamanho e separa o que está parado.</summary>
    [UiFact]
    public void Space_page_shows_the_largest_and_what_is_not_used()
    {
        using var app = new AppSession { Theme = LauncherApp.Core.Themes.ThemeCatalog.Neutro };
        var folder = Path.Combine(app.DataDir, "Programas", "Beta");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "beta.exe"), new byte[3 * 1024 * 1024]);
        app.Library.Initialize();
        Add(app, "Alfa", AppKind.Game, size: 5L << 30, folder: @"C:\Teste\Alfa");
        Add(app, "Beta", AppKind.App, size: null, folder: folder);
        Add(app, "Gama", AppKind.Game, size: 40L << 30, folder: @"C:\Teste\Gama");
        app.Library.RecordPlay(KeyOf(app, "Gama"), DateTimeOffset.Now.AddDays(-2), TimeSpan.FromHours(1));
        app.Library.RecordPlay(KeyOf(app, "Alfa"), DateTimeOffset.Now.AddMonths(-7), TimeSpan.FromHours(1));
        app.Start();
        app.Until(() => app.Library.GetAll().Single(i => i.DisplayName == "Beta").SizeBytes == 3 * 1024 * 1024, "o tamanho da pasta ser calculado");

        app.Find("SpaceNav").Patterns.SelectionItem.Pattern.Select();
        app.Until(() => Listed(app) == "Gama, Alfa, Beta", "a lista do maior para o menor");
        app.Until(() => app.Main.FindFirstDescendant(c => c.ByName("Disco C:")) is not null, "o disco C");
        AppSession.Shot("espaco");

        app.Find("SpaceUnused6").Patterns.SelectionItem.Pattern.Select();
        app.Until(() => Listed(app) == "Alfa", "só o que está parado há 6 meses");
        app.Until(() => app.Find("SpaceSummary").Name.StartsWith("1 item,", StringComparison.Ordinal), "o resumo de um item só");
        app.Find("SpaceUnused12").Patterns.SelectionItem.Pattern.Select();
        app.Until(() => Listed(app) == "", "nada parado há 1 ano");
        Assert.Equal(AppSession.NoCrash, app.CrashLog());
    }

    [UiFact]
    public void An_automatic_collection_follows_its_rule()
    {
        using var app = new AppSession();
        app.Seed(AppKind.Game, "Alfa", "Beta");
        app.Seed(AppKind.App, "Gama");
        app.Library.RecordPlay(KeyOf(app, "Beta"), DateTimeOffset.Now.AddDays(-1), TimeSpan.FromHours(1));
        app.Start();

        app.Find("CollectionsNav").Patterns.SelectionItem.Pattern.Select();
        app.Find("NewAutoCollection").AsButton().Invoke();
        app.FindInDialogs("RuleKind").AsComboBox().Select("Nunca usados");
        app.FindInDialogs("RuleOnly").AsComboBox().Select("Jogos");
        app.Until(() => app.FindInDialogs("RuleName").AsTextBox().Text == "Nunca jogados", "o nome acompanhar a regra");
        AppSession.Shot("colecao-automatica-dialogo");
        app.FindInDialogs("DialogConfirm").AsButton().Invoke();

        app.Until(() => app.Library.GetCollections() is [{ Rule: { Kind: CollectionRuleKind.NeverUsed, Only: AppKind.Game } }], "a coleção ser criada");
        app.Until(() => Card(app, "Alfa") is not null && Card(app, "Beta") is null && Card(app, "Gama") is null, "só a Alfa estar nela");
        AppSession.Shot("colecao-automatica");

        app.Find("LibraryNav").Patterns.SelectionItem.Pattern.Select();
        app.Until(() => app.Main.FindFirstDescendant(c => c.ByName("Nunca jogados")) is not null || Count(app, "Alfa") == 2, "a coleção ser uma estante");
        app.Library.RecordPlay(KeyOf(app, "Alfa"), DateTimeOffset.Now, TimeSpan.FromHours(1));
        app.Main.SetForeground();
        Keyboard.Type(VirtualKeyShort.F5);
        app.Find("CollectionsNav").Patterns.SelectionItem.Pattern.Select();
        app.Until(() => Card(app, "Alfa") is null, "a Alfa sair da coleção depois de jogada");
        Assert.Equal(AppSession.NoCrash, app.CrashLog());
    }

    /// <summary>No controle: X abre as opções, A marca, B sai.</summary>
    [UiFact]
    public void The_gamepad_marks_items()
    {
        using var app = new AppSession();
        app.Seed(AppKind.Game, "Alfa", "Beta");
        app.ConnectGamepad();
        app.Start();
        app.Until(() => Card(app, "Alfa") is not null, "o card Alfa");
        app.Main.SetForeground();
        app.Until(() => app.Main.FindFirstDescendant(c => c.ByName("Modo controle").And(c.ByControlType(ControlType.Button))) is not null, "o aviso do controle");

        app.Press("Down");
        app.Press("X");
        app.FindInPopups("Selecionar vários").AsMenuItem().Invoke();
        app.Until(() => app.Find("SelectionCount").Name == "1 selecionado", "a seleção começar pelo item");
        app.Press("Right");
        app.Press("A");
        app.Until(() => app.Find("SelectionCount").Name == "2 selecionados", "o A marcar o outro");
        app.Press("B");
        app.Until(() => app.Main.FindFirstDescendant("SelectionCount") is null, "o B sair da seleção");
    }

    private static void Add(AppSession app, string name, AppKind kind, long? size, string folder) => app.Library.AddManual(
        new AppEntry
        {
            Source = AppSource.Manual, SourceId = name, Name = name, Kind = kind, SizeBytes = size, InstallPath = folder,
            ExePath = Path.Combine(folder, name.ToLowerInvariant() + ".exe"), InstalledAt = DateTimeOffset.Now.AddMonths(-8),
        },
        null,
        DateTimeOffset.Now);

    private static string KeyOf(AppSession app, string name) => app.Library.GetAll().Single(i => i.DisplayName == name).Entry.Key;

    private static string Hidden(AppSession app) => string.Join(", ", app.Library.GetAll().Where(i => i.Hidden).Select(i => i.DisplayName).Order());

    /// <summary>Os nomes na lista de espaço, de cima para baixo.</summary>
    private static string Listed(AppSession app) => string.Join(", ", app.Find("SpaceList").FindAllDescendants(c => c.ByControlType(ControlType.Text))
        .Where(t => t.Name is "Alfa" or "Beta" or "Gama").OrderBy(t => t.BoundingRectangle.Y).Select(t => t.Name));

    private static List<AutomationElement> Cards(AppSession app, string name) =>
        [.. app.Main.FindAllDescendants(c => c.ByName(name).And(c.ByControlType(ControlType.Button)))];

    private static AutomationElement? Card(AppSession app, string name) => Cards(app, name).FirstOrDefault();

    private static int Count(AppSession app, string name) => Cards(app, name).Count;

    private static bool IsMarked(AppSession app, string name) => Card(app, name)?.Properties.ItemStatus.ValueOrDefault == "Selecionado";
}
