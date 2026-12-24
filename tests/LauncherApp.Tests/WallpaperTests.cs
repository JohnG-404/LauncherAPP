using LauncherApp.Detection.Wallpapers;

namespace LauncherApp.Tests;

public sealed class WallpaperTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "we-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Project(string parent, string id, string json)
    {
        var dir = Path.Combine(parent, id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "project.json"), json);
        return dir;
    }

    [Fact]
    public void Parses_video_project_and_resolves_files_inside_the_folder()
    {
        var folder = Path.Combine(_root, "123");
        var p = WallpaperLibrary.Parse("""{ "title": "Chuva", "type": "Video", "file": "rain.mp4", "preview": "preview.gif" }""", folder, isOwn: false);

        Assert.NotNull(p);
        Assert.Equal("123", p.Id);
        Assert.Equal(WallpaperType.Video, p.Type);
        Assert.Equal(Path.Combine(Path.GetFullPath(folder), "rain.mp4"), p.MainFile);
        Assert.True(p.Animates);
    }

    [Fact]
    public void Scene_does_not_animate_and_escaping_paths_are_dropped()
    {
        var p = WallpaperLibrary.Parse("""{ "type": "scene", "file": "scene.json", "preview": "../../secret.png" }""", Path.Combine(_root, "9"), isOwn: true);

        Assert.NotNull(p);
        Assert.Equal("9", p.Title);
        Assert.False(p.Animates);
        Assert.Null(p.PreviewFile);
    }

    [Fact]
    public void Broken_json_is_ignored() => Assert.Null(WallpaperLibrary.Parse("{ nope", _root, false));

    [Fact]
    public void Scans_workshop_and_own_projects()
    {
        var library = Path.Combine(_root, "lib");
        var workshop = Path.Combine(library, "steamapps", "workshop", "content", WallpaperLibrary.AppId);
        Project(workshop, "111", """{ "title": "B", "type": "web", "file": "index.html" }""");
        Project(workshop, "222", """{ "title": "A", "type": "video", "file": "a.mp4" }""");
        Directory.CreateDirectory(Path.Combine(workshop, "333")); // sem project.json

        var install = Path.Combine(library, "steamapps", "common", "wallpaper_engine");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "wallpaper64.exe"), "");
        Project(Path.Combine(install, "projects", "myprojects"), "meu", """{ "title": "Meu", "type": "scene" }""");

        Assert.Equal(install, WallpaperLibrary.FindInstall([Path.Combine(_root, "nada"), library]));
        var all = WallpaperLibrary.Scan([library], install);

        Assert.Equal(["A", "B", "Meu"], all.Select(p => p.Title));
        Assert.True(all.Single(p => p.Title == "Meu").IsOwn);
    }

    [Theory]
    [InlineData("C:\\lib\\431960\\123\\project.json\r\n", "C:\\lib\\431960\\123\\project.json")]
    [InlineData("\"D:/we/projects/my projects/x/scene.json\"", "D:/we/projects/my projects/x/scene.json")]
    [InlineData("\u001b[?25l\u001b[2J\u001b[m\u001b[H\u001b]0;C:\\Windows\\system32\\cmd.exe\u0007\u001b[?25hE:/Steam/431960/9/Céu à noite.mp4   \r\n\u001b[K", "E:/Steam/431960/9/Céu à noite.mp4")]
    [InlineData("\u001b[?25l\u001b]0;C:\\Windows\\system32\\cmd.exe\u0007", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Reads_the_current_wallpaper_from_the_console(string? output, string? expected) =>
        Assert.Equal(expected, WallpaperLibrary.ParseCurrentWallpaper(output));
}
