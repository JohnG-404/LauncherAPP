using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.Tests;

public class UnseenPolicyTests
{
    [Theory]
    [InlineData(@"D:\SteamLibrary\steamapps\common\X", @"D:\")]
    [InlineData(@"e:/Jogos/X", @"E:\")]
    [InlineData(@"\\nas\jogos\X", @"\\nas\jogos\")]
    [InlineData(@"\\nas", null)]
    [InlineData(@"\\?\C:\X", null)]
    [InlineData("relativo\\x", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Finds_the_root(string? path, string? expected) => Assert.Equal(expected, UnseenPolicy.RootOf(path));

    [Fact]
    public void Keeps_failed_sources_and_offline_drives()
    {
        var reports = new[]
        {
            new SourceScanReport(AppSource.Steam, 0, TimeSpan.Zero, "falhou"),
            new SourceScanReport(AppSource.Epic, 3, TimeSpan.Zero, null),
        };
        var asked = new List<string>();
        var keep = UnseenPolicy.Create(reports, root =>
        {
            asked.Add(root);
            return root == @"C:\";
        });

        Assert.True(keep(AppSource.Steam, @"C:\Steam\A"));
        Assert.True(keep(AppSource.Epic, @"D:\Epic\B"));
        Assert.True(keep(AppSource.Epic, @"d:\Epic\C"));
        Assert.False(keep(AppSource.Epic, @"C:\Epic\D"));
        Assert.False(keep(AppSource.Registry, null));

        // Cada disco é conferido uma vez só.
        Assert.Equal([@"D:\", @"C:\"], asked);
    }
}
