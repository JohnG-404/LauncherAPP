using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Core.Sources;

namespace LauncherApp.Tests;

public class MergerTests
{
    private static AppEntry E(AppSource source, string id, string name, string? dir = null, string? exe = null) =>
        new() { Source = source, SourceId = id, Name = name, InstallPath = dir, ExePath = exe };

    [Fact]
    public void Store_entry_wins_over_registry_for_the_same_folder()
    {
        var merged = LibraryMerger.Merge(
        [
            E(AppSource.Registry, "1207658924_is1", "The Witcher 3 - GOTY", dir: @"D:\GOG\Witcher 3\"),
            E(AppSource.Gog, "1207658924", "The Witcher 3", dir: @"d:\gog\witcher 3"),
        ]);

        Assert.Equal(AppSource.Gog, Assert.Single(merged).Source);
    }

    [Fact]
    public void Start_menu_shortcut_inside_known_folder_is_dropped()
    {
        var merged = LibraryMerger.Merge(
        [
            E(AppSource.StartMenu, @"c:\program files\blender\blender.exe", "Blender", exe: @"C:\Program Files\Blender\blender.exe"),
            E(AppSource.Registry, "Blender", "Blender 5.0", dir: @"C:\Program Files\Blender"),
        ]);

        Assert.Equal(AppSource.Registry, Assert.Single(merged).Source);
    }

    [Fact]
    public void Broad_folders_do_not_swallow_other_programs()
    {
        var merged = LibraryMerger.Merge(
        [
            E(AppSource.Registry, "bad", "Programa mal cadastrado", dir: @"C:\Program Files"),
            E(AppSource.Registry, "good", "Outro programa", dir: @"C:\Program Files\Outro"),
        ]);

        Assert.Equal(2, merged.Count);
    }

    [Fact]
    public void Same_name_twice_in_registry_is_listed_once()
    {
        var merged = LibraryMerger.Merge(
        [
            E(AppSource.Registry, "64", "7-Zip 24.09 (x64)"),
            E(AppSource.Registry, "user", "7-Zip 24.09 (x64)"),
        ]);

        Assert.Single(merged);
    }

    [Fact]
    public async Task Scan_service_keeps_going_when_one_source_fails()
    {
        var service = new ScanService([new FakeSource(AppSource.Steam, E(AppSource.Steam, "1", "Jogo")), new BrokenSource()]);

        var result = await service.ScanAsync();

        Assert.Single(result.Entries);
        Assert.Contains(result.Sources, r => r.Source == AppSource.Epic && r.Error == "quebrou");
    }

    private sealed class FakeSource(AppSource source, params AppEntry[] entries) : IAppSource
    {
        public AppSource Source => source;

        public bool IsAvailable() => true;

        public Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AppEntry>>(entries);
    }

    private sealed class BrokenSource : IAppSource
    {
        public AppSource Source => AppSource.Epic;

        public bool IsAvailable() => true;

        public Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default) => throw new IOException("quebrou");
    }
}
