using LauncherApp.Detection.Covers;

namespace LauncherApp.Tests;

public class StoreCoverTests
{
    [Fact]
    public void Store_search_needs_same_name_and_a_game()
    {
        const string json = """
            {"Results":[{"ProductFamilyName":"Games","Products":[
              {"ProductId":"9NKV4GWZZ2SS","Type":"Consumable","Title":"Fortnite"},
              {"ProductId":"9NSSDJRBX2HD","Type":"Game","Title":"Fortnite Save the World"},
              {"ProductId":"BT5P2X999VH2","Type":"Game","Title":"Fortnite®"}]}],"TotalResultCount":3}
            """;
        Assert.Equal("BT5P2X999VH2", MicrosoftStoreCovers.ParseSearch(json, "Fortnite"));
        Assert.Null(MicrosoftStoreCovers.ParseSearch(json, "Riot Client"));
        Assert.Null(MicrosoftStoreCovers.ParseSearch("""{"Results":[],"TotalResultCount":0}""", "Fortnite"));
        Assert.Null(MicrosoftStoreCovers.ParseSearch("<html>", "Fortnite"));
    }

    [Fact]
    public void Store_poster_is_the_vertical_image()
    {
        const string json = """
            {"Products":[{"LocalizedProperties":[{"ProductTitle":"League of Legends","Images":[
              {"ImagePurpose":"BoxArt","Width":1080,"Height":1080,"Uri":"//store-images.s-microsoft.com/image/box"},
              {"ImagePurpose":"Poster","Width":720,"Height":1080,"Uri":"//store-images.s-microsoft.com/image/poster"}]}]}]}
            """;
        Assert.Equal("https://store-images.s-microsoft.com/image/poster?w=800&h=1200&q=90&format=jpg", MicrosoftStoreCovers.ParsePoster(json));
        Assert.Null(MicrosoftStoreCovers.ParsePoster("""{"Products":[]}"""));
        Assert.Null(MicrosoftStoreCovers.ParsePoster("""{"Products":[{"LocalizedProperties":[{"Images":[{"ImagePurpose":"Poster","Uri":"http://x/y"}]}]}]}"""));
    }

    [Fact]
    public void Package_family_comes_from_the_app_id()
    {
        Assert.Equal("Microsoft.4297127D64EC6_8wekyb3d8bbwe", MicrosoftStoreCovers.PackageFamily("Microsoft.4297127D64EC6_8wekyb3d8bbwe!Minecraft"));
        Assert.Null(MicrosoftStoreCovers.PackageFamily("sem-pacote"));
    }

    [Fact]
    public void Launchers_without_store_page_have_official_art()
    {
        Assert.StartsWith("https://", LauncherCovers.Find("Battle.net"));
        Assert.StartsWith("https://", LauncherCovers.Find("Riot Client"));
        Assert.Null(LauncherCovers.Find("League of Legends"));
    }
}
