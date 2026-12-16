using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Detection.Covers;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.Services;

/// <summary>
/// Acha e guarda capas verticais. Ordem: cache da Steam no disco, CDN da Steam pelo AppID,
/// SteamGridDB pelo nome (só com a chave do usuário) e, por fim, arte montada pelo <see cref="WebArtService"/>.
/// Só o AppID ou o nome do jogo saem do PC.
/// </summary>
public sealed class CoverService(WebArtService webArt)
{
    private const long MaxBytes = 10 * 1024 * 1024;
    private static readonly HttpClient Http = CreateClient();

    public static string CoversDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LauncherAPP", "covers");

    /// <summary>Caminho da capa, ou "" quando não existe nenhuma (para não procurar de novo a cada escaneamento).</summary>
    public async Task<string> FindAsync(LibraryItem item, AppSettings settings, CancellationToken ct = default)
    {
        var entry = item.Entry;
        if (entry.Source == AppSource.Steam)
        {
            if (SteamLocator.FindSteamPath() is { } steam && CoverSources.FindSteamCached(steam, entry.SourceId) is { } cached)
            {
                return Copy(cached, entry.Key);
            }

            if (settings.DownloadCovers)
            {
                foreach (var url in CoverSources.SteamCdn(entry.SourceId))
                {
                    if (await DownloadAsync(url, entry.Key, null, ct) is { } file)
                    {
                        return file;
                    }
                }
            }
        }

        if (settings.DownloadCovers && !string.IsNullOrWhiteSpace(settings.SteamGridDbKey) && item.Kind == AppKind.Game)
        {
            var key = settings.SteamGridDbKey.Trim();
            var search = await GetStringAsync(CoverSources.SteamGridSearch(entry.Name), key, ct);
            if (search is not null && CoverSources.ParseSteamGridSearch(search) is { } gameId
                && await GetStringAsync(CoverSources.SteamGridGrids(gameId), key, ct) is { } grids
                && CoverSources.ParseSteamGridGrids(grids) is { } url
                && await DownloadAsync(url, entry.Key, null, ct) is { } file)
            {
                return file;
            }
        }

        // Sem capa vertical: monta uma com a arte da Steam ou acha pela Wikipedia.
        if (settings.DownloadCovers && item.Kind == AppKind.Game
            && await webArt.FindGameCoverAsync(item, Path.Combine(CoversDir, FileFor(entry.Key) + ".jpg"), ct) is { } composed)
        {
            return composed;
        }

        return "";
    }

    /// <summary>Capa escolhida pelo usuário: copiada para a pasta de capas.</summary>
    public static string Import(string source, string appKey) => Copy(source, appKey);

    private static string Copy(string source, string appKey)
    {
        Directory.CreateDirectory(CoversDir);
        var target = Path.Combine(CoversDir, FileFor(appKey) + Path.GetExtension(source).ToLowerInvariant());
        File.Copy(source, target, overwrite: true);
        return target;
    }

    private static async Task<string?> DownloadAsync(string url, string appKey, string? apiKey, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (apiKey is not null)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            }

            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            var type = response.Content.Headers.ContentType?.MediaType ?? "";
            if (!response.IsSuccessStatusCode || !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                || response.Content.Headers.ContentLength is > MaxBytes)
            {
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            if (bytes.Length is 0 or > (int)MaxBytes)
            {
                return null;
            }

            Directory.CreateDirectory(CoversDir);
            var ext = type.EndsWith("png", StringComparison.OrdinalIgnoreCase) ? ".png" : type.EndsWith("webp", StringComparison.OrdinalIgnoreCase) ? ".webp" : ".jpg";
            var target = Path.Combine(CoversDir, FileFor(appKey) + ext);
            await File.WriteAllBytesAsync(target, bytes, ct);
            return target;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task<string?> GetStringAsync(string url, string apiKey, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            using var response = await Http.SendAsync(request, ct);
            return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(ct) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    private static string FileFor(string appKey) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(appKey)))[..16].ToLowerInvariant();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("LauncherAPP/" + (typeof(CoverService).Assembly.GetName().Version?.ToString(3) ?? "1"));
        return client;
    }
}
