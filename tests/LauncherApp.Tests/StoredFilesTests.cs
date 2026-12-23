using LauncherApp.Core.Models;
using LauncherApp.Data;

namespace LauncherApp.Tests;

public class StoredFilesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static string Put(TempDir temp, string folder, string name, int size = 100, int ageHours = 48)
    {
        var file = Path.Combine(temp.Create(folder), name);
        File.WriteAllBytes(file, new byte[size]);
        File.SetLastWriteTimeUtc(file, Now.UtcDateTime.AddHours(-ageHours));
        return file;
    }

    private static LibraryRepository Library(TempDir temp)
    {
        var repo = new LibraryRepository(Path.Combine(temp.Path, "library.db"));
        repo.Initialize();
        repo.ApplyScan([new AppEntry { Source = AppSource.Steam, SourceId = "1", Name = "A" }], Now);
        return repo;
    }

    [Fact]
    public void Only_images_nothing_uses_are_unused()
    {
        using var temp = new TempDir();
        var repo = Library(temp);
        var (icon, cover, web, custom) = (Put(temp, "icons", "a.png"), Put(temp, "covers", "a.jpg"), Put(temp, "webart", "a.png"), Put(temp, "icons", "meu.png"));
        repo.SetIconPath("steam:1", icon);
        repo.SetCover("steam:1", cover);
        repo.SetWebIcon("steam:1", web);
        repo.SetCustomIcon("steam:99", custom); // desinstalado, mas a escolha do usuário volta com ele
        string[] old = [Put(temp, "icons", "velho.png"), Put(temp, "covers", "velha.jpg"), Put(temp, "webart", "velho.png")];
        Put(temp, "media", "fundo.png");

        var unused = StorageCleanup.FindUnused(temp.Path, repo.GetImagePaths(), Now);

        Assert.Equal(old.Order(), unused.Files.Order());
        Assert.Equal(300, unused.Bytes);
    }

    [Fact]
    public void Image_that_just_arrived_may_still_be_on_its_way_to_the_library()
    {
        using var temp = new TempDir();
        Put(temp, "covers", "nova.jpg", ageHours: 0);

        Assert.Empty(StorageCleanup.FindUnused(temp.Path, [], Now).Files);
    }

    [Fact]
    public void Used_images_are_recognized_with_another_case()
    {
        using var temp = new TempDir();
        var file = Put(temp, "covers", "a.jpg");

        Assert.Empty(StorageCleanup.FindUnused(temp.Path, [file.ToUpperInvariant()], Now).Files);
    }

    [Fact]
    public void Image_that_came_into_use_meanwhile_is_not_deleted()
    {
        using var temp = new TempDir();
        var repo = Library(temp);
        var file = Put(temp, "covers", "a.jpg");
        var unused = StorageCleanup.FindUnused(temp.Path, repo.GetImagePaths(), Now);
        repo.SetCover("steam:1", file); // enquanto a pergunta estava na tela

        Assert.Equal(0, StorageCleanup.Delete(repo, unused));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Old_update_installers_are_unused_too()
    {
        using var temp = new TempDir();
        var old = Put(temp, "tmp", "LauncherAPP-1.4.0-setup.exe");
        Put(temp, "tmp", "LauncherAPP-1.5.0-setup.exe", ageHours: 0); // pode estar baixando
        Put(temp, "tmp", "outro-setup.exe");
        Put(temp, "tmp", "LauncherAPP-notas-setup.exe");

        Assert.Equal([old], StorageCleanup.FindOldInstallers(Path.Combine(temp.Path, "tmp"), Now).Files);
    }

    [Fact]
    public void Deleting_forgets_the_searches_that_pointed_to_the_files()
    {
        using var temp = new TempDir();
        var repo = Library(temp);
        var file = Put(temp, "webart", "velho.png");
        repo.SaveWebArt(new WebArtRecord("a", "icon", file, "x", null, Now));
        repo.SaveWebArt(new WebArtRecord("b", "icon", null, null, null, Now));

        var freed = StorageCleanup.Delete(repo, new UnusedFiles([file], 100));

        Assert.Equal(100, freed);
        Assert.False(File.Exists(file));
        Assert.Null(repo.GetWebArt("a", "icon"));
        Assert.NotNull(repo.GetWebArt("b", "icon"));
    }
}
