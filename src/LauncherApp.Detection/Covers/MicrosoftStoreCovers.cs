using System.Text.Json;
using LauncherApp.Detection.Art;

namespace LauncherApp.Detection.Covers;

/// <summary>
/// Capas verticais ("Poster", 2:3) do catálogo público da Microsoft Store, sem chave. Além dos jogos instalados por
/// ela, tem os da Riot, Fortnite e outros que não estão na Steam. Sem rede aqui, para dar para testar.
/// </summary>
public static class MicrosoftStoreCovers
{
    private const string Api = "https://displaycatalog.mp.microsoft.com/v7.0/";
    private const string Market = "market=US&languages=en-US";

    public static string Search(string name) =>
        Api + "productFamilies/autosuggest?" + Market + "&productFamilyNames=Games&query=" + Uri.EscapeDataString(name);

    public static string ById(string productId) =>
        Api + "products?" + Market + "&fieldsTemplate=details&bigIds=" + Uri.EscapeDataString(productId);

    public static string ByPackage(string packageFamily) =>
        Api + "products/lookup?" + Market + "&fieldsTemplate=details&alternateId=PackageFamilyName&value=" + Uri.EscapeDataString(packageFamily);

    /// <summary>"Microsoft.4297127D64EC6_8wekyb3d8bbwe!Minecraft" vira o nome da família, sem o app.</summary>
    public static string? PackageFamily(string appUserModelId) =>
        appUserModelId.IndexOf('!') is > 0 and var cut ? appUserModelId[..cut] : null;

    /// <summary>Código do jogo com o mesmo nome; moedas, pacotes e jogos parecidos ficam de fora.</summary>
    public static string? ParseSearch(string json, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            foreach (var product in Array(doc.RootElement, "Results").SelectMany(f => Array(f, "Products")))
            {
                if (Text(product, "Type") == "Game" && Text(product, "Title") is { } title
                    && ArtNames.TitleMatches(ArtNames.Clean(title), name) && Text(product, "ProductId") is { } id)
                {
                    return id;
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Endereço da capa em JPG, já no tamanho que o app usa.</summary>
    public static string? ParsePoster(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var poster = Array(doc.RootElement, "Products")
                .SelectMany(p => Array(p, "LocalizedProperties"))
                .SelectMany(l => Array(l, "Images"))
                .Where(i => Text(i, "ImagePurpose") == "Poster")
                .Select(i => Text(i, "Uri"))
                .FirstOrDefault(u => !string.IsNullOrEmpty(u));
            if (poster is null)
            {
                return null;
            }

            // O catálogo devolve "//store-images...", sem o https.
            var url = poster.StartsWith("//", StringComparison.Ordinal) ? "https:" + poster : poster;
            return Uri.TryCreate(url, UriKind.Absolute, out var parsed) && parsed.Scheme == Uri.UriSchemeHttps
                ? url + "?w=800&h=1200&q=90&format=jpg"
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static IEnumerable<JsonElement> Array(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var list) && list.ValueKind == JsonValueKind.Array
            ? list.EnumerateArray()
            : [];

    private static string? Text(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
