using System.Security.Cryptography;
using System.Text.Json;

namespace LauncherApp.Core.Updates;

/// <summary>Uma versão nova publicada: número, instalador, o arquivo com o SHA-256 dele e a página com as novidades.</summary>
public sealed record UpdateInfo(Version Version, string SetupUrl, string PageUrl, string HashUrl);

/// <summary>Lê a última release do GitHub e diz se ela é mais nova que a instalada.</summary>
public static class UpdateCheck
{
    public const string LatestReleaseApi = "https://api.github.com/repos/JohnG-404/LauncherAPP/releases/latest";
    private const string ReleaseAssetsPath = "/JohnG-404/LauncherAPP/releases/download/";

    public static UpdateInfo? Parse(string json, Version current)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True
                || root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True)
            {
                return null;
            }

            var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
            if (tag is null || !Version.TryParse(tag.TrimStart('v', 'V'), out var version) || Normalize(version) <= Normalize(current))
            {
                return null;
            }

            var page = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            string? setup = null, setupName = null;
            var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                if (url is null || !IsReleaseAsset(url))
                {
                    continue;
                }

                if (name.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase))
                {
                    setup = url;
                    setupName = name;
                }
                else if (name.EndsWith("-setup.exe.sha256", StringComparison.OrdinalIgnoreCase))
                {
                    hashes[name] = url;
                }
            }

            // Sem o SHA-256 publicado não dá para conferir o instalador baixado: não oferece.
            return setup is not null && hashes.TryGetValue(setupName + ".sha256", out var hash) ? new UpdateInfo(version, setup, page, hash) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Só vale arquivo publicado nas releases deste repositório, por https; outro projeto do GitHub não serve.</summary>
    public static bool IsReleaseAsset(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort
        && uri.UserInfo.Length == 0
        && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
        && uri.AbsolutePath.StartsWith(ReleaseAssetsPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>O conteúdo é exatamente o do arquivo publicado? <paramref name="expected"/> vem de <see cref="ParseHash"/>.</summary>
    public static async Task<bool> MatchesHashAsync(Stream content, string expected) =>
        Convert.ToHexStringLower(await SHA256.HashDataAsync(content)) == expected;

    /// <summary>
    /// O SHA-256 de um arquivo ".sha256": 64 dígitos hexadecimais, sozinhos ou seguidos do nome do arquivo
    /// (formato do sha256sum e do Get-FileHash). Em minúsculas; null se não houver.
    /// </summary>
    public static string? ParseHash(string text)
    {
        var first = text.Trim().Split([' ', '\t', '\r', '\n', '*'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return first is { Length: 64 } && first.All(char.IsAsciiHexDigit) ? first.ToLowerInvariant() : null;
    }

    /// <summary>1.2 e 1.2.0 são a mesma versão.</summary>
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
}
