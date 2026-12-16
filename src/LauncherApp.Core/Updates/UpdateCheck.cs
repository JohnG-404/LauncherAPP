using System.Text.Json;

namespace LauncherApp.Core.Updates;

/// <summary>Uma versão nova publicada: número, instalador e página com as novidades.</summary>
public sealed record UpdateInfo(Version Version, string SetupUrl, string PageUrl);

/// <summary>Lê a última release do GitHub e diz se ela é mais nova que a instalada.</summary>
public static class UpdateCheck
{
    public const string LatestReleaseApi = "https://api.github.com/repos/JohnG-404/LauncherAPP/releases/latest";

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

            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
                if (name.EndsWith("-setup.exe", StringComparison.OrdinalIgnoreCase) && url is not null
                    && url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
                {
                    return new UpdateInfo(version, url, page);
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>1.2 e 1.2.0 são a mesma versão.</summary>
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
}
