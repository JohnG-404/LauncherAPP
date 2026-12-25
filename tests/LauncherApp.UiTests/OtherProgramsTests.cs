using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Core.Themes;
using Microsoft.Win32;

namespace LauncherApp.UiTests;

/// <summary>O que o app mostra e que outros programas, ou o próprio Windows, mudam por fora.</summary>
public class OtherProgramsTests
{
    [UiFact]
    public void Shows_the_fps_measured_by_otimizador()
    {
        using var app = new AppSession { Layout = nameof(LibraryLayout.Painel) };
        app.Seed(AppKind.Game, "Alfa");
        var folder = Directory.CreateDirectory(Path.Combine(app.DataDir, "Otimizador")).FullName;
        Save(142.3, 98.1, day: 20);
        app.Start();
        app.Until(() => app.Find("FpsText").Name == "142 (1% low 98)", "o FPS da última partida");
        AppSession.Shot("fps-painel");

        Save(75.6, 51, day: 21); // com o app na frente, sem voltar para a janela
        app.Until(() => app.Find("FpsText").Name == "76 (1% low 51)", "o FPS da partida nova");
        app.CloseApp();
        Assert.Equal(AppSession.NoCrash, app.CrashLog());

        // Como o Otimizador grava: um arquivo novo no lugar do antigo.
        void Save(double fps, double low, int day)
        {
            var file = Path.Combine(folder, "partidas.json");
            File.WriteAllText(file + ".tmp", FormattableString.Invariant(
                $$"""[ { "jogoId": "manual.1", "jogoNome": "Alfa", "inicio": "2026-12-{{day}}T20:00:00-03:00", "fpsMedio": {{fps}}, "umPorCentoBaixo": {{low}} } ]"""));
            File.Move(file + ".tmp", file, overwrite: true);
        }
    }

    [UiFact]
    public void Plays_with_otimizador_and_offers_to_play_normally_when_it_refuses()
    {
        using var app = new AppSession();
        using var otimizador = new FakeOtimizador(app);
        var alfa = Fakes.AddProgram(app, "Alfa", AppKind.Game);
        Fakes.AddProgram(app, "Beta", AppKind.Game);
        otimizador.Know(on: true, alfa);
        otimizador.Answer("recebido", "aberto");
        var closed = Environment.IsPrivilegedProcess; // sem administrador, abri-lo mostraria o aviso do Windows
        if (!closed)
        {
            otimizador.Open();
        }

        app.Start();
        app.Until(() => app.Find("PlayOtimizador").HelpText.Contains("permissão de administrador") == closed, "o botão dizer se o Windows vai pedir permissão");
        AppSession.Shot("otimizador-vitrine");
        app.Find("PlayOtimizador").AsButton().Invoke();
        app.Until(() => LastPlayed("Alfa") is not null, "a Alfa contar como aberta");
        Assert.Equal(closed ? "[--atender-launcher]" : "[]", Assert.Single(otimizador.Calls));
        Assert.EndsWith($"\"id\":\"{OtimizadorGames.ManualId(alfa)}\"}}", Assert.Single(otimizador.Requests));
        app.Until(() => !app.Find("PlayOtimizador").HelpText.Contains("permissão de administrador"), "o botão ver o Otimizador aberto");

        var before = LastPlayed("Alfa");
        otimizador.Answer("recusado jogo-desconhecido");
        app.Find("PlayOtimizador").AsButton().Invoke();
        app.FindByName("O Otimizador não tem mais Alfa na lista dele.");
        AppSession.Shot("otimizador-recusado");
        Assert.Equal(before, LastPlayed("Alfa"));
        app.FindByName("Jogar normalmente").AsButton().Invoke();
        app.Until(() => LastPlayed("Alfa") > before, "a Alfa abrir sem ele");

        otimizador.Know(on: false); // desligado com o app aberto
        app.Until(() => app.Main.FindFirstDescendant("PlayOtimizador") is null, "o botão sumir");
        app.CloseApp();
        Assert.Equal(AppSession.NoCrash, app.CrashLog());

        DateTimeOffset? LastPlayed(string name) => app.Library.GetAll().Single(i => i.DisplayName == name).LastPlayed;
    }

    [UiFact]
    public void Start_with_windows_shows_what_windows_will_do()
    {
        const string name = "LauncherAPP";
        using var run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        using var approved = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run");
        var (oldRun, oldApproved) = (run.GetValue(name), approved.GetValue(name));
        try
        {
            run.SetValue(name, "\"C:\\Teste\\LauncherAPP.exe\" --tray");
            approved.DeleteValue(name, throwOnMissingValue: false);
            using var app = new AppSession();
            app.Seed("Alfa");
            app.Start();
            Go(app, "SettingsNav");
            app.Until(() => IsOn(app), "ligado");

            // Desligado no Gerenciador de Tarefas com o app aberto.
            approved.SetValue(name, new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 });
            Go(app, "LibraryNav");
            Go(app, "SettingsNav");
            app.Until(() => !IsOn(app), "desligado, como no Windows");
            Assert.NotNull(run.GetValue(name)); // só mostrar não muda nada

            app.Find("StartWithWindows").Patterns.Toggle.Pattern.Toggle();
            app.Until(() => approved.GetValue(name) is null && IsOn(app), "ligado de novo");
            app.Find("StartWithWindows").Patterns.Toggle.Pattern.Toggle();
            app.Until(() => run.GetValue(name) is null && !IsOn(app), "desligado pelo app");
            app.CloseApp();
            Assert.Equal(AppSession.NoCrash, app.CrashLog());
        }
        finally
        {
            Restore(run, oldRun);
            Restore(approved, oldApproved);
        }

        static void Restore(RegistryKey key, object? value)
        {
            if (value is null)
            {
                key.DeleteValue(name, throwOnMissingValue: false);
            }
            else
            {
                key.SetValue(name, value);
            }
        }
    }

    private static void Go(AppSession app, string nav) => app.Find(nav).Patterns.SelectionItem.Pattern.Select();

    private static bool IsOn(AppSession app) => app.Find("StartWithWindows").Patterns.Toggle.Pattern.ToggleState.Value == ToggleState.On;
}
