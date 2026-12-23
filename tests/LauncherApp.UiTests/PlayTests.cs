using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using LauncherApp.Core.Actions;
using LauncherApp.Core.Models;

namespace LauncherApp.UiTests;

public class PlayTests
{
    /// <summary>Do atalho global ao programa aberto, só pelo teclado.</summary>
    [UiFact]
    public void Hotkey_focuses_the_search_and_enter_opens_the_best_match()
    {
        using var app = new AppSession { Settings = { ["Hotkey"] = "Ctrl+Alt+K" } };
        app.Library.Initialize();
        foreach (var name in new[] { "Alfa Beta", "Beta", "Gama" })
        {
            app.Library.AddManual(
                new AppEntry { Source = AppSource.Manual, SourceId = name, Name = name, ExePath = Path.Combine(Environment.SystemDirectory, "whoami.exe") },
                null,
                DateTimeOffset.Now);
        }

        app.Start();
        app.Find("SettingsNav").Patterns.SelectionItem.Pattern.Select();
        app.Main.Patterns.Window.Pattern.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Minimized);
        Thread.Sleep(500);

        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.ALT, VirtualKeyShort.KEY_K);
        app.Until(() => app.Find("SearchBox").Properties.HasKeyboardFocus.Value, "o cursor ir para a busca");
        Keyboard.Type("bet");
        Keyboard.Type(VirtualKeyShort.ENTER);

        app.Until(() => app.Library.GetAll().Single(i => i.DisplayName == "Beta").LastPlayed is not null, "a Beta abrir");
        Assert.Null(app.Library.GetAll().Single(i => i.DisplayName == "Alfa Beta").LastPlayed);
    }

    /// <summary>Um atalho da área de trabalho, ou um item da barra de tarefas, com o app aberto e com ele fechado.</summary>
    [UiFact]
    public void A_shortcut_opens_its_item_without_showing_the_window()
    {
        using var app = new AppSession();
        app.Library.Initialize();
        foreach (var name in new[] { "Alfa", "Beta" })
        {
            app.Library.AddManual(
                new AppEntry { Source = AppSource.Manual, SourceId = name, Name = name, ExePath = Path.Combine(Environment.SystemDirectory, "whoami.exe") }, null, DateTimeOffset.Now);
        }

        app.Start();
        app.FindByName("Alfa");
        app.RunSecondCopy(Shortcut(app, "Beta"));
        app.Until(() => WasOpened(app, "Beta"), "o app aberto abrir a Beta");
        Assert.False(WasOpened(app, "Alfa"));
        app.CloseApp();

        app.StartInBackground(Shortcut(app, "Alfa"));
        app.Until(() => WasOpened(app, "Alfa"), "o app fechado abrir a Alfa");
        Assert.False(app.HasWindow());
        Assert.Equal(AppSession.NoCrash, app.CrashLog());
    }

    private static string Shortcut(AppSession app, string name) => OpenRequests.ArgumentFor(app.Library.GetAll().Single(i => i.DisplayName == name).Entry.Key);

    private static bool WasOpened(AppSession app, string name) => app.Library.GetAll().Single(i => i.DisplayName == name).LastPlayed is not null;

    /// <summary>Um programa de verdade aberto por fora, de dentro da pasta do jogo, conta e aparece no histórico.</summary>
    [UiFact]
    public void A_game_opened_outside_is_counted_and_shows_in_the_history()
    {
        using var app = new AppSession();
        var folder = Directory.CreateDirectory(Path.Combine(app.DataDir, "Jogos", "Alfa")).FullName;
        var exe = Path.Combine(folder, "Alfa.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe);
        app.Library.Initialize();
        app.Library.AddManual(
            new AppEntry { Source = AppSource.Manual, SourceId = "Alfa", Name = "Alfa", Kind = AppKind.Game, ExePath = exe, InstallPath = folder }, null, DateTimeOffset.Now);
        app.Start();
        app.FindByName("Alfa");

        using var game = Process.Start(new ProcessStartInfo(exe, "-n 45 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
        app.Until(() => app.Library.GetOpenSessions().Count == 1, "a partida começar a contar");
        game.WaitForExit();
        app.Until(() => app.Library.GetPlayHistory().Count == 1, "a partida ir para o histórico");
        Assert.InRange(app.Library.GetPlayHistory()[0].Duration.TotalSeconds, 30, 75);

        app.Find("HistoryButton").AsButton().Invoke();
        app.FindInDialogs("DialogTitle");
        AppSession.Shot("historico");
    }
}
