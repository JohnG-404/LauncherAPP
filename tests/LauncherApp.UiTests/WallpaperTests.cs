using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Core.Themes;

namespace LauncherApp.UiTests;

public class WallpaperTests
{
    private static readonly Color Art = Color.FromArgb(0, 200, 0);

    /// <summary>
    /// O papel de parede tem listras pretas e brancas: se elas aparecem na vitrine, ele está por cima ou atravessando
    /// a arte do item escolhido. Vale também para quem não tem arte, que mostra a cor do item.
    /// </summary>
    [UiFact]
    public void The_showcase_shows_the_chosen_item_and_not_the_wallpaper()
    {
        using var app = new AppSession();
        app.Settings["Appearance"] = new { Wallpaper = new { Enabled = true, Folder = StripedWallpaper(app), Dim = 0 } };
        app.Seed(AppKind.Game, "Com arte", "Sem arte");
        AddCover(app, "Com arte");
        app.Start();
        app.Main.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);

        Choose(app, "Com arte");
        AppSession.Shot("wallpaper-com-arte");
        Expect(app, "a arte do jogo", row => row.All(p => Math.Abs(p.R - Art.R) < 12 && Math.Abs(p.G - Art.G) < 12 && Math.Abs(p.B - Art.B) < 12));

        Choose(app, "Sem arte");
        AppSession.Shot("wallpaper-sem-arte");
        Expect(app, "a cor do item sem arte", row => !Striped(row) && row.All(p => Math.Abs(p.G - Art.G) > 40));
    }

    /// <summary>No Palco a arte ocuparia a janela inteira: ali o papel de parede continua aparecendo.</summary>
    [UiFact]
    public void The_stage_keeps_the_wallpaper()
    {
        using var app = new AppSession();
        app.Settings["Appearance"] = new
        {
            Layout = nameof(LibraryLayout.Palco),
            Wallpaper = new { Enabled = true, Folder = StripedWallpaper(app), Dim = 0 },
        };
        app.Seed(AppKind.Game, "Com arte");
        AddCover(app, "Com arte");
        app.Start();
        app.Main.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);

        Choose(app, "Com arte");
        AppSession.Shot("wallpaper-palco");
        Expect(app, "o papel de parede no Palco", Striped);
    }

    /// <summary>
    /// Trocar o papel de parede no Wallpaper Engine muda o app sozinho: a imagem, as cores, o tom e o estilo. O Wallpaper
    /// Engine é de mentira, na pasta de dados do teste: só o config.json que o app acompanha.
    /// </summary>
    [UiFact]
    public void The_theme_changes_along_with_the_desktop()
    {
        using var app = new AppSession();
        var dark = PaintedWallpaper(app, "Cidade Neon", Color.FromArgb(14, 10, 34), Color.FromArgb(255, 40, 160), Color.FromArgb(0, 220, 240));
        var light = PaintedWallpaper(app, "Montanha clara", Color.FromArgb(244, 246, 250), Color.FromArgb(220, 60, 50), Color.FromArgb(60, 130, 220));
        var warm = PaintedWallpaper(app, "Fim de tarde", Color.FromArgb(96, 44, 30), Color.FromArgb(250, 150, 40), Color.FromArgb(230, 80, 90));
        SetDesktop(app, dark, warm);
        app.Settings["Appearance"] = new { Wallpaper = new { Enabled = true } }; // nenhum escolhido: usa o da área de trabalho
        app.Seed(AppKind.Game, "Aurora", "Bússola", "Cometa");
        app.Seed("Agenda", "Desenho", "Planilha");
        app.Start();
        app.Main.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);

        app.Until(() => SavedFolder(app) == "Cidade Neon" && RailBrightness(app) < 90, "o papel de parede escuro da área de trabalho");
        AppSession.Shot("we-segue-escuro");

        SetDesktop(app, light, warm);
        app.Until(() => SavedFolder(app) == "Montanha clara" && RailBrightness(app) > 170, "os painéis claros do papel de parede novo", TimeSpan.FromSeconds(15));
        AppSession.Shot("we-segue-claro");

        app.Find("CustomizeNav").Patterns.SelectionItem.Pattern.Select();
        app.Find("TabWe").Patterns.SelectionItem.Pattern.Select();
        AppSession.Shot("we-personalizar");
        var monitors = app.Find("WeMonitorBox").AsComboBox();
        monitors.Patterns.ScrollItem.PatternOrDefault?.ScrollIntoView();
        monitors.Expand();
        monitors.Items[1].Select();
        app.Until(() => SavedFolder(app) == "Fim de tarde" && RailBrightness(app) < 120, "o papel de parede do segundo monitor", TimeSpan.FromSeconds(15));
        AppSession.Shot("we-personalizar-monitor-2");
        app.Find("LibraryNav").Patterns.SelectionItem.Pattern.Select();
        AppSession.Shot("we-segue-monitor-2");
        app.CloseApp();
        Assert.Equal(AppSession.NoCrash, app.CrashLog());
    }

    /// <summary>
    /// Numa playlist o config.json fica parado e só o Wallpaper Engine aberto sabe o item da vez. Enquanto ele ainda está
    /// abrindo, perguntar abriria outra cópia dele.
    /// </summary>
    [UiFact]
    public void Follows_a_playlist_without_opening_a_second_wallpaper_engine()
    {
        using var app = new AppSession();
        var saved = PaintedWallpaper(app, "Guardado", Color.FromArgb(14, 10, 34), Color.FromArgb(255, 40, 160), Color.FromArgb(0, 220, 240));
        var first = PaintedWallpaper(app, "Primeiro da lista", Color.FromArgb(244, 246, 250), Color.FromArgb(220, 60, 50), Color.FromArgb(60, 130, 220));
        var second = PaintedWallpaper(app, "Segundo da lista", Color.FromArgb(96, 44, 30), Color.FromArgb(250, 150, 40), Color.FromArgb(230, 80, 90));
        SetDesktop(app, saved);
        using var engine = new FakeWallpaperEngine(Path.Combine(app.DataDir, "wallpaper_engine"));
        engine.Open(stillOpening: true);
        app.Settings["Appearance"] = new { Wallpaper = new { Enabled = true } };
        app.Seed(AppKind.Game, "Aurora");
        app.Start();
        app.Until(() => SavedFolder(app) == "Guardado", "o papel de parede guardado");
        Thread.Sleep(TimeSpan.FromSeconds(22)); // passa por uma conferência de tempos em tempos
        Assert.Equal((1, false), (engine.Calls, engine.OpenedAgain));

        engine.Close();
        engine.Show(first.Replace('\\', '/') + "/scene.json");
        engine.Open();
        app.Until(() => SavedFolder(app) == "Primeiro da lista", "o item da vez da playlist");
        engine.Show(second.Replace('\\', '/') + "/scene.json");
        app.Until(() => SavedFolder(app) == "Segundo da lista", "o item seguinte da playlist");
        Assert.False(engine.OpenedAgain);
        app.CloseApp();
        Assert.Equal(AppSession.NoCrash, app.CrashLog());
    }

    /// <summary>Todo estilo abre nos dois tons com as cores do papel de parede, e a Biblioteca continua inteira.</summary>
    [UiFact]
    public void Every_style_opens_in_both_tones()
    {
        foreach (var (style, tone) in WallpaperStyle.All.SelectMany(s => new[] { (s, "Dark"), (s, "Light") }))
        {
            using var app = new AppSession();
            var folder = PaintedWallpaper(app, "Praia", Color.FromArgb(60, 110, 150), Color.FromArgb(250, 170, 60), Color.FromArgb(240, 240, 230));
            app.Settings["Appearance"] = new { Wallpaper = new { Enabled = true, Folder = folder, FollowDesktop = false, Style = style, Tone = tone } };
            app.Seed(AppKind.Game, "Aurora", "Bússola");
            app.Seed("Agenda", "Planilha");
            app.Library.AddManual(
                new AppEntry { Source = AppSource.Manual, SourceId = "Mapas", Name = "Mapas", ExePath = @"C:\Teste\Mapas.exe", SizeBytes = 3L << 30 }, null, DateTimeOffset.Now);
            var program = Fakes.AddProgram(app, "Relógio", AppKind.App);
            app.Library.CreateCollection("Grandes", new CollectionRule(CollectionRuleKind.LargerThan, 1));
            app.Library.CreateCollection("Para depois"); // com duas, as setas de ordenar ficam ligadas
            app.Start();
            app.Main.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);
            app.Main.SetForeground(); // as cores são lidas da tela: outra janela por cima seria medida no lugar do app
            Mouse.Position = new Point(0, 0); // parado sobre um item, ele abriria uma dica por cima do texto medido
            app.Until(() => Card(app, "Aurora") is not null, "a Biblioteca no estilo " + style);
            app.Until(() => tone == "Light" ? RailBrightness(app) > 150 : RailBrightness(app) < 110, $"os painéis {tone} no estilo {style}");
            AppSession.Shot($"we-estilo-{style}-{tone}");
            foreach (var filter in new[] { "Jogos", "Aplicativos" })
            {
                var chip = app.Main.FindFirstDescendant(c => c.ByName(filter).And(c.ByControlType(ControlType.RadioButton)));
                Readable(chip!.BoundingRectangle, 4.5, $"o filtro {filter} no estilo {style} {tone}");
            }

            // Só a metade de cima: foi ali que o título saiu do marca-texto do Caderno.
            var title = app.Main.FindAllDescendants(c => c.ByControlType(ControlType.Text))
                .First(t => t.Name.EndsWith("Jogos", StringComparison.Ordinal) && t.BoundingRectangle.Top > app.Find("HeroTitle").BoundingRectangle.Bottom).BoundingRectangle;
            Readable(new Rectangle(title.X, title.Y, title.Width, title.Height / 2), 3, $"o título da estante no estilo {style} {tone}");
            if (style == ThemeCatalog.Terminal)
            {
                var card = Card(app, "Bússola")!.BoundingRectangle;
                Readable(new Rectangle(card.X + 20, card.Y + (card.Height / 4), card.Width - 40, card.Height / 3), 3, $"as iniciais da capa no estilo {style} {tone}");
            }

            CheckCleanupScreens(app, $"{style}-{tone}");
            CheckRunningAndUpdates(app, program, $"{style}-{tone}");
            app.CloseApp();
            Assert.Equal(AppSession.NoCrash, app.CrashLog());
        }
    }

    /// <summary>A barra da seleção, a página Espaço e a legenda das coleções automáticas também se leem sobre o papel de parede.</summary>
    private static void CheckCleanupScreens(AppSession app, string look)
    {
        app.Main.SetForeground();
        Card(app, "Aurora")!.Focus();
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        app.Find("SelectionCount");
        AppSession.Shot("we-selecao-" + look);
        foreach (var part in new[] { "SelectionCount", "MarkAllButton", "MarkHideButton", "MarkStopButton" })
        {
            Readable(app.Find(part).BoundingRectangle, 4.5, $"{part} no estilo {look}");
        }

        app.Find("SpaceNav").Patterns.SelectionItem.Pattern.Select();
        app.Until(() => Text(app, "Mapas") is not null, "a lista de espaço");
        AppSession.Shot("we-espaco-" + look);
        foreach (var part in new[] { "SpaceUnused3", "SpaceUnused6", "SpaceSummary", "SpaceMissing" })
        {
            Readable(app.Find(part).BoundingRectangle, 4.5, $"{part} no estilo {look}");
        }

        Readable(Text(app, "Mapas")!.BoundingRectangle, 4.5, $"o nome na lista de espaço no estilo {look}");
        Readable(Text(app, "sem registro de uso")!.BoundingRectangle, 4.5, $"o último uso no estilo {look}");

        app.Find("CollectionsNav").Patterns.SelectionItem.Pattern.Select();
        app.Until(() => Text(app, "Automática:") is not null, "a legenda da coleção automática");
        AppSession.Shot("we-colecao-" + look);
        string[] texts = ["Automática:", "Grandes", "Mapas"];
        if (look.StartsWith(ThemeCatalog.Wallpaper, StringComparison.Ordinal) || look.StartsWith(ThemeCatalog.Nave, StringComparison.Ordinal))
        {
            texts = [.. texts, "Adicionado por você"]; // só os cards destes dois estilos escrevem a origem
        }

        foreach (var text in texts)
        {
            Assert.True(Text(app, text) is not null, $"Falta o texto {text} em Coleções no estilo {look}");

            // No Fliperama o nome do aplicativo é branco sobre a cor da própria capa, não sobre a página: vale o mínimo das capas.
            var onCover = text == "Mapas" && look.StartsWith(ThemeCatalog.Fliperama, StringComparison.Ordinal);
            Readable(Text(app, text)!.BoundingRectangle, onCover ? 3 : 4.5, $"{text} em Coleções no estilo {look}");
        }

        // A alça, logo antes do nome, e a seta: são desenhos, com o mínimo de 3.
        var name = Text(app, "Grandes")!.BoundingRectangle;
        Readable(new Rectangle(name.Left - 28, name.Top + (name.Height / 2) - 12, 20, 24), 3, $"a alça de Coleções no estilo {look}");
        Readable(app.FindByName("Descer Grandes").BoundingRectangle, 3, $"a seta de Coleções no estilo {look}");

        var (on, off) = (Back(app.FindByName("Descer Grandes").BoundingRectangle), Back(app.FindByName("Subir Grandes").BoundingRectangle));
        Assert.True(Math.Max(Math.Abs(on.R - off.R), Math.Max(Math.Abs(on.G - off.G), Math.Abs(on.B - off.B))) < 24, $"A seta desligada se destaca no estilo {look}: {off}, e a ligada {on}");

        // O título da página, e não o botão da lateral com o mesmo nome.
        var title = app.Main.FindAllDescendants(c => c.ByName("Coleções").And(c.ByControlType(ControlType.Text))).MaxBy(t => t.BoundingRectangle.Height)!;
        Readable(title.BoundingRectangle, 4.5, $"o título de Coleções no estilo {look}");
    }

    /// <summary>As páginas Abertos e Atualizações, vazias e com linhas.</summary>
    private static void CheckRunningAndUpdates(AppSession app, string program, string look)
    {
        app.Find("RunningNav").Patterns.SelectionItem.Pattern.Select();
        app.Until(() => Text(app, "está aberto agora") is not null, "a página Abertos");
        Readable(Text(app, "está aberto agora")!.BoundingRectangle, 4.5, $"a página Abertos vazia no estilo {look}");
        using (var open = Fakes.Open(program))
        {
            try
            {
                var end = app.FindByName("Encerrar Relógio");
                app.Until(() => Text(app, "Relógio") is not null && Text(app, "segundo plano") is not null, "a linha do Relógio");
                AppSession.Shot("we-abertos-" + look);
                Readable(app.Find("RunningSummary").BoundingRectangle, 4.5, $"o resumo de Abertos no estilo {look}");
                Readable(Start(Text(app, "Relógio")!, 50), 4.5, $"o nome em Abertos no estilo {look}");
                Readable(Text(app, "segundo plano")!.BoundingRectangle, 4.5, $"a situação em Abertos no estilo {look}");
                Readable(end.BoundingRectangle, 4.5, $"o botão Encerrar no estilo {look}");
            }
            finally
            {
                open.Kill();
            }
        }

        app.Find("UpdatesNav").Patterns.SelectionItem.Pattern.Select();
        app.Until(() => app.Find("UpdatesSummary").Name.StartsWith("O WinGet não está", StringComparison.Ordinal), "a página Atualizações");
        Fakes.AddWinGet(app);
        app.Find("UpdatesCheck").AsButton().Invoke();
        var update = app.FindByName("Atualizar Beta");
        AppSession.Shot("we-atualizacoes-" + look);
        Readable(app.Find("UpdatesCheck").BoundingRectangle, 4.5, $"o botão de procurar atualizações no estilo {look}");
        Readable(app.Find("UpdatesSummary").BoundingRectangle, 4.5, $"o resumo de Atualizações no estilo {look}");
        Readable(Start(Text(app, "Beta")!, 28), 4.5, $"o nome em Atualizações no estilo {look}");
        Readable(Text(app, "3.0")!.BoundingRectangle, 4.5, $"as versões em Atualizações no estilo {look}");
        Readable(update.BoundingRectangle, 4.5, $"o botão Atualizar no estilo {look}");
    }

    /// <summary>Só o começo: numa coluna larga, as letras de um nome curto são menos de 1% da área e a medida sairia do fundo.</summary>
    private static Rectangle Start(AutomationElement text, int width) =>
        text.BoundingRectangle with { Width = Math.Min(width, text.BoundingRectangle.Width) };

    private static AutomationElement? Text(AppSession app, string part) =>
        app.Main.FindAllDescendants(c => c.ByControlType(ControlType.Text)).FirstOrDefault(t => t.Name.Contains(part, StringComparison.Ordinal));

    /// <summary>A cor mais comum da área é o fundo; a letra é o que mais se destaca dele. Mede a tela de verdade, com o que houver atrás.</summary>
    private static void Readable(Rectangle area, double min, string what)
    {
        area.Inflate(-2, -2); // sem a borda
        using var shot = Capture.Rectangle(area);
        var pixels = Enumerable.Range(0, shot.Bitmap.Width)
            .SelectMany(x => Enumerable.Range(0, shot.Bitmap.Height).Select(y => shot.Bitmap.GetPixel(x, y)))
            .Select(p => ThemeColors.ToHex(p.R, p.G, p.B)).ToList();
        var back = pixels.GroupBy(p => p[1] + "" + p[3] + p[5]).MaxBy(g => g.Count())!.First();
        var ranked = pixels.Select(p => ThemeColors.Contrast(p, back)).OrderDescending().ToList();
        var contrast = ranked[ranked.Count / 100]; // 1% dos pontos: um ponto perdido não conta como letra
        Assert.True(contrast >= min, $"Quase não dá para ler {what}: contraste {contrast:F1} sobre {back}");
    }

    /// <summary>A média dos tons mais comuns da área: o papel de parede muda um pouco de um ponto para o outro.</summary>
    private static (double R, double G, double B) Back(Rectangle area)
    {
        using var shot = Capture.Rectangle(area);
        var common = Enumerable.Range(0, shot.Bitmap.Width)
            .SelectMany(x => Enumerable.Range(0, shot.Bitmap.Height).Select(y => shot.Bitmap.GetPixel(x, y)))
            .GroupBy(p => (p.R / 16, p.G / 16, p.B / 16)).MaxBy(g => g.Count())!;
        return (common.Average(p => p.R), common.Average(p => p.G), common.Average(p => p.B));
    }

    private static void SetDesktop(AppSession app, params string[] folders)
    {
        var dir = Directory.CreateDirectory(Path.Combine(app.DataDir, "wallpaper_engine")).FullName;
        var selected = folders.Select((f, i) => (Key: "Monitor" + i, File: f.Replace('\\', '/') + "/scene.pkg")).ToDictionary(m => m.Key, m => new { file = m.File });
        File.WriteAllText(
            Path.Combine(dir, "config.json"),
            JsonSerializer.Serialize(new Dictionary<string, object> { [Environment.UserName] = new { general = new { wallpaperconfig = new { selectedwallpapers = selected } } } }));
    }

    private static string? SavedFolder(AppSession app)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(app.DataDir, "settings.json")));
            var wallpaper = doc.RootElement.GetProperty("Appearance").GetProperty("Wallpaper");
            return wallpaper.TryGetProperty("Folder", out var folder) ? Path.GetFileName(folder.GetString()) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null; // o app está gravando agora
        }
    }

    /// <summary>Claridade média (0 a 255) da barra lateral, abaixo dos botões.</summary>
    private static double RailBrightness(AppSession app)
    {
        var nav = app.Find("CustomizeNav").BoundingRectangle;
        var settings = app.Find("SettingsNav").BoundingRectangle;
        using var shot = Capture.Rectangle(new Rectangle(nav.Left + 10, ((nav.Bottom + settings.Top) / 2) - 20, nav.Width - 20, 40)); // a parte vazia, entre os botões
        double sum = 0;
        for (var x = 0; x < shot.Bitmap.Width; x++)
        {
            for (var y = 0; y < shot.Bitmap.Height; y++)
            {
                sum += shot.Bitmap.GetPixel(x, y).GetBrightness() * 255;
            }
        }

        return sum / (shot.Bitmap.Width * shot.Bitmap.Height);
    }

    /// <summary>Um fundo de uma cor com faixas e círculos de outras duas.</summary>
    private static string PaintedWallpaper(AppSession app, string title, Color back, Color first, Color second)
    {
        var folder = Directory.CreateDirectory(Path.Combine(app.DataDir, title)).FullName;
        using var bitmap = new Bitmap(1600, 900);
        using (var g = Graphics.FromImage(bitmap))
        {
            using var one = new SolidBrush(first);
            using var two = new SolidBrush(second);
            g.Clear(back);
            g.FillEllipse(one, 1050, 120, 260, 260);
            g.FillRectangle(two, 0, 700, 1600, 40);
            g.FillEllipse(two, 500, 480, 120, 120);
        }

        bitmap.Save(Path.Combine(folder, "preview.png"), ImageFormat.Png);
        File.WriteAllText(
            Path.Combine(folder, "project.json"),
            JsonSerializer.Serialize(new { title, type = "scene", file = "scene.json", preview = "preview.png" }));
        return folder;
    }

    private static void Choose(AppSession app, string name)
    {
        app.Until(() => Card(app, name) is not null, "o card " + name);
        Card(app, name)!.AsButton().Invoke();
        app.Until(() => app.Find("HeroTitle").Name == name, name + " na vitrine");
    }

    private static AutomationElement? Card(AppSession app, string name) =>
        app.Main.FindFirstDescendant(c => c.ByName(name).And(c.ByControlType(ControlType.Button)));

    private static void Expect(AppSession app, string what, Func<Color[], bool> check)
    {
        var seen = "";
        try
        {
            app.Until(
                () =>
                {
                    var row = ShowcaseRow(app);
                    seen = string.Join(" ", row.Where((_, i) => i % 20 == 0).Select(p => $"{p.R:X2}{p.G:X2}{p.B:X2}"));
                    return check(row);
                },
                what,
                TimeSpan.FromSeconds(10));
        }
        catch (TimeoutException)
        {
            Assert.Fail($"Não apareceu {what}. Cores na vitrine: {seen}");
        }
    }

    /// <summary>Uma linha de pixels à direita do nome do item, onde a arte aparece inteira e não há texto.</summary>
    private static Color[] ShowcaseRow(AppSession app)
    {
        var window = app.Main.BoundingRectangle;
        var title = app.Find("HeroTitle").BoundingRectangle;
        var area = new Rectangle(window.Left + (window.Width * 75 / 100), title.Top + (title.Height / 2), window.Width / 5, 1);
        using var shot = Capture.Rectangle(area);
        return Enumerable.Range(0, shot.Bitmap.Width).Select(x => shot.Bitmap.GetPixel(x, 0)).ToArray();
    }

    /// <summary>A cor do item muda aos poucos; as listras dão saltos de um ponto para os vizinhos.</summary>
    private static bool Striped(Color[] row) =>
        Enumerable.Range(0, row.Length - 4).Any(i => Math.Abs(row[i].R - row[i + 4].R) > 12);

    private static string StripedWallpaper(AppSession app)
    {
        var folder = Path.Combine(app.DataDir, "listras");
        Directory.CreateDirectory(folder);
        using var bitmap = new Bitmap(1600, 900);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Color.Black);
            for (var x = 0; x < bitmap.Width; x += 80)
            {
                g.FillRectangle(Brushes.White, x, 0, 40, bitmap.Height);
            }
        }

        bitmap.Save(Path.Combine(folder, "preview.png"), ImageFormat.Png);
        File.WriteAllText(
            Path.Combine(folder, "project.json"),
            JsonSerializer.Serialize(new { title = "Listras", type = "scene", file = "scene.json", preview = "preview.png" }));
        return folder;
    }

    private static void AddCover(AppSession app, string name)
    {
        using var bitmap = new Bitmap(600, 900);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.Clear(Art);
        }

        var file = Path.Combine(app.DataDir, name + ".png");
        bitmap.Save(file, ImageFormat.Png);
        app.Library.SetCover(AppKeys.For(AppSource.Manual, name), file);
    }
}
