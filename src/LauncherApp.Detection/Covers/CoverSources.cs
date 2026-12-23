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
            // Versões novas da Steam guardam a capa como library_capsule; algumas em subpastas com um código.
            return Directory.EnumerateFiles(folder, "*.jpg", SearchOption.AllDirectories)
                .Where(f => Path.GetFileName(f).StartsWith("library_600x900", StringComparison.OrdinalIgnoreCase)
                    || Path.GetFileName(f).StartsWith("library_capsule", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.Contains("_2x", StringComparison.OrdinalIgnoreCase))
                .FirstOrDefault();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A arte larga do topo da página do jogo na Steam, já baixada por ela; não tem o nome do jogo escrito.</summary>
    public static string? FindSteamCachedHero(string steamPath, string appId)
    {
        var cache = Path.Combine(steamPath, "appcache", "librarycache");
        var flat = Path.Combine(cache, $"{appId}_library_hero.jpg");
        if (File.Exists(flat))
        {
            return flat;
        }

        var folder = Path.Combine(cache, appId);
        try
        {
            return Directory.Exists(folder)
                ? Directory.EnumerateFiles(folder, "library_hero.jpg", SearchOption.AllDirectories).FirstOrDefault()
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Arte horizontal que a Steam já baixou (hero ou header) e o logo do jogo, para montar uma capa
    /// quando não existe a vertical.
    /// </summary>
    public static (string? Art, string? Logo) FindSteamCachedArt(string steamPath, string appId)
    {
        var cache = Path.Combine(steamPath, "appcache", "librarycache");
        if (!Directory.Exists(cache))
        {
            return (null, null);
        }

        var files = new List<string>();
        try
        {
            files.AddRange(Directory.EnumerateFiles(cache, appId + "_*"));
            var folder = Path.Combine(cache, appId);
            if (Directory.Exists(folder))
            {
                files.AddRange(Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, null);
        }

        string? Find(params string[] names) => names
            .Select(n => files.FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Replace(appId + "_", "", StringComparison.Ordinal)
                .Equals(n, StringComparison.OrdinalIgnoreCase)))
            .FirstOrDefault(f => f is not null);

        // O hero não tem o nome do jogo: só serve junto com o logo. Sem logo, o header (que tem o nome) é melhor.
        var logo = Find("logo");
        var art = logo is not null
            ? Find("library_hero", "header", "library_header", "capsule_616x353", "capsule_467x181")
            : Find("header", "library_header", "capsule_616x353", "capsule_467x181");
        return (art, art is null ? null : logo);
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
