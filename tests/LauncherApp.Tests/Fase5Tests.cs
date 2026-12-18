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
        Assert.EndsWith("LauncherAPP-1.3.0-setup.exe", info.SetupUrl);
        Assert.EndsWith("LauncherAPP-1.3.0-setup.exe.sha256", info.HashUrl);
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
