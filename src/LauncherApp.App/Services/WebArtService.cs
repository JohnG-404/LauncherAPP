using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Data;
using LauncherApp.Detection.Art;
using LauncherApp.Detection.Covers;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.Services;

/// <summary>
/// Busca na internet o ícone de um app quando o local é ruim, e arte extra para capas de jogos.
/// Fontes: SteamGridDB (com chave, só jogos), Wikidata/Wikipedia (ícone ou logo pelo Wikimedia Commons),
/// o site oficial do app e, por último, o logo do fabricante. Saem do PC o nome do app, o do fabricante ou o AppID da Steam.
/// Cada busca fica guardada na tabela web_art: acerto é reaproveitado; erro só é tentado de novo depois de 30 dias.
/// </summary>
public sealed class WebArtService(LibraryRepository repository)
{
    public const string IconKind = "icon";
    private const long MaxImageBytes = 10 * 1024 * 1024;
    private const long MaxPageBytes = 1024 * 1024;
    private static readonly TimeSpan RetryAfter = TimeSpan.FromDays(30);
    private static readonly HttpClient Http = CreateClient();

    public static string ArtDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LauncherAPP", "webart");

    /// <summary>Caminho do ícone (PNG 256 px no padrão do card), ou null se nenhuma fonte tinha um bom.</summary>
    /// <param name="force">Ignora o que está guardado e procura de novo (menu "Buscar ícone na internet").</param>
    public async Task<string?> FindIconAsync(LibraryItem item, AppSettings settings, bool force, CancellationToken ct = default)
    {
        var name = ArtNames.Clean(item.DisplayName);
        if (ArtNames.Key(name).Length < 2)
        {
            return null;
        }

        var isGame = item.Kind == AppKind.Game;
        var found = await Cached(ArtNames.Key(name), force, () => SearchProductIconAsync(name, item.Entry.Publisher, isGame, settings, ct));
        if (found is not null)
        {
            return found;
        }

        // Sem ícone do produto: o logo do fabricante (ex.: os vários drivers da NVIDIA).
        if (ArtNames.Publisher(item.Entry.Publisher) is { } publisher && ArtNames.Key(publisher) is { Length: >= 2 } pubKey
            && !ArtNames.Key(name).Equals(pubKey, StringComparison.Ordinal))
        {
            return await Cached("publisher:" + pubKey, force, () => SearchWikiIconAsync(publisher, null, "company", ct));
        }

        return null;
    }

    /// <summary>
    /// Arte para a capa de um jogo que não tem a vertical: Steam (pelo nome), Wikipedia (imagem da página).
    /// Imagem vertical vira a capa; horizontal é montada numa capa 600x900.
    /// </summary>
    public async Task<string?> FindGameCoverAsync(LibraryItem item, string target, CancellationToken ct = default)
    {
        var entry = item.Entry;
        var name = ArtNames.Clean(item.DisplayName);

        // Jogo da Steam sem a capa no CDN (os novos têm um código no endereço): arte do disco ou o header da loja.
        if (entry.Source == AppSource.Steam)
        {
            if (await SteamComposedCoverAsync(entry.SourceId, target, ct) is { } steam)
            {
                return steam;
            }
        }
        else if (name.Length >= 2 && await GetStringAsync(WebArtSources.SteamStoreSearch(name), null, ct) is { } search
            && WebArtSources.ParseSteamStoreSearch(search, name) is { } appId)
        {
            foreach (var url in CoverSources.SteamCdn(appId))
            {
                if (await GetBytesAsync(url, MaxImageBytes, ct) is { } bytes && ArtImages.Measure(bytes) is var (w, h) && ArtImages.IsPortrait(w, h))
                {
                    return await SaveAsync(bytes, target, ct);
                }
            }

            if (await SteamComposedCoverAsync(appId, target, ct) is { } steam)
            {
                return steam;
            }
        }

        // Wikipedia: a imagem principal da página de um jogo costuma ser a capa.
        if (name.Length >= 2 && await FindWikiPageAsync(name, null, "video game", ct) is { ImageUrl: { } image } page
            && await GetBytesAsync(image, MaxImageBytes, ct) is { } art)
        {
            if (ArtImages.IsPortrait(page.ImageWidth, page.ImageHeight))
            {
                return await SaveAsync(art, target, ct);
            }

            if (ArtImages.ComposeCover(art, null, target))
            {
                return target;
            }
        }

        return null;
    }

    private async Task<string?> SteamComposedCoverAsync(string appId, string target, CancellationToken ct)
    {
        if (SteamLocator.FindSteamPath() is { } steamPath && CoverSources.FindSteamCachedArt(steamPath, appId) is { Art: { } artFile } local)
        {
            try
            {
                var art = await File.ReadAllBytesAsync(artFile, ct);
                var logo = local.Logo is null ? null : await File.ReadAllBytesAsync(local.Logo, ct);
                if (ArtImages.ComposeCover(art, logo, target))
                {
                    return target;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // segue para a loja
            }
        }

        if (await GetStringAsync(WebArtSources.SteamAppDetails(appId), null, ct) is { } details
            && WebArtSources.ParseSteamHeader(details, appId) is { } header
            && await GetBytesAsync(header, MaxImageBytes, ct) is { } headerBytes
            && ArtImages.ComposeCover(headerBytes, null, target))
        {
            return target;
        }

        return null;
    }

    /// <summary>Usa a busca guardada no banco ou faz uma nova e guarda o resultado (inclusive "nada encontrado").</summary>
    private async Task<string?> Cached(string query, bool force, Func<Task<(string? Path, string? Source, string? Url)>> search)
    {
        if (!force && await Task.Run(() => repository.GetWebArt(query, IconKind)) is { } cached)
        {
            if (cached.Path is { } path && File.Exists(path))
            {
                return path;
            }

            if (cached.Path is null && DateTimeOffset.Now - cached.FetchedAt < RetryAfter)
            {
                return null;
            }
        }

        var (found, source, url) = await search();
        await Task.Run(() => repository.SaveWebArt(new WebArtRecord(query, IconKind, found, source, url, DateTimeOffset.Now)));
        return found;
    }

    private async Task<(string? Path, string? Source, string? Url)> SearchProductIconAsync(string name, string? publisher, bool isGame, AppSettings settings, CancellationToken ct)
    {
        // SteamGridDB conhece bem jogos; para programas a busca por nome traz jogos errados.
        if (isGame && !string.IsNullOrWhiteSpace(settings.SteamGridDbKey))
        {
            var key = settings.SteamGridDbKey.Trim();
            if (await GetStringAsync(CoverSources.SteamGridSearch(name), key, ct) is { } search
                && CoverSources.ParseSteamGridSearch(search) is { } gameId
                && await GetStringAsync(WebArtSources.SteamGridIcons(gameId), key, ct) is { } icons
                && CoverSources.ParseSteamGridGrids(icons) is { } url
                && await DownloadIconAsync(url, "sgdb:" + name, ct) is { } file)
            {
                return (file, "steamgriddb", url);
            }
        }

        return await SearchWikiIconAsync(name, publisher, isGame ? "video game" : "software", ct);
    }

    /// <summary>Wikipedia acha o item do Wikidata; dele vêm o ícone, o logo e o site oficial.</summary>
    private async Task<(string? Path, string? Source, string? Url)> SearchWikiIconAsync(string name, string? publisher, string hint, CancellationToken ct)
    {
        if (await FindWikiPageAsync(name, publisher, hint, ct) is not { WikidataId: { } id }
            || await GetStringAsync(WebArtSources.WikidataEntity(id), null, ct) is not { } json
            || WebArtSources.ParseWikidata(json, id) is not { } art)
        {
            return (null, null, null);
        }

        foreach (var file in new[] { art.IconFile, art.LogoFile })
        {
            if (file is null || file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var url = WebArtSources.CommonsFile(file, 512);
            if (await DownloadIconAsync(url, "commons:" + file, ct) is { } path)
            {
                return (path, "wikimedia", url);
            }
        }

        if (art.Website is { } site && Uri.TryCreate(site, UriKind.Absolute, out var siteUri)
            && await FindSiteIconAsync(siteUri, ct) is { } siteIcon)
        {
            return siteIcon;
        }

        return (null, null, null);
    }

    /// <summary>Primeira página da busca cujo título é o próprio app (no máximo três tentativas).</summary>
    private static async Task<WikiPage?> FindWikiPageAsync(string name, string? publisher, string hint, CancellationToken ct)
    {
        if (await GetStringAsync(WebArtSources.WikipediaSearch(name, hint), null, ct) is not { } search)
        {
            return null;
        }

        foreach (var title in WebArtSources.ParseWikipediaSearch(search).Where(t => ArtNames.TitleMatches(t, name, publisher)).Take(3))
        {
            if (await GetStringAsync(WebArtSources.WikipediaPage(title), null, ct) is { } json
                && WebArtSources.ParseWikipediaPage(json) is { } page)
            {
                return page;
            }
        }

        return null;
    }

    /// <summary>Ícone grande do site oficial (apple-touch-icon, ícones com tamanho declarado).</summary>
    private static async Task<(string? Path, string? Source, string? Url)?> FindSiteIconAsync(Uri site, CancellationToken ct)
    {
        var candidates = new List<Uri>();
        if (await GetBytesAsync(site.ToString(), MaxPageBytes, ct, requireImage: false) is { } html)
        {
            candidates.AddRange(WebArtSources.ParseSiteIcons(Encoding.UTF8.GetString(html), site)
                .Where(i => i.Size is 0 or >= 128)
                .Select(i => i.Url));
        }

        candidates.Add(new Uri(site, "/apple-touch-icon.png"));
        foreach (var url in candidates.Distinct().Take(4))
        {
            if (await DownloadIconAsync(url.ToString(), "site:" + url, ct) is { } path)
            {
                return (path, "site", url.ToString());
            }
        }

        return null;
    }

    private static async Task<string?> DownloadIconAsync(string url, string id, CancellationToken ct)
    {
        if (await GetBytesAsync(url, MaxImageBytes, ct) is not { } bytes)
        {
            return null;
        }

        var target = Path.Combine(ArtDir, Hash(id) + ".png");
        return await Task.Run(() => ArtImages.SaveCardIcon(bytes, target), ct) ? target : null;
    }

    private static async Task<string?> SaveAsync(byte[] bytes, string target, CancellationToken ct)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await File.WriteAllBytesAsync(target, bytes, ct);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    internal static async Task<byte[]?> GetBytesAsync(string url, long maxBytes, CancellationToken ct, bool requireImage = true)
    {
        try
        {
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            var type = response.Content.Headers.ContentType?.MediaType ?? "";
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > maxBytes
                || (requireImage ? !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase) || type.Contains("svg", StringComparison.OrdinalIgnoreCase) || type.Contains("webp", StringComparison.OrdinalIgnoreCase)
                    : !type.Contains("html", StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > maxBytes)
                {
                    return requireImage ? null : buffer.ToArray(); // página grande: o começo basta para achar os <link>
                }
            }

            return buffer.Length == 0 ? null : buffer.ToArray();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or InvalidOperationException or UriFormatException)
        {
            return null;
        }
    }

    internal static async Task<string?> GetStringAsync(string url, string? bearer, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (bearer is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            }

            using var response = await Http.SendAsync(request, ct);
            return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(ct) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or UriFormatException)
        {
            return null;
        }
    }

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };

        // A Wikimedia pede um User-Agent que identifique o app.
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "LauncherAPP/" + (typeof(WebArtService).Assembly.GetName().Version?.ToString(3) ?? "1") + " (+https://github.com/JohnG-404/LauncherAPP)");
        return client;
    }
}
