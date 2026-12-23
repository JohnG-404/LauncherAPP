using System.Reflection;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using LauncherApp.Core.Models;

namespace LauncherApp.UiTests;

public class MainFlowTests
{
    [UiFact]
    public void First_run_scans_and_opens_the_library()
    {
        using var app = new AppSession(AppSource.Registry, AppSource.StartMenu);
        app.Start();

        var done = app.Find("FirstRunDone");
        app.Until(() => done.IsEnabled, "o botão da primeira execução ficar pronto");
        done.AsButton().Invoke();

        app.Until(() => app.Find("HeroTitle").Name.Length > 0, "a vitrine mostrar um item");
        app.Until(() => app.Main.FindFirstDescendant("FirstRunDone") is null, "a tela de boas-vindas sair");
    }

    [UiFact]
    public void Search_ignores_accents_and_keeps_the_chosen_item()
    {
        using var app = new AppSession();
        app.Seed("Aplicação de Teste", "Bloco", "Zebra");
        app.Start();
        app.FindByName("Zebra").AsButton().Invoke();
        app.Until(() => Hero(app) == "Zebra", "a Zebra ir para a vitrine");

        var search = app.Find("SearchBox").AsTextBox();
        search.Text = "aplicacao";
        app.Until(() => Hero(app) == "Aplicação de Teste", "a busca sem acento achar o item");

        search.Text = "";
        app.Until(() => Hero(app) == "Zebra", "a escolha voltar para a vitrine");
    }

    [UiFact]
    public void Adding_a_shortcut_keeps_its_arguments_and_folder()
    {
        using var app = new AppSession();
        app.Seed("Bloco");
        var exe = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        var link = Path.Combine(app.DataDir, "Atalho de teste.lnk");
        CreateShortcut(link, exe, "/A teste", app.DataDir);
        app.Start();

        app.Find("AddManualButton").AsButton().Invoke();
        app.FindInDialogs("ManualPick").AsButton().Invoke();

        // Seletor de arquivos do Windows: 1148 é o campo do nome e 1 é o botão Abrir.
        var fileName = app.FindInDialogs("1148");
        var edit = fileName.ControlType == ControlType.Edit ? fileName : fileName.FindFirstDescendant(c => c.ByControlType(ControlType.Edit));
        Assert.NotNull(edit);
        edit.AsTextBox().Text = link;
        app.FindInDialogs("1").AsButton().Invoke();

        var arguments = app.FindInDialogs("ManualArguments").AsTextBox();
        app.Until(() => arguments.Text == "/A teste", "os argumentos do atalho aparecerem");
        app.FindInDialogs("DialogConfirm").AsButton().Invoke();

        app.FindByName("Atalho de teste");
        var item = app.Library.GetAll().Single(i => i.DisplayName == "Atalho de teste");
        Assert.Equal(exe, item.Entry.ExePath, ignoreCase: true);
        Assert.Equal("/A teste", item.LaunchArgs);
        Assert.Equal(app.DataDir, item.Entry.WorkingDirectory, ignoreCase: true);
    }

    [UiFact]
    public void Window_and_view_come_back_as_they_were()
    {
        using var app = new AppSession();
        app.Seed("Bloco");
        app.Start();
        app.Find("ShowListButton").AsButton().Invoke();
        app.Find("List");
        app.Main.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);
        app.Until(() => State(app) == WindowVisualState.Maximized, "a janela maximizar");
        app.CloseApp();

        app.Start();
        app.Find("List");
        app.Until(() => State(app) == WindowVisualState.Maximized, "a janela abrir maximizada");
    }

    private static string Hero(AppSession app) => app.Main.FindFirstDescendant("HeroTitle")?.Name ?? "";

    private static WindowVisualState State(AppSession app) => app.Main.Patterns.Window.Pattern.WindowVisualState.Value;

    private static void CreateShortcut(string path, string target, string arguments, string folder)
    {
        var shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var shortcut = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [path])!;
        void Set(string property, string value) => shortcut.GetType().InvokeMember(property, BindingFlags.SetProperty, null, shortcut, [value]);
        Set("TargetPath", target);
        Set("Arguments", arguments);
        Set("WorkingDirectory", folder);
        shortcut.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
    }
}
