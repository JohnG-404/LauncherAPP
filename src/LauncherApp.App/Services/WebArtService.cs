using System.Collections.Concurrent;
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
using LauncherApp.Detection.Icons;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.Services;

/// <summary>
/// Busca na internet o ícone de um app quando o local é ruim, e arte extra para capas de jogos.
/// Fontes: o catálogo de logos (<see cref="LogoCatalog"/>), SteamGridDB (com chave, só jogos), Wikidata/Wikipedia
/// (ícone ou logo pelo Wikimedia Commons), o site oficial do app e, por último, o logo da família ou do fabricante.
/// Símbolo ganha de nome escrito, que no card vira uma tira fina. Saem do PC o nome do app, o do fabricante ou o AppID da Steam.
/// Cada busca fica guardada na tabela web_art: acerto é reaproveitado; "nada encontrado" vale 30 dias; falha de rede não é guardada.
/// </summary>
public sealed class WebArtService(LibraryRepository repository)
{
    public const string IconKind = "icon";
    private const long MaxImageBytes = 10 * 1024 * 1024;
    private const long MaxPageBytes = 1024 * 1024;
    private static readonly HttpClient Http = CreateClient();

    /// <summary>Uma busca por nome de cada vez: vários drivers da NVIDIA pedem a mesma logo ao mesmo tempo.</summary>
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _searching = new(StringComparer.Ordinal);

    private sealed record Found(string Path, string Source, string Url, bool Wide);

    public static string ArtDir => Path.Combine(LauncherApp.Core.AppPaths.DataDir, "webart");

    /// <summary>Caminho do ícone (PNG 256 px no padrão do card), ou null se nenhuma fonte tinha um bom.</summary>
    /// <param name="grade">Nota do ícone do PC. Um ícone pequeno mas próprio do app não é trocado pelo logo do fabricante.</param>
    /// <param name="force">Ignora o que está guardado e procura de novo (menu "Buscar ícone na internet").</param>
    public async Task<string?> FindIconAsync(LibraryItem item, AppSettings settings, IconGrade grade, bool force = false, CancellationToken ct = default)
    {
        var name = ArtNames.Clean(item.DisplayName);
        if (ArtNames.Key(name).Length < 2)
        {
            return null;
        }

        var publisherName = item.Entry.Publisher;
        var gridKey = item.Kind == AppKind.Game ? settings.SteamGridDbKey?.Trim() : null;
        var hasGridKey = !string.IsNullOrEmpty(gridKey);
        var hint = item.Kind == AppKind.Game ? "video game" : "software";
        var found = await Cached(ArtNames.Key(name), force, hasGridKey, run => SearchProductIconAsync(name, publisherName, hint, gridKey, run), ct);
        if (found is not null || grade == IconGrade.LowRes)
        {
            return found;
        }

        // Sem ícone do produto: a logo da família (ex.: SQL Server, os vários drivers da NVIDIA) ou do fabricante.
        if (LogoCatalog.FindFamily(name, publisherName) is { } family
            && await Cached("family:" + family, force, false, run => CatalogIconAsync(family, run), ct) is { } familyIcon)
        {
            return familyIcon;
        }

        if (ArtNames.Publisher(item.Entry.Publisher) is { } publisher && ArtNames.Key(publisher) is { Length: >= 2 } pubKey
            && !ArtNames.Key(name).Equals(pubKey, StringComparison.Ordinal))
        {
            return await Cached("publisher:" + pubKey, force, false, run => SearchWikiIconAsync(publisher, null, "company", run), ct);
        }

        return null;
    }

    /// <summary>
    /// Arte para a capa de um jogo que não tem a vertical: arte oficial do launcher, Microsoft Store (pelo pacote ou
    /// pelo nome), Steam (pelo nome), Wikipedia (imagem da página).
    /// Imagem vertical vira a capa; horizontal é montada numa capa 600x900.
    /// </summary>
    public async Task<string?> FindGameCoverAsync(LibraryItem item, string target, ArtRun run)
    {
        var entry = item.Entry;
        var name = ArtNames.Clean(item.DisplayName);

        // Battle.net, Riot Client: não estão em loja nenhuma, e a busca pelo nome traria outra coisa.
        if (LauncherCovers.Find(name) is { } official && await GetBytesAsync(official, MaxImageBytes, run) is { } launcherArt
            && ArtImages.CropCover(launcherArt, target))
        {
            return target;
        }

        // O código do pacote aponta o próprio jogo, sem depender do nome.
        if (entry.Source == AppSource.MicrosoftStore && MicrosoftStoreCovers.PackageFamily(entry.SourceId) is { } family
            && await StorePosterAsync(MicrosoftStoreCovers.ByPackage(family), target, run) is { } packagePoster)
        {
            return packagePoster;
        }

        // Jogo da Steam sem a capa no CDN (os novos têm um código no endereço): arte do disco ou o header da loja.
        if (entry.Source == AppSource.Steam)
        {
            if (await SteamComposedCoverAsync(entry.SourceId, target, run) is { } steam)
            {
                return steam;
            }
        }
        else if (name.Length >= 2)
        {
            var appId = await GetStringAsync(WebArtSources.SteamStoreSearch(name), null, run) is { } search
                ? WebArtSources.ParseSteamStoreSearch(search, name)
                : null;
            foreach (var url in appId is null ? [] : CoverSources.SteamCdn(appId))
            {
                if (await GetBytesAsync(url, MaxImageBytes, run) is { } bytes && ArtImages.Measure(bytes) is var (w, h) && ArtImages.IsPortrait(w, h))
                {
                    return await SaveAsync(bytes, target, run.Token);
                }
            }

            // Capa vertical da Microsoft Store: tem jogos da Riot, da Epic e outros que não estão na Steam.
            if (await GetStringAsync(MicrosoftStoreCovers.Search(name), null, run) is { } storeSearch
                && MicrosoftStoreCovers.ParseSearch(storeSearch, name) is { } productId
                && await StorePosterAsync(MicrosoftStoreCovers.ById(productId), target, run) is { } poster)
            {
                return poster;
            }

            if (appId is not null && await SteamComposedCoverAsync(appId, target, run) is { } steam)
            {
                return steam;
            }
        }

        // Wikipedia: a imagem principal da página de um jogo costuma ser a capa.
        if (name.Length >= 2 && await FindWikiPageAsync(name, null, "video game", run) is { ImageUrl: { } image } page
            && await GetBytesAsync(image, MaxImageBytes, run) is { } art)
        {
            if (ArtImages.IsPortrait(page.ImageWidth, page.ImageHeight))
            {
                return await SaveAsync(art, target, run.Token);
            }

            if (ArtImages.ComposeCover(art, null, target))
            {
                return target;
            }
        }

        return null;
    }

    private static async Task<string?> StorePosterAsync(string productUrl, string target, ArtRun run) =>
        await GetStringAsync(productUrl, null, run) is { } json
            && MicrosoftStoreCovers.ParsePoster(json) is { } url
            && await GetBytesAsync(url, MaxImageBytes, run) is { } bytes
            && ArtImages.Measure(bytes) is var (w, h) && ArtImages.IsPortrait(w, h)
                ? await SaveAsync(bytes, target, run.Token)
                : null;

    private async Task<string?> SteamComposedCoverAsync(string appId, string target, ArtRun run)
    {
        if (SteamLocator.FindSteamPath() is { } steamPath && CoverSources.FindSteamCachedArt(steamPath, appId) is { Art: { } artFile } local)
        {
            try
            {
                var art = await File.ReadAllBytesAsync(artFile, run.Token);
                var logo = local.Logo is null ? null : await File.ReadAllBytesAsync(local.Logo, run.Token);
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

        if (await GetStringAsync(WebArtSources.SteamAppDetails(appId), null, run) is { } details
            && WebArtSources.ParseSteamHeader(details, appId) is { } header
            && await GetBytesAsync(header, MaxImageBytes, run) is { } headerBytes
            && ArtImages.ComposeCover(headerBytes, null, target))
        {
            return target;
        }

        return null;
    }

    /// <summary>
    /// Usa a busca guardada no banco ou faz uma nova e guarda o resultado, inclusive "nada encontrado".
    /// Se alguma fonte não respondeu, o "nada encontrado" não é guardado.
    /// </summary>
    private async Task<string?> Cached(string query, bool force, bool withGridKey, Func<ArtRun, Task<Found?>> search, CancellationToken ct)
    {
        var turn = _searching.GetOrAdd(query, _ => new SemaphoreSlim(1));
        await turn.WaitAsync(ct);
        try
        {
            if (!force && await Task.Run(() => repository.GetWebArt(query, IconKind), ct) is { } cached)
            {
                if (cached.Path is { } path && File.Exists(path))
                {
                    return path;
                }

                if (cached.Path is null && ArtMiss.StillValid(cached, withGridKey, DateTimeOffset.Now))
                {
                    return null;
                }
            }

            var run = new ArtRun(ct);
            var found = await search(run);
            if (found is not null || !run.Incomplete)
            {
                var source = found?.Source ?? (withGridKey ? ArtMiss.WithSteamGridDb : null);
                await Task.Run(() => repository.SaveWebArt(new WebArtRecord(query, IconKind, found?.Path, source, found?.Url, DateTimeOffset.Now)), ct);
            }

            return found?.Path;
        }
        finally
        {
            turn.Release();
        }
    }

    /// <summary>O primeiro símbolo entre as fontes; se só houver nome escrito, o primeiro deles.</summary>
    private static async Task<Found?> SearchProductIconAsync(string name, string? publisher, string hint, string? gridKey, ArtRun run)
    {
        Found? wide = null;
        if (LogoCatalog.FindProduct(name, publisher) is { } slug)
        {
            if (await CatalogIconAsync(slug, run) is { } logo)
            {
                if (!logo.Wide)
                {
                    return logo;
                }

                wide = logo;
            }
        }

        // SteamGridDB conhece bem jogos; para programas a busca por nome traz jogos errados.
        if (!string.IsNullOrEmpty(gridKey)
            && await GetStringAsync(CoverSources.SteamGridSearch(name), gridKey, run) is { } search
            && CoverSources.ParseSteamGridSearch(search) is { } gameId
            && await GetStringAsync(WebArtSources.SteamGridIcons(gameId), gridKey, run) is { } icons
            && CoverSources.ParseSteamGridGrids(icons) is { } url
            && await DownloadIconAsync(url, "sgdb:" + name, "steamgriddb", run) is { } grid)
        {
            return grid;
        }

        var wiki = await SearchWikiIconAsync(name, publisher, hint, run);
        return wiki is { Wide: false } ? wiki : wide ?? wiki;
    }

    private static Task<Found?> CatalogIconAsync(string slug, ArtRun run) =>
        DownloadIconAsync(LogoCatalog.Url(slug), "catalog:" + slug, "dashboard-icons", run);

    /// <summary>Wikipedia acha o item do Wikidata; dele vêm o ícone, o logo e o site oficial.</summary>
    private static async Task<Found?> SearchWikiIconAsync(string name, string? publisher, string hint, ArtRun run)
    {
        if (await FindWikiPageAsync(name, publisher, hint, run) is not { WikidataId: { } id }
            || await GetStringAsync(WebArtSources.WikidataEntity(id), null, run) is not { } json
            || WebArtSources.ParseWikidata(json, id) is not { } art)
        {
            return null;
        }

        Found? wide = null;
        foreach (var file in new[] { art.IconFile, art.LogoFile })
        {
            if (file is null || file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var url = WebArtSources.CommonsFile(file, 512);
            if (await DownloadIconAsync(url, "commons:" + file, "wikimedia", run) is { } logo)
            {
                if (!logo.Wide)
                {
                    return logo;
                }

                wide ??= logo;
            }
        }

        if (art.Website is { } site && Uri.TryCreate(site, UriKind.Absolute, out var siteUri)
            && await FindSiteIconAsync(siteUri, run) is { } siteIcon)
        {
            return siteIcon;
        }

        return wide;
    }

    /// <summary>Primeira página da busca cujo título é o próprio app (no máximo três tentativas).</summary>
    private static async Task<WikiPage?> FindWikiPageAsync(string name, string? publisher, string hint, ArtRun run)
    {
        if (await GetStringAsync(WebArtSources.WikipediaSearch(name, hint), null, run) is not { } search)
        {
            return null;
        }

        foreach (var title in WebArtSources.ParseWikipediaSearch(search).Where(t => ArtNames.TitleMatches(t, name, publisher)).Take(3))
        {
            if (await GetStringAsync(WebArtSources.WikipediaPage(title), null, run) is { } json
                && WebArtSources.ParseWikipediaPage(json) is { } page)
            {
                return page;
            }
        }

        return null;
    }

    /// <summary>Ícone grande do site oficial (apple-touch-icon, ícones com tamanho declarado).</summary>
    private static async Task<Found?> FindSiteIconAsync(Uri site, ArtRun parent)
    {
        // Site fora do ar não conta como falha de rede: muitos endereços antigos não existem mais.
        var run = new ArtRun(parent.Token);
        var candidates = new List<Uri>();
        if (await GetBytesAsync(site.ToString(), MaxPageBytes, run, requireImage: false) is { } html)
        {
            candidates.AddRange(WebArtSources.ParseSiteIcons(Encoding.UTF8.GetString(html), site)
                .Where(i => i.Size is 0 or >= 128)
                .Select(i => i.Url));
        }

        candidates.Add(new Uri(site, "/apple-touch-icon.png"));
        foreach (var url in candidates.Distinct().Take(4))
        {
            if (await DownloadIconAsync(url.ToString(), "site:" + url, "site", run) is { Wide: false } icon)
            {
                return icon;
            }
        }

        return null;
    }

    private static async Task<Found?> DownloadIconAsync(string url, string id, string source, ArtRun run)
    {
        if (await GetBytesAsync(url, MaxImageBytes, run) is not { } bytes)
        {
            return null;
        }

        var target = Path.Combine(ArtDir, Hash(id) + ".png");
        return await Task.Run(() => ArtImages.SaveCardIcon(bytes, target), run.Token) is { } aspect
            ? new Found(target, source, url, aspect > IconFraming.WideRatio)
            : null;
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

    internal static async Task<byte[]?> GetBytesAsync(string url, long maxBytes, ArtRun run, bool requireImage = true, bool allowWebp = false)
    {
        var ct = run.Token;
        try
        {
            using var response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            run.Check(response);
            var type = response.Content.Headers.ContentType?.MediaType ?? "";
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > maxBytes
                || (requireImage ? !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase) || type.Contains("svg", StringComparison.OrdinalIgnoreCase) || (!allowWebp && type.Contains("webp", StringComparison.OrdinalIgnoreCase))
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
            run.Failed(ex);
            return null;
        }
    }

    internal static async Task<string?> GetStringAsync(string url, string? bearer, ArtRun run)
    {
        var ct = run.Token;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (bearer is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            }

            using var response = await Http.SendAsync(request, ct);
            run.Check(response);
            return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(ct) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException or UriFormatException)
        {
            run.Failed(ex);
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
