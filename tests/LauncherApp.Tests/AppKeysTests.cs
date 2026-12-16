using LauncherApp.Core.Models;

namespace LauncherApp.Tests;

public class AppKeysTests
{
    [Fact]
    public void Key_combines_source_and_normalized_id()
    {
        var entry = new AppEntry { Source = AppSource.Steam, SourceId = " 570 ", Name = "Dota 2" };

        Assert.Equal("steam:570", entry.Key);
    }

    [Fact]
    public void Key_is_case_insensitive()
    {
        Assert.Equal(AppKeys.For(AppSource.Epic, "Fortnite"), AppKeys.For(AppSource.Epic, "FORTNITE"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Key_rejects_empty_id(string id)
    {
        Assert.ThrowsAny<ArgumentException>(() => AppKeys.For(AppSource.Registry, id));
    }

    [Theory]
    [InlineData(AppSource.Steam, AppKind.Game)]
    [InlineData(AppSource.Epic, AppKind.Game)]
    [InlineData(AppSource.Gog, AppKind.Game)]
    [InlineData(AppSource.Registry, AppKind.App)]
    [InlineData(AppSource.MicrosoftStore, AppKind.App)]
    [InlineData(AppSource.Adobe, AppKind.App)]
    public void Default_kind_follows_source(AppSource source, AppKind expected)
    {
        Assert.Equal(expected, source.DefaultKind());
    }
}
