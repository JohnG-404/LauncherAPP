using System.IO;
using System.Security.Cryptography;
using System.Text;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Data;
using LauncherApp.Detection.Covers;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.Services;

/// <summary>
/// Acha e guarda capas verticais. Ordem: cache da Steam no disco, CDN da Steam pelo AppID,
/// SteamGridDB pelo nome (só com a chave do usuário) e, por fim, o <see cref="WebArtService"/>: Microsoft Store,
/// arte dos launchers, Wikipedia e capas montadas. Só o AppID, o código do pacote da Store ou o nome do jogo saem do PC.
/// </summary>
public sealed class CoverService(WebArtService webArt, LibraryRepository repository)
{
    private const long MaxBytes = 10 * 1024 * 1024;

    /// <summary>Muda quando entra uma fonte nova de capas, para procurar de novo os jogos que ficaram sem nenhuma.</summary>
    private const string MissKind = "cover-2";
    private const string OldMissKind = "cover";

    public static string CoversDir => Path.Combine(LauncherApp.Core.AppPaths.DataDir, "covers");

    /// <summary>
    /// Falso quando uma busca recente já não achou capa. Também reconhece, em bibliotecas antigas, a capa que o
    /// usuário tirou pelo menu: a imagem continua na pasta. Essa escolha fica guardada e a busca não a desfaz.
    /// </summary>
    public bool ShouldSearch(LibraryItem item, AppSettings settings)
    {
        var key = item.Entry.Key;
        if (repository.GetWebArt(key, MissKind) is { } miss)
        {
            return !settings.DownloadCovers || !ArtMiss.StillValid(miss, !string.IsNullOrWhiteSpace(settings.SteamGridDbKey), DateTimeOffset.Now);
        }

        if (item.CoverPath == "" && repository.GetWebArt(key, OldMissKind) is null && Directory.Exists(CoversDir) && Directory.EnumerateFiles(CoversDir, FileFor(key) + ".*").Any())
        {
            repository.SetCover(key, "", removedByUser: true);
            return false;
        }

        return true;
    }

    /// <returns>
    /// Caminho da capa; "" quando nenhuma fonte tem (fica anotado, para não procurar a cada escaneamento);
    /// null quando não deu para saber, por falta de internet ou porque baixar capas está desligado.
    /// </returns>
    public async Task<string?> FindAsync(LibraryItem item, AppSettings settings, CancellationToken ct = default)
    {
        var entry = item.Entry;
        var run = new ArtRun(ct);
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
                    if (await DownloadAsync(url, entry.Key, run) is { } file)
                    {
                        return file;
                    }
                }
            }
        }

        if (!settings.DownloadCovers)
        {
            return null;
        }

        var gridKey = settings.SteamGridDbKey?.Trim();
        if (!string.IsNullOrEmpty(gridKey) && item.Kind == AppKind.Game)
        {
            var search = await WebArtService.GetStringAsync(CoverSources.SteamGridSearch(entry.Name), gridKey, run);
            if (search is not null && CoverSources.ParseSteamGridSearch(search) is { } gameId
                && await WebArtService.GetStringAsync(CoverSources.SteamGridGrids(gameId), gridKey, run) is { } grids
                && CoverSources.ParseSteamGridGrids(grids) is { } url
                && await DownloadAsync(url, entry.Key, run) is { } file)
            {
                return file;
            }
        }

        // Sem capa vertical: monta uma com a arte da Steam ou acha pela Wikipedia.
        if (item.Kind == AppKind.Game
            && await webArt.FindGameCoverAsync(item, Path.Combine(CoversDir, FileFor(entry.Key) + ".jpg"), run) is { } composed)
        {
            return composed;
        }

        if (run.Incomplete)
        {
            return null;
        }

        var source = string.IsNullOrEmpty(gridKey) ? null : ArtMiss.WithSteamGridDb;
        await Task.Run(() => repository.SaveWebArt(new WebArtRecord(entry.Key, MissKind, null, source, null, DateTimeOffset.Now)), ct);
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

    private static async Task<string?> DownloadAsync(string url, string appKey, ArtRun run)
    {
        if (await WebArtService.GetBytesAsync(url, MaxBytes, run, allowWebp: true) is not { } bytes)
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(CoversDir);
            var target = Path.Combine(CoversDir, FileFor(appKey) + Extension(bytes));
            await File.WriteAllBytesAsync(target, bytes, run.Token);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static string Extension(byte[] image) => image switch
    {
        [0x89, 0x50, ..] => ".png",
        [0x52, 0x49, 0x46, 0x46, ..] => ".webp",
        _ => ".jpg",
    };

    private static string FileFor(string appKey) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(appKey)))[..16].ToLowerInvariant();
}
