using LauncherApp.Core.Actions;
using LauncherApp.Core.Models;
using LauncherApp.Core.Text;
using LauncherApp.Core.Updates;

namespace LauncherApp.Tests;

public class Fase5Tests
{
    [Theory]
    [InlineData("Ctrl+Alt+L", "Ctrl+Alt+L")]
    [InlineData(" ctrl + shift + f1 ", "Ctrl+Shift+F1")]
    [InlineData("Win+Space", "Win+Space")]
    [InlineData("Shift+L", null)]
    [InlineData("L", null)]
    [InlineData("Ctrl+A+B", null)]
    [InlineData("", null)]
    public void Parses_hotkeys(string text, string? expected) =>
        Assert.Equal(expected, HotkeyText.Parse(text)?.ToString());

    private const string Release = """
        {"tag_name":"v1.3.0","html_url":"https://github.com/JohnG-404/LauncherAPP/releases/tag/v1.3.0","draft":false,"prerelease":false,
         "assets":[{"name":"notes.txt","browser_download_url":"https://github.com/x/notes.txt"},
                   {"name":"LauncherAPP-1.3.0-setup.exe","browser_download_url":"https://github.com/JohnG-404/LauncherAPP/releases/download/v1.3.0/LauncherAPP-1.3.0-setup.exe"},
                   {"name":"LauncherAPP-1.3.0-setup.exe.sha256","browser_download_url":"https://github.com/JohnG-404/LauncherAPP/releases/download/v1.3.0/LauncherAPP-1.3.0-setup.exe.sha256"}]}
        """;

    [Fact]
    public void Newer_release_is_offered()
    {
        var info = UpdateCheck.Parse(Release, new Version(1, 2, 0));
        Assert.NotNull(info);
        Assert.Equal(new Version(1, 3, 0), info!.Version);
        Assert.EndsWith("LauncherAPP-1.3.0-setup.exe", info.Full.Url);
        Assert.EndsWith("LauncherAPP-1.3.0-setup.exe.sha256", info.Full.HashUrl);
        Assert.Null(info.Small);
    }

    /// <summary>A atualização pequena só serve para quem tem o mesmo .NET que ela espera.</summary>
    [Theory]
    [InlineData("0a1b2c3d4e5f6071", true)]
    [InlineData("0a1b2c3d4e5f6071\r\n", true)]
    [InlineData("ffffffffffffffff", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Small_update_needs_the_same_runtime(string? installed, bool expected)
    {
        const string Url = "https://github.com/JohnG-404/LauncherAPP/releases/download/v1.3.0/LauncherAPP-1.3.0-update-0a1b2c3d4e5f6071.exe";
        var small = $$"""{"name":"LauncherAPP-1.3.0-update-0a1b2c3d4e5f6071.exe","browser_download_url":"{{Url}}"},""";
        var hash = small.Replace(".exe\"", ".exe.sha256\"");

        var info = UpdateCheck.Parse(Release.Replace("\"assets\":[", "\"assets\":[" + small + hash), new Version(1, 2, 0), installed);
        Assert.Equal(expected ? new UpdatePackage(Url, Url + ".sha256") : null, info!.Small);
        Assert.EndsWith("LauncherAPP-1.3.0-setup.exe", info.Full.Url);

        // Sem o SHA-256 dela, vale só o instalador completo.
        Assert.Null(UpdateCheck.Parse(Release.Replace("\"assets\":[", "\"assets\":[" + small), new Version(1, 2, 0), installed)!.Small);
    }

    [Fact]
    public void Release_without_hash_is_not_offered()
    {
        Assert.Null(UpdateCheck.Parse(Release.Replace("-setup.exe.sha256\"", "-setup.txt\""), new Version(1, 2, 0)));
    }

    [Theory]
    [InlineData("ABCDEF0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789  LauncherAPP-1.3.4-setup.exe", "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789")]
    [InlineData("abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789\r\n", "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789")]
    [InlineData("abc123  setup.exe", null)]
    [InlineData("zzzzzz0123456789abcdef0123456789abcdef0123456789abcdef0123456789", null)]
    [InlineData("", null)]
    public void Parses_published_hash(string text, string? expected) => Assert.Equal(expected, UpdateCheck.ParseHash(text));

    [Theory]
    [InlineData("https://github.com/JohnG-404/LauncherAPP/releases/download/v1.3.0/LauncherAPP-1.3.0-setup.exe", true)]
    [InlineData("https://github.com/outra-conta/LauncherAPP/releases/download/v1.3.0/LauncherAPP-1.3.0-setup.exe", false)]
    [InlineData("https://github.com/JohnG-404/OutroRepo/releases/download/v1.3.0/LauncherAPP-1.3.0-setup.exe", false)]
    [InlineData("https://github.com/JohnG-404/LauncherAPP/releases/download/../../../../outra-conta/x/a-setup.exe", false)]
    [InlineData("https://github.com/JohnG-404/LauncherAPP/raw/main/a-setup.exe", false)]
    [InlineData("https://github.com.evil.example/JohnG-404/LauncherAPP/releases/download/v1.3.0/a-setup.exe", false)]
    [InlineData("https://github.com@evil.example/JohnG-404/LauncherAPP/releases/download/v1.3.0/a-setup.exe", false)]
    [InlineData("http://github.com/JohnG-404/LauncherAPP/releases/download/v1.3.0/a-setup.exe", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_release_files_of_this_repository_are_trusted(string? url, bool expected) =>
        Assert.Equal(expected, UpdateCheck.IsReleaseAsset(url));

    [Fact]
    public void Release_with_files_from_another_repository_is_not_offered()
    {
        Assert.Null(UpdateCheck.Parse(Release.Replace("JohnG-404/LauncherAPP/releases/download", "outra-conta/LauncherAPP/releases/download"), new Version(1, 2, 0)));
    }

    [Fact]
    public void Hash_of_another_installer_is_not_used()
    {
        Assert.Null(UpdateCheck.Parse(Release.Replace("\"LauncherAPP-1.3.0-setup.exe.sha256\"", "\"LauncherAPP-1.2.0-setup.exe.sha256\""), new Version(1, 2, 0)));
    }

    [Fact]
    public async Task Changed_installer_does_not_match_the_published_hash()
    {
        // SHA-256 de "abc", do exemplo do padrão FIPS 180.
        const string published = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

        Assert.True(await UpdateCheck.MatchesHashAsync(new MemoryStream("abc"u8.ToArray()), published));
        Assert.False(await UpdateCheck.MatchesHashAsync(new MemoryStream("abd"u8.ToArray()), published));
        Assert.False(await UpdateCheck.MatchesHashAsync(new MemoryStream("ab"u8.ToArray()), published));
        Assert.False(await UpdateCheck.MatchesHashAsync(new MemoryStream(), published));
    }

    [Fact]
    public void Same_or_older_release_and_prerelease_are_ignored()
    {
        Assert.Null(UpdateCheck.Parse(Release, new Version(1, 3, 0, 0)));
        Assert.Null(UpdateCheck.Parse(Release, new Version(2, 0)));
        Assert.Null(UpdateCheck.Parse(Release.Replace("\"prerelease\":false", "\"prerelease\":true"), new Version(1, 0)));
        Assert.Null(UpdateCheck.Parse(Release.Replace("https://github.com/JohnG-404", "https://evil.example"), new Version(1, 0)));
        Assert.Null(UpdateCheck.Parse("oops", new Version(1, 0)));
    }

    [Fact]
    public void Run_as_admin_applies_to_files_not_links()
    {
        var exe = new AppEntry { Source = AppSource.Manual, SourceId = "x", Name = "X", ExePath = @"C:\X\x.exe" };
        var steam = new AppEntry { Source = AppSource.Steam, SourceId = "1", Name = "S", LaunchUri = "steam://rungameid/1" };

        Assert.True(LaunchPlan.Open(exe, elevate: true)!.Elevate);
        Assert.True(LaunchPlan.CanElevate(exe));
        Assert.False(LaunchPlan.Open(steam, elevate: true)!.Elevate);
        Assert.False(LaunchPlan.CanElevate(steam));
    }
}
