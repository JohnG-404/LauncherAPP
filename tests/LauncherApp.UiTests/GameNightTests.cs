using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.UiTests;

/// <summary>O que está aberto, as atualizações, a situação dos jogos, o sorteio e a ordem das coleções.</summary>
public class GameNightTests
{
    [UiFact]
    public void Running_page_lists_an_open_game_and_ends_it()
    {
        using var app = new AppSession();
        var folder = Directory.CreateDirectory(Path.Combine(app.DataDir, "Jogos", "Alfa")).FullName;
        var exe = Path.Combine(folder, "Alfa.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe);
        app.Library.Initialize();
        app.Library.AddManual(
            new AppEntry { Source = AppSource.Manual, SourceId = "Alfa", Name = "Alfa", Kind = AppKind.Game, ExePath = exe, InstallPath = folder }, null, DateTimeOffset.Now);
        app.Start();
        app.Find("RunningNav").Patterns.SelectionItem.Pattern.Select();
        app.FindByName("Nada da sua biblioteca está aberto agora.");

        using var game = Process.Start(new ProcessStartInfo(exe, "-n 300 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            var end = app.FindByName("Encerrar Alfa");
            Assert.False(app.FindByName("Fechar Alfa").IsEnabled); // não tem janela
            app.Until(() => app.Find("RunningSummary").Name.StartsWith("1 abertos", StringComparison.Ordinal), "o resumo contar um");
            AppSession.Shot("abertos");

            end.AsButton().Invoke();
            app.FindInDialogs("DialogTitle");
            Assert.False(game.HasExited); // só depois da confirmação
            AppSession.Shot("abertos-encerrar");
            app.FindInDialogs("DialogConfirm").AsButton().Invoke();
            app.Until(() => game.HasExited, "o jogo ser encerrado");
            app.FindByName("Nada da sua biblioteca está aberto agora.");
        }
        finally
        {
            if (!game.HasExited)
            {
                game.Kill();
            }
        }

        Assert.Equal(AppSession.NoCrash, app.CrashLog());
    }

    [UiFact]
    public void Updates_page_installs_only_what_was_confirmed()
    {
        using var app = new AppSession();
        app.Seed("Alfa");
        app.Start();
        app.Find("UpdatesNav").Patterns.SelectionItem.Pattern.Select();
        app.Until(() => app.Find("UpdatesSummary").Name.StartsWith("O WinGet não está neste Windows", StringComparison.Ordinal), "o aviso de que não há WinGet");

        // Um WinGet de mentira: mostra a lista guardada, anota o que foi pedido e falha num dos programas.
        File.WriteAllText(Path.Combine(app.DataDir, "winget.cmd"), """
            @echo off
            if "%2"=="--id" (
              echo %3>>"%~dp0pedidos.txt"
              if "%3"=="Beta.Beta" (
                echo Installer failed with exit code: 1603
                exit 1
              )
              exit /b 0
            )
            type "%~dp0lista.txt"
            """.ReplaceLineEndings("\r\n"));
        File.WriteAllText(Path.Combine(app.DataDir, "lista.txt"), """
            Nome           ID                      Versão Disponível Origem
            ---------------------------------------------------------------
            Alfa 1.0 (x64) Alfa.Alfa               1.0    1.1        winget
            Beta           Beta.Beta               2.0    3.0        winget
            LauncherAPP    JohnG-404.LauncherAPP   1.0    9.9        winget
            3 atualizações disponíveis.

            Estes pacotes só podem ser atualizados por escolha:
            Nome           ID                      Versão Disponível Origem
            ---------------------------------------------------------------
            Gama           Gama.Gama               5.0    5.1        winget
            """.ReplaceLineEndings("\r\n"));
        app.Find("UpdatesCheck").AsButton().Invoke();
        app.Until(() => app.Find("UpdatesSummary").Name == "Com versão nova: 3", "os três programas, sem o próprio app");
        Assert.False(File.Exists(Path.Combine(app.DataDir, "pedidos.txt")));
        AppSession.Shot("atualizacoes");

        app.Find("UpdatesAll").AsButton().Invoke();
        app.FindInDialogs("DialogTitle");
        AppSession.Shot("atualizacoes-confirmar");
        app.FindInDialogs("DialogConfirm").AsButton().Invoke();
        app.FindByName("Atualizado");
        app.FindByName("Não concluiu: Installer failed with exit code: 1603");
        app.Until(() => app.Find("UpdatesCheck").IsEnabled, "a fila terminar");
        AppSession.Shot("atualizacoes-fim");
        Assert.Equal(["Alfa.Alfa", "Beta.Beta"], File.ReadAllLines(Path.Combine(app.DataDir, "pedidos.txt")).Select(l => l.Trim()));
        Assert.Equal(AppSession.NoCrash, app.CrashLog());
    }

    [UiFact]
    public void A_game_gets_status_rating_and_notes_and_the_filter_finds_it()
    {
        using var app = new AppSession { Layout = nameof(LibraryLayout.Painel) };
        app.Seed(AppKind.Game, "Alfa", "Beta");
        app.Seed("Gama");
        app.Start();
        app.Until(() => Card(app, "Alfa") is not null, "o card Alfa");
        app.Main.SetForeground();
        Card(app, "Alfa")!.RightClick();
        ClickInMenu(app, "Situação");
        ClickInMenu(app, "Situação, nota e anotações…");
        app.FindInDialogs("ReviewStatus").AsComboBox().Select("Zerado");
        app.FindInDialogs("ReviewRating").AsComboBox().Select("4 de 5");
        app.FindInDialogs("ReviewNotes").AsTextBox().Text = "Falta o final secreto.";
        AppSession.Shot("situacao-dialogo");
        app.FindInDialogs("DialogConfirm").AsButton().Invoke();
        app.Until(() => Alfa() is { Status: GameStatus.Finished, Rating: 4, Notes: "Falta o final secreto." }, "a situação ser gravada");

        app.Find("SortButton").AsButton().Invoke();
        ClickInMenu(app, "Zerado");
        app.Until(() => Card(app, "Alfa") is not null && Card(app, "Beta") is null && Card(app, "Gama") is null, "só a Alfa aparecer");
        Assert.Equal("Mostrando só jogos: Zerado", app.Find("StatusFilterText").Name);
        AppSession.Shot("situacao-filtro");
        app.Find("StatusFilterClear").AsButton().Invoke();
        app.Until(() => Card(app, "Beta") is not null && Card(app, "Gama") is not null, "os outros voltarem");
        Assert.Equal(AppSession.NoCrash, app.CrashLog());

        LibraryItem Alfa() => app.Library.GetAll().Single(i => i.DisplayName == "Alfa");
    }

    [UiFact]
    public void The_draw_shows_a_game_without_opening_it()
    {
        foreach (var layout in Enum.GetValues<LibraryLayout>())
        {
            using var app = new AppSession { Layout = layout.ToString() };
            app.Seed("Gama", "Delta");
            app.Seed(AppKind.Game, "Zeta");
            app.Start();
            app.Until(() => Card(app, "Zeta") is not null, $"o card Zeta ({layout})");
            app.Main.SetForeground();
            Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_J);
            app.FindByName("Que tal Zeta?");
            Assert.Equal("Jogar", app.Find("NoticeButton").Name);
            Assert.All(app.Library.GetAll(), i => Assert.Null(i.LastPlayed));
            AppSession.Shot($"sorteio-{layout}");
            Assert.Equal(AppSession.NoCrash, app.CrashLog());
        }
    }

    [UiFact]
    public void Collections_change_places_by_button_and_by_dragging()
    {
        using var app = new AppSession();
        app.Seed("Alfa");
        foreach (var name in new[] { "Um", "Dois", "Três" })
        {
            app.Library.CreateCollection(name);
        }

        app.Start();
        app.Find("CollectionsNav").Patterns.SelectionItem.Pattern.Select();
        Assert.False(app.FindByName("Subir Um").IsEnabled);
        app.FindByName("Descer Um").AsButton().Invoke();
        app.Until(() => Order(app) == "Dois, Um, Três", "a Um descer");
        app.FindByName("Subir Três").AsButton().Invoke();
        app.Until(() => Order(app) == "Dois, Três, Um", "a Três subir");
        AppSession.Shot("colecoes-ordem");

        // Pela alça, depois que a tela já mostra a ordem nova, da última para o lugar da primeira.
        app.Main.SetForeground();
        app.Until(() => TitleOf(app, "Dois").Y < TitleOf(app, "Três").Y && TitleOf(app, "Três").Y < TitleOf(app, "Um").Y, "a tela mostrar a ordem");
        var from = TitleOf(app, "Um");
        var to = TitleOf(app, "Dois");
        Mouse.MoveTo(from.X - 20, from.Y);
        Mouse.Down();
        for (var step = 1; step <= 10; step++)
        {
            Mouse.Position = new System.Drawing.Point(from.X - 20, from.Y + ((to.Y - from.Y) * step / 10));
            Thread.Sleep(60);
        }

        AppSession.Shot("colecoes-arrastando");
        Mouse.Up();
        app.Until(() => Order(app) == "Um, Dois, Três", $"a Um voltar para o começo (de {from} para {to}, janela {app.Main.BoundingRectangle})");
        Assert.Equal(AppSession.NoCrash, app.CrashLog());
    }

    /// <summary>O menu abre com uma animação: o clique só acerta a opção depois que ela para de se mexer.</summary>
    private static void ClickInMenu(AppSession app, string name)
    {
        var last = System.Drawing.Rectangle.Empty;
        app.Until(
            () =>
            {
                var (before, now) = (last, app.FindInPopups(name).BoundingRectangle);
                last = now;
                return !now.IsEmpty && now == before;
            },
            $"a opção {name} parar no lugar");
        app.FindInPopups(name).Click();
    }

    /// <summary>O canto esquerdo do nome da coleção, à altura do meio dele. A alça fica logo antes.</summary>
    private static System.Drawing.Point TitleOf(AppSession app, string name)
    {
        var box = app.Main.FindFirstDescendant(c => c.ByName(name).And(c.ByControlType(ControlType.Text)))!.BoundingRectangle;
        return new System.Drawing.Point(box.Left, box.Top + (box.Height / 2));
    }

    private static string Order(AppSession app) => string.Join(", ", app.Library.GetCollections().Select(c => c.Name));

    private static AutomationElement? Card(AppSession app, string name) =>
        app.Main.FindFirstDescendant(c => c.ByName(name).And(c.ByControlType(ControlType.Button)));
}
