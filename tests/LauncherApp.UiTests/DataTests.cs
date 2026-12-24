using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using LauncherApp.Core.Models;
using LauncherApp.Data;

namespace LauncherApp.UiTests;

/// <summary>Coleções, pastas extras, tempo de jogo, chave, backup e limpeza, com o app de verdade.</summary>
public class DataTests
{
    [UiFact]
    public void Collection_is_a_shelf_until_the_option_is_turned_off()
    {
        using var app = new AppSession();
        app.Seed("Alfa", "Beta");
        var key = app.Library.GetAll().Single(i => i.DisplayName == "Beta").Entry.Key;
        app.Library.AddToCollection(app.Library.CreateCollection("Para zerar"), key);
        app.Library.CreateCollection("Vazia");
        app.Start();

        app.FindByName("Para zerar");
        app.Until(() => Covers(app, "Beta") == 2, "a Beta aparecer na coleção e em Aplicativos");
        Assert.False(Shows(app, "Vazia"));

        OpenSettings(app);
        app.Find("CollectionShelves").AsCheckBox().IsChecked = false;
        Open(app, "LibraryNav");
        app.Until(() => Covers(app, "Beta") == 1 && !Shows(app, "Para zerar"), "a estante da coleção sair");
    }

    [UiFact]
    public void Portable_game_in_an_extra_folder_enters_the_library()
    {
        using var app = new AppSession(AppSource.Folder);
        var games = Path.Combine(app.DataDir, "jogos");
        var exe = Path.Combine(games, "Meu Portatil", "meuportatil.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        File.Copy(Path.Combine(Environment.SystemDirectory, "whoami.exe"), exe);
        app.Seed("Alfa");
        app.Settings["GameFolders"] = new[] { games };
        app.Start();

        app.FindByName("Meu Portatil");
        var item = app.Library.GetAll().Single(i => i.DisplayName == "Meu Portatil");
        Assert.Equal((AppSource.Folder, AppKind.Game, exe), (item.Entry.Source, item.Kind, item.Entry.ExePath));

        OpenSettings(app);
        app.FindByName("Tirar da lista: " + games).AsButton().Invoke();
        app.Until(() => app.Library.GetAll().All(i => i.DisplayName != "Meu Portatil"), "o jogo sair da biblioteca");
        Assert.True(File.Exists(exe));
    }

    [UiFact]
    public void Play_time_left_open_by_a_closed_app_is_added_when_it_opens()
    {
        using var app = new AppSession();
        app.Seed("Alfa");
        var key = app.Library.GetAll().Single().Entry.Key;
        var start = DateTimeOffset.Now.AddHours(-3);
        app.Library.StartSession(key, start);
        app.Library.TouchSessions([key], start.AddMinutes(50));

        app.Start();

        app.Until(() => app.Library.GetAll().Single().PlayTime == TimeSpan.FromMinutes(50), "o tempo ser somado");
        Assert.Empty(app.Library.GetOpenSessions());
    }

    [UiFact]
    public void Key_in_plain_text_is_protected_on_the_first_start()
    {
        using var app = new AppSession();
        app.Seed("Alfa");
        app.Settings["SteamGridDbKey"] = "chave-aberta-123";
        app.Start();
        app.FindByName("Alfa");

        foreach (var name in new[] { "settings.json", "settings.json.bak" })
        {
            var text = File.ReadAllText(Path.Combine(app.DataDir, name));
            Assert.DoesNotContain("chave-aberta-123", text);
            Assert.Contains("dpapi:", text);
        }
    }

    [UiFact]
    public void Restored_backup_takes_the_place_of_the_library_on_the_next_start()
    {
        using var other = new AppSession();
        other.Seed("Do backup");
        var zip = Path.Combine(other.DataDir, "backup.zip");
        new LibraryBackup(other.DataDir).Create(zip, "1.5.0", DateTimeOffset.Now);

        using var app = new AppSession();
        app.Seed("Antigo");
        app.Start();
        app.FindByName("Antigo");
        app.CloseApp();
        new LibraryBackup(app.DataDir).Stage(zip);
        app.Start();

        app.FindByName("Do backup");
        app.FindByName("Backup restaurado.");
        Assert.False(Shows(app, "Antigo"));
        Assert.False(Directory.Exists(Path.Combine(app.DataDir, "restore")));
    }

    [UiFact]
    public void Damaged_library_is_restored_from_the_automatic_backup()
    {
        using var app = new AppSession();
        app.Seed("Alfa", "Beta");
        app.Library.SetFavorite(app.Library.GetAll()[0].Entry.Key, true);
        app.Start();
        app.FindByName("Alfa");
        var backups = Path.Combine(app.DataDir, "backups");
        app.Until(() => Directory.GetFiles(backups, "automatico-*.zip").Length == 1, "o backup automático");
        app.CloseApp();

        var file = Path.Combine(app.DataDir, "library.db");
        File.Delete(file + "-wal");
        File.Delete(file + "-shm");
        File.WriteAllBytes(file, new byte[8192]);
        app.Start();
        AppSession.Shot("biblioteca-danificada");
        app.FindInDialogs("DialogConfirm").AsButton().Invoke();
        app.WaitForMainWindow();

        app.FindByName("Beta");
        Assert.True(app.Library.GetAll().Single(i => i.DisplayName == "Alfa").Favorite);
        Assert.Single(Directory.GetFiles(app.DataDir, "library-danificada-*.db"));
    }

    [UiFact]
    public void Damaged_library_without_a_backup_starts_over()
    {
        using var app = new AppSession();
        File.WriteAllBytes(Path.Combine(app.DataDir, "library.db"), new byte[8192]);
        app.Start();

        app.Until(() => app.Find("NoticeClose").IsEnabled, "o aviso");
        Assert.Single(Directory.GetFiles(app.DataDir, "library-danificada-*.db"));

        // O aviso sai junto com a janela, e as tabelas são criadas logo depois, em segundo plano.
        app.Until(() => app.Library.GetAll().Count == 0, "a biblioteca nova, vazia");
    }

    [UiFact]
    public void Cleanup_asks_and_deletes_only_unused_images()
    {
        using var app = new AppSession();
        app.Seed("Alfa");
        var covers = Directory.CreateDirectory(Path.Combine(app.DataDir, "covers")).FullName;
        var (used, unused) = (Path.Combine(covers, "usada.png"), Path.Combine(covers, "velha.png"));
        foreach (var file in new[] { used, unused })
        {
            File.WriteAllBytes(file, new byte[2048]);
            File.SetLastWriteTime(file, DateTime.Now.AddDays(-2));
        }

        app.Library.SetCover(app.Library.GetAll().Single().Entry.Key, used);
        app.Start();
        app.FindByName("Alfa");

        OpenSettings(app);
        app.Find("CleanButton").AsButton().Invoke();
        app.FindInDialogs("DialogConfirm").AsButton().Invoke();

        app.Until(() => !File.Exists(unused), "a imagem sem uso ser apagada");
        Assert.True(File.Exists(used));
    }

    /// <summary>Quantas capas com este nome estão na estante.</summary>
    private static int Covers(AppSession app, string name) => app.Main.FindAllDescendants(c => c.ByName(name).And(c.ByControlType(ControlType.Button))).Length;

    private static bool Shows(AppSession app, string name) => app.Main.FindFirstDescendant(c => c.ByName(name)) is not null;

    private static void OpenSettings(AppSession app) => Open(app, "SettingsNav");

    private static void Open(AppSession app, string nav) => app.Find(nav).AsRadioButton().IsChecked = true;
}
