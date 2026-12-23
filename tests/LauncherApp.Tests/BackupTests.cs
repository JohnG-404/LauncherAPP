using System.IO.Compression;
using System.Text.Json;
using LauncherApp.Core.Models;
using LauncherApp.Data;

namespace LauncherApp.Tests;

public class BackupTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static LibraryRepository Library(string dir)
    {
        var repo = new LibraryRepository(Path.Combine(dir, "library.db"));
        repo.Initialize();
        return repo;
    }

    private static string Write(string dir, string relative, string text)
    {
        var file = Path.Combine([dir, .. relative.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    private static void WriteSettings(string dir, object settings) => Write(dir, "settings.json", JsonSerializer.Serialize(settings));

    private static JsonElement Settings(string dir) => JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "settings.json"))).RootElement;

    /// <summary>Uma biblioteca com de tudo um pouco e o backup dela.</summary>
    private static string MakeBackup(TempDir temp)
    {
        var old = temp.Create("antigo");
        var repo = Library(old);
        repo.ApplyScan([new AppEntry { Source = AppSource.Steam, SourceId = "1", Name = "Jogo", Kind = AppKind.Game }], Now);
        repo.SetFavorite("steam:1", true);
        repo.RecordPlay("steam:1", Now, TimeSpan.FromHours(2));
        repo.SetCover("steam:1", Write(old, "covers/a.jpg", "capa"));
        repo.AddToCollection(repo.CreateCollection("Zerados"), "steam:1");
        repo.StartSession("steam:1", Now);
        Write(old, "covers/sem-uso.jpg", "x");
        Write(old, "crash.log", "erro");
        WriteSettings(old, new { Language = "en", SteamGridDbKey = "dpapi:DOOUTRO", Appearance = new { BackgroundImage = Write(old, "media/fundo.png", "fundo"), HeroImage = @"C:\fora\x.png" } });

        var zip = Path.Combine(temp.Path, "backup.zip");
        new LibraryBackup(old).Create(zip, "1.5.0", Now);
        return zip;
    }

    [Fact]
    public void Backup_restores_everything_in_another_place()
    {
        using var temp = new TempDir();
        var zip = MakeBackup(temp);
        var dir = temp.Create("novo");
        Library(dir).ApplyScan([new AppEntry { Source = AppSource.Epic, SourceId = "z", Name = "Outro" }], Now);
        WriteSettings(dir, new { Language = "pt-BR", SteamGridDbKey = "dpapi:MINHA" });

        new LibraryBackup(dir).Stage(zip);
        Assert.Equal("Outro", Library(dir).GetAll().Single().DisplayName); // só troca na próxima abertura
        Assert.True(LibraryBackup.ApplyPending(dir));

        var repo = Library(dir);
        var item = repo.GetAll().Single();
        Assert.Equal(("Jogo", true, TimeSpan.FromHours(2)), (item.DisplayName, item.Favorite, item.PlayTime));
        Assert.Equal(Path.Combine(dir, "covers", "a.jpg"), item.CoverPath);
        Assert.Equal("capa", File.ReadAllText(item.CoverPath!));
        Assert.Equal(["steam:1"], repo.GetCollections().Single().AppKeys);
        Assert.Empty(repo.GetOpenSessions());
        Assert.True(File.ReadAllBytes(Path.Combine(dir, "library.db"))[18] == 2, "o banco restaurado deve usar WAL, como os outros");

        var settings = Settings(dir);
        Assert.Equal("en", settings.GetProperty("Language").GetString());
        Assert.Equal("dpapi:MINHA", settings.GetProperty("SteamGridDbKey").GetString()); // a deste computador
        var appearance = settings.GetProperty("Appearance");
        Assert.Equal("fundo", File.ReadAllText(appearance.GetProperty("BackgroundImage").GetString()!));
        Assert.StartsWith(dir, appearance.GetProperty("BackgroundImage").GetString());
        Assert.Equal(@"C:\fora\x.png", appearance.GetProperty("HeroImage").GetString());

        Assert.False(LibraryBackup.ApplyPending(dir)); // uma vez só
    }

    [Fact]
    public void Backup_has_no_key_and_only_what_is_used()
    {
        using var temp = new TempDir();
        using var zip = ZipFile.OpenRead(MakeBackup(temp));

        Assert.Equal(
            ["backup.json", "files/covers/a.jpg", "files/media/fundo.png", "library.db", "settings.json"],
            zip.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal));
        using var reader = new StreamReader(zip.GetEntry("settings.json")!.Open());
        Assert.DoesNotContain("DOOUTRO", reader.ReadToEnd());
    }

    [Fact]
    public void Tells_what_is_in_the_backup()
    {
        using var temp = new TempDir();

        Assert.Equal(new BackupInfo(Now, "1.5.0", Items: 1), LibraryBackup.Read(MakeBackup(temp)));
    }

    [Fact]
    public void File_that_is_not_a_backup_is_refused_and_nothing_changes()
    {
        using var temp = new TempDir();
        var dir = temp.Create("novo");
        var text = Write(temp.Path, "foto.zip", "não é zip");
        var other = Path.Combine(temp.Path, "outro.zip");
        using (var zip = ZipFile.Open(other, ZipArchiveMode.Create))
        {
            zip.CreateEntry("qualquer.txt");
        }

        foreach (var file in new[] { text, other })
        {
            Assert.Equal(BackupProblem.NotABackup, Assert.Throws<BackupException>(() => LibraryBackup.Read(file)).Problem);
            Assert.Throws<BackupException>(() => new LibraryBackup(dir).Stage(file));
        }

        Assert.False(LibraryBackup.ApplyPending(dir));
    }

    [Fact]
    public void Backup_of_a_newer_version_is_refused()
    {
        using var temp = new TempDir();
        var zip = MakeBackup(temp);
        Edit(zip, "backup.json", s => s.Replace("\"Format\":1", "\"Format\":2"));

        Assert.Equal(BackupProblem.Newer, Assert.Throws<BackupException>(() => LibraryBackup.Read(zip)).Problem);
    }

    [Fact]
    public void Backup_cannot_write_outside_the_image_folders()
    {
        using var temp = new TempDir();
        var zip = MakeBackup(temp);
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Update))
        {
            foreach (var name in new[] { "files/../../fora.txt", "files/crash.log", "files/covers/sub/x.jpg" })
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write("x");
            }
        }

        var dir = temp.Create("novo");
        new LibraryBackup(dir).Stage(zip);
        LibraryBackup.ApplyPending(dir);

        Assert.False(File.Exists(Path.Combine(temp.Path, "fora.txt")));
        Assert.False(File.Exists(Path.Combine(dir, "crash.log")));
        Assert.False(Directory.Exists(Path.Combine(dir, "covers", "sub")));
        Assert.True(File.Exists(Path.Combine(dir, "covers", "a.jpg")));
    }

    [Fact]
    public void Interrupted_preparation_is_not_applied()
    {
        using var temp = new TempDir();
        temp.Create("restore.partial");
        Write(temp.Path, "restore.partial/library.db", "metade");

        Assert.False(LibraryBackup.ApplyPending(temp.Path));
        Assert.False(File.Exists(Path.Combine(temp.Path, "library.db")));
    }

    private static void Edit(string zip, string name, Func<string, string> change)
    {
        using var archive = ZipFile.Open(zip, ZipArchiveMode.Update);
        var entry = archive.GetEntry(name)!;
        string text;
        using (var reader = new StreamReader(entry.Open()))
        {
            text = change(reader.ReadToEnd());
        }

        entry.Delete();
        using var writer = new StreamWriter(archive.CreateEntry(name).Open());
        writer.Write(text);
    }
}
