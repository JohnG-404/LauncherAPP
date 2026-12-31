using System.Security.Cryptography;
using System.Text.Json;

namespace LauncherApp.Core.Updates;

/// <summary>Um instalador publicado e o arquivo com o SHA-256 dele.</summary>
public sealed record UpdatePackage(string Url, string HashUrl);

/// <summary>Uma versão nova publicada: número, instalador completo e a página com as novidades.</summary>
/// <param name="Small">Instalador só com os arquivos do app, quando o .NET instalado é o mesmo da versão nova.</param>
public sealed record UpdateInfo(Version Version, UpdatePackage Full, string PageUrl, UpdatePackage? Small = null)
{
    /// <summary>O que há de novo, em texto simples; null se a release não diz.</summary>
    public string? Notes { get; init; }
}

/// <summary>Lê a última release do GitHub e diz se ela é mais nova que a instalada.</summary>
public static class UpdateCheck
{
    public const string LatestReleaseApi = "https://api.github.com/repos/JohnG-404/LauncherAPP/releases/latest";
    private const string ReleaseAssetsPath = "/JohnG-404/LauncherAPP/releases/download/";

    /// <summary>Arquivo na pasta do app com o código do .NET que veio no instalador (tools/split_publish.py).</summary>
    public const string BaseIdFile = "base.id";

    /// <param name="baseId">Conteúdo de <see cref="BaseIdFile"/>; null se a instalação não tem um.</param>
    public static UpdateInfo? Parse(string json, Version current, string? baseId = null)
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

            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                if (url is not null && IsReleaseAsset(url))
                {
                    files[name] = url;
                }
            }

            var small = string.IsNullOrWhiteSpace(baseId) ? null : Find($"-update-{baseId.Trim()}.exe");
            var notes = root.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? ReleaseNotes.ForDisplay(b.GetString()) : null;
            return Find("-setup.exe") is { } full ? new UpdateInfo(version, full, page, small) { Notes = notes } : null;

            // Sem o SHA-256 publicado não dá para conferir o instalador baixado: não oferece.
            UpdatePackage? Find(string ending) =>
                files.Keys.FirstOrDefault(n => n.EndsWith(ending, StringComparison.OrdinalIgnoreCase)) is { } name && files.TryGetValue(name + ".sha256", out var hash)
                    ? new UpdatePackage(files[name], hash)
                    : null;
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
