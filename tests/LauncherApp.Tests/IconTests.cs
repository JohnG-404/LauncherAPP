using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Detection.Icons;
using LauncherApp.Detection.Registry;

namespace LauncherApp.Tests;

public class IconTests
{
    [Fact]
    public void Store_logo_prefers_largest_unplated_variant()
    {
        string[] files =
        [
            "Square44x44Logo.scale-200.png",
            "Square44x44Logo.targetsize-48.png",
            "Square44x44Logo.targetsize-256.png",
            "Square44x44Logo.targetsize-256_altform-unplated.png",
            "Square44x44Logo.targetsize-256_altform-lightunplated.png",
            "Square150x150Logo.scale-400.png",
        ];

        Assert.Equal("Square44x44Logo.targetsize-256_altform-unplated.png", StoreLogoPicker.Pick(files, "Square44x44Logo.png"));
    }

    [Fact]
    public void Store_logo_falls_back_to_scale_variants()
    {
        Assert.Equal("AppList.scale-400.png", StoreLogoPicker.Pick(["AppList.scale-100.png", "AppList.scale-400.png", "AppListBig.png"], "AppList.png"));
        Assert.Null(StoreLogoPicker.Pick(["Other.png"], "AppList.png"));
    }

    [Fact]
    public void Exe_guess_matches_program_name_and_skips_uninstallers()
    {
        var pick = ExeGuesser.Pick([@"C:\Blender\blender-launcher.exe", @"C:\Blender\blender.exe", @"C:\Blender\uninstall.exe"], "Blender");
        Assert.Equal((@"C:\Blender\blender.exe", true), pick);
    }

    [Fact]
    public void Exe_guess_uses_single_candidate_without_claiming_a_match()
    {
        Assert.Equal((@"C:\X\run.exe", false), ExeGuesser.Pick([@"C:\X\run.exe", @"C:\X\unins000.exe"], "Some Tool"));
        Assert.Null(ExeGuesser.Pick([@"C:\X\a.exe", @"C:\X\b.exe"], "Some Tool"));
    }

    [Fact]
    public void Trim_crops_transparent_border_and_centers_in_square()
    {
        // 6x6 transparente com um bloco opaco 2x1 em (1,1)
        var bgra = new byte[6 * 6 * 4];
        foreach (var x in new[] { 1, 2 })
        {
            var i = ((1 * 6) + x) * 4;
            bgra[i] = 10;
            bgra[i + 3] = 255;
        }

        var framed = IconFraming.TrimAndSquare(new IconPixels(6, 6, bgra));

        Assert.NotNull(framed);
        Assert.Equal(2, framed.Value.Width);
        Assert.Equal(2, framed.Value.Height);
        // a linha opaca fica no topo do quadrado 2x2 (centralização vertical arredonda para baixo)
        Assert.Equal(255, framed.Value.Bgra[3]);
        Assert.Equal(255, framed.Value.Bgra[7]);
        Assert.Null(IconFraming.TrimAndSquare(new IconPixels(2, 2, new byte[16])));
    }

    [Fact]
    public void Bitmap_without_alpha_becomes_opaque_and_premultiplied_is_restored()
    {
        var opaque = IconFraming.FromPremultiplied(1, 1, [1, 2, 3, 0]);
        Assert.Equal(255, opaque.Bgra[3]);

        var half = IconFraming.FromPremultiplied(2, 1, [50, 50, 50, 128, 0, 0, 0, 0]);
        Assert.Equal(99, half.Bgra[0]);
    }

    [Theory]
    [InlineData("aTube Catcher 26.1.2", "atubecatcher")]
    [InlineData("WinRAR 7.20 (64-bit)", "winrar")]
    [InlineData("Git LFS version 3.7.1", "gitlfs")]
    [InlineData("Unity 6000.3.10f1", "unity")]
    [InlineData("7-Zip 24.08 (x64)", "7zip")]
    public void Base_name_drops_version_and_architecture(string name, string expected) =>
        Assert.Equal(expected, LibraryMerger.BaseName(name));

    [Fact]
    public void Shortcut_without_version_merges_into_versioned_program_and_lends_its_icon()
    {
        var merged = LibraryMerger.Merge(
        [
            new AppEntry { Source = AppSource.StartMenu, SourceId = "atube", Name = "aTube Catcher", ExePath = @"C:\Users\x\AppData\aTube\yct.exe", IconSource = @"C:\Users\x\AppData\aTube\yct.exe" },
            new AppEntry { Source = AppSource.Registry, SourceId = "{ATUBE}", Name = "aTube Catcher 26.1.2" },
        ]);

        var kept = Assert.Single(merged);
        Assert.Equal(AppSource.Registry, kept.Source);
        Assert.Equal(@"C:\Users\x\AppData\aTube\yct.exe", kept.IconSource);
        Assert.Equal(@"C:\Users\x\AppData\aTube\yct.exe", kept.ExePath);
    }

    [Fact]
    public void Two_installed_versions_stay_separate()
    {
        var merged = LibraryMerger.Merge(
        [
            new AppEntry { Source = AppSource.Registry, SourceId = "u1", Name = "Unity 6000.3.10f1" },
            new AppEntry { Source = AppSource.Registry, SourceId = "u2", Name = "Unity 6000.5.7f1" },
        ]);

        Assert.Equal(2, merged.Count);
    }
}
