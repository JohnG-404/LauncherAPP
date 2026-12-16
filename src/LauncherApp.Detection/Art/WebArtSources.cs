using System.Text.Json;
using System.Text.RegularExpressions;

namespace LauncherApp.Detection.Art;

/// <summary>Imagem principal de uma página da Wikipedia e o item do Wikidata ligado a ela.</summary>
public sealed record WikiPage(string Title, string? WikidataId, string? ImageUrl, int ImageWidth, int ImageHeight);

/// <summary>Arquivos do Wikimedia Commons de um item do Wikidata: ícone (P2910), logo (P154) e site oficial (P856).</summary>
public sealed record WikidataArt(string? IconFile, string? LogoFile, string? Website);

/// <summary>Um ícone declarado no HTML de um site, com o lado em pixels (0 quando não diz).</summary>
public sealed record SiteIcon(Uri Url, int Size);

/// <summary>
/// Endereços e leitura das respostas das fontes de arte sem chave: Wikipedia, Wikidata, Wikimedia Commons,
/// a busca da loja Steam e o HTML do site oficial. Sem rede aqui, para dar para testar.
/// </summary>
public static partial class WebArtSources
{
    private const string Wikipedia = "https://en.wikipedia.org/w/api.php?format=json&formatversion=2&action=query";

    /// <summary>Busca na Wikipedia; a dica ("software", "video game") ajuda a cair na página certa.</summary>
    public static string WikipediaSearch(string name, string hint) =>
        Wikipedia + "&list=search&srlimit=5&srsearch=" + Uri.EscapeDataString(name + " " + hint);

    public static string WikipediaPage(string title) =>
        Wikipedia + "&redirects=1&prop=pageimages|pageprops&piprop=original&ppprop=wikibase_item|disambiguation&titles=" + Uri.EscapeDataString(title);

    public static string WikidataEntity(string id) => $"https://www.wikidata.org/wiki/Special:EntityData/{Uri.EscapeDataString(id)}.json";

    /// <summary>O Commons devolve SVG já convertido em PNG na largura pedida.</summary>
    public static string CommonsFile(string fileName, int width) =>
        "https://commons.wikimedia.org/wiki/Special:FilePath/" + Uri.EscapeDataString(fileName.Replace(' ', '_')) + $"?width={width}";

    public static string SteamStoreSearch(string name) =>
        "https://store.steampowered.com/api/storesearch/?cc=US&l=english&term=" + Uri.EscapeDataString(name);

    public static string SteamAppDetails(string appId) =>
        $"https://store.steampowered.com/api/appdetails?filters=basic&appids={Uri.EscapeDataString(appId)}";

    public static string SteamGridIcons(long gameId) =>
        CoversApi + $"icons/game/{gameId}?types=static&mimes=image/png&nsfw=false&humor=false";

    public static string SteamGridLogos(long gameId) =>
        CoversApi + $"logos/game/{gameId}?types=static&mimes=image/png&nsfw=false&humor=false";

    private const string CoversApi = Covers.CoverSources.SteamGridDbApi;

    public static IReadOnlyList<string> ParseWikipediaSearch(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("query", out var query) || !query.TryGetProperty("search", out var search)
                || search.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return search.EnumerateArray()
                .Select(r => r.TryGetProperty("title", out var t) ? t.GetString() : null)
                .OfType<string>()
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <returns>null se a página não existe ou é de desambiguação.</returns>
    public static WikiPage? ParseWikipediaPage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("query", out var query) || !query.TryGetProperty("pages", out var pages)
                || pages.ValueKind != JsonValueKind.Array || pages.GetArrayLength() == 0)
            {
                return null;
            }

            var page = pages[0];
            if (page.TryGetProperty("missing", out _) || page.TryGetProperty("invalid", out _))
            {
                return null;
            }

            string? wikidata = null;
            if (page.TryGetProperty("pageprops", out var props))
            {
                if (props.TryGetProperty("disambiguation", out _))
                {
                    return null;
                }

                wikidata = props.TryGetProperty("wikibase_item", out var item) ? item.GetString() : null;
            }

            string? image = null;
            int width = 0, height = 0;
            if (page.TryGetProperty("original", out var original) && original.TryGetProperty("source", out var source))
            {
                image = source.GetString();
                width = original.TryGetProperty("width", out var w) && w.TryGetInt32(out var wv) ? wv : 0;
                height = original.TryGetProperty("height", out var h) && h.TryGetInt32(out var hv) ? hv : 0;
            }

            var title = page.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
            return new WikiPage(title, wikidata, IsHttps(image) ? image : null, width, height);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static WikidataArt? ParseWikidata(string json, string id)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("entities", out var entities))
            {
                return null;
            }

            // A Wikidata segue redirecionamentos: a entidade pode vir com outro id.
            JsonElement entity = default;
            var found = entities.TryGetProperty(id, out entity);
            if (!found)
            {
                foreach (var e in entities.EnumerateObject())
                {
                    entity = e.Value;
                    found = true;
                    break;
                }
            }

            if (!found || !entity.TryGetProperty("claims", out var claims))
            {
                return null;
            }

            var website = Claim(claims, "P856");
            return new WikidataArt(Claim(claims, "P2910"), Claim(claims, "P154"), IsHttps(website) || website?.StartsWith("http://", StringComparison.OrdinalIgnoreCase) == true ? website : null);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Valor texto da declaração preferida (ou da primeira normal), ignorando as obsoletas.</summary>
    private static string? Claim(JsonElement claims, string property)
    {
        if (!claims.TryGetProperty(property, out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        string? normal = null;
        foreach (var claim in list.EnumerateArray())
        {
            var rank = claim.TryGetProperty("rank", out var r) ? r.GetString() : "normal";
            if (rank == "deprecated" || !claim.TryGetProperty("mainsnak", out var snak)
                || !snak.TryGetProperty("datavalue", out var dv) || !dv.TryGetProperty("value", out var value)
                || value.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var text = value.GetString();
            if (rank == "preferred")
            {
                return text;
            }

            normal ??= text;
        }

        return normal;
    }

    /// <summary>AppID do resultado da busca da loja Steam cujo nome é o mesmo do jogo.</summary>
    public static string? ParseSteamStoreSearch(string json, string name)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var item in items.EnumerateArray())
            {
                if (item.TryGetProperty("name", out var n) && n.GetString() is { } title && ArtNames.TitleMatches(title, name)
                    && item.TryGetProperty("id", out var id))
                {
                    return id.ValueKind == JsonValueKind.Number ? id.GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture) : id.GetString();
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Imagem de cabeçalho (460x215) do jogo na loja Steam. Funciona também para jogos novos, cujo endereço tem um código.</summary>
    public static string? ParseSteamHeader(string json, string appId)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty(appId, out var app)
                && app.TryGetProperty("success", out var ok) && ok.ValueKind == JsonValueKind.True
                && app.TryGetProperty("data", out var data) && data.TryGetProperty("header_image", out var header)
                && header.GetString() is { } url && IsHttps(url)
                ? url : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Ícones declarados no HTML (apple-touch-icon, icon com sizes), do maior para o menor.
    /// apple-touch-icon sem tamanho conta como 180 px. SVG fica de fora (o Windows não abre).
    /// </summary>
    public static IReadOnlyList<SiteIcon> ParseSiteIcons(string html, Uri page)
    {
        var icons = new List<SiteIcon>();
        foreach (Match link in LinkTag().Matches(html))
        {
            var tag = link.Value;
            var rel = Attribute(tag, "rel")?.ToLowerInvariant() ?? "";
            var href = Attribute(tag, "href");
            if (href is null || !(rel.Contains("icon", StringComparison.Ordinal)) || rel.Contains("mask", StringComparison.Ordinal))
            {
                continue;
            }

            if (href.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) || Attribute(tag, "type")?.Contains("svg", StringComparison.OrdinalIgnoreCase) == true)
            {
                continue;
            }

            if (!Uri.TryCreate(page, System.Net.WebUtility.HtmlDecode(href), out var url) || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
            {
                continue;
            }

            var size = 0;
            if (Attribute(tag, "sizes") is { } sizes)
            {
                foreach (Match m in SizeValue().Matches(sizes))
                {
                    size = Math.Max(size, int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            else if (rel.Contains("apple-touch-icon", StringComparison.Ordinal))
            {
                size = 180;
            }

            icons.Add(new SiteIcon(url, size));
        }

        return icons.OrderByDescending(i => i.Size).DistinctBy(i => i.Url).ToList();
    }

    private static string? Attribute(string tag, string name)
    {
        var m = Regex.Match(tag, @"\b" + name + @"\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s>]+))", RegexOptions.IgnoreCase);
        return m.Success ? (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value) : null;
    }

    private static bool IsHttps(string? url) =>
        url is not null && Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps;

    [GeneratedRegex(@"<link\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex LinkTag();

    [GeneratedRegex(@"(\d{2,4})x\d{2,4}", RegexOptions.IgnoreCase)]
    private static partial Regex SizeValue();
}
