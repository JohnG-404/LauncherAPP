using System.Text.Json;

namespace LauncherApp.Detection.Covers;

/// <summary>
/// De onde vem a capa vertical (600x900) de um jogo: o cache da própria Steam no disco,
/// o CDN público da Steam pelo AppID ou, se o usuário der uma chave, o SteamGridDB pelo nome.
/// </summary>
public static class CoverSources
{
    public const string SteamGridDbApi = "https://www.steamgriddb.com/api/v2/";

    /// <summary>Capa já baixada pela Steam (formato antigo "{id}_library_600x900.jpg" e o novo, em pasta por jogo).</summary>
    public static string? FindSteamCached(string steamPath, string appId)
    {
        var cache = Path.Combine(steamPath, "appcache", "librarycache");
        if (!Directory.Exists(cache))
        {
            return null;
        }

        foreach (var name in new[] { $"{appId}_library_600x900_2x.jpg", $"{appId}_library_600x900.jpg" })
        {
            var flat = Path.Combine(cache, name);
            if (File.Exists(flat))
            {
                return flat;
            }
        }

        var folder = Path.Combine(cache, appId);
        if (!Directory.Exists(folder))
        {
            return null;
        }

        try
        {
            return Directory.EnumerateFiles(folder, "library_600x900*.jpg", SearchOption.AllDirectories)
                .OrderByDescending(f => f.Contains("_2x", StringComparison.OrdinalIgnoreCase))
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Endereços públicos da capa no CDN da Steam, do melhor para o mais simples.</summary>
    public static IReadOnlyList<string> SteamCdn(string appId) =>
    [
        $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900_2x.jpg",
        $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900.jpg",
        $"https://steamcdn-a.akamaihd.net/steam/apps/{appId}/library_600x900.jpg",
    ];

    public static string SteamGridSearch(string name) => SteamGridDbApi + "search/autocomplete/" + Uri.EscapeDataString(name);

    public static string SteamGridGrids(long gameId) => SteamGridDbApi + $"grids/game/{gameId}?dimensions=600x900&types=static&nsfw=false&humor=false";

    /// <summary>Id do primeiro jogo da busca do SteamGridDB.</summary>
    public static long? ParseSteamGridSearch(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.GetArrayLength() > 0
                && data[0].TryGetProperty("id", out var id) && id.TryGetInt64(out var value)
                ? value : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Endereço da capa mais votada (a API já devolve ordenado).</summary>
    public static string? ParseSteamGridGrids(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var grid in data.EnumerateArray())
            {
                if (grid.TryGetProperty("url", out var url) && url.GetString() is { } u
                    && Uri.TryCreate(u, UriKind.Absolute, out var parsed) && parsed.Scheme == Uri.UriSchemeHttps)
                {
                    return u;
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
