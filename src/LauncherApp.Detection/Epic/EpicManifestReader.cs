using System.Text.Json;
using LauncherApp.Core.Models;

namespace LauncherApp.Detection.Epic;

/// <summary>Lê os manifestos .item da Epic Games (%ProgramData%\Epic\EpicGamesLauncher\Data\Manifests).</summary>
public static class EpicManifestReader
{
    public static AppEntry? ParseManifest(string json)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var root = doc.RootElement;

        var appName = Str(root, "AppName");
        var name = Str(root, "DisplayName");
        if (string.IsNullOrWhiteSpace(appName) || string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        if (Bool(root, "bIsIncompleteInstall"))
        {
            return null;
        }

        // DLCs têm o jogo principal em MainGameAppName.
        var main = Str(root, "MainGameAppName");
        if (!string.IsNullOrWhiteSpace(main) && !string.Equals(main, appName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var installPath = Str(root, "InstallLocation");
        var launchExe = Str(root, "LaunchExecutable");
        var exePath = !string.IsNullOrWhiteSpace(installPath) && !string.IsNullOrWhiteSpace(launchExe)
            ? Path.Combine(installPath, launchExe)
            : null;

        var ns = Str(root, "CatalogNamespace");
        var item = Str(root, "CatalogItemId");
        var launchId = !string.IsNullOrWhiteSpace(ns) && !string.IsNullOrWhiteSpace(item) ? $"{ns}%3A{item}%3A{appName}" : appName;

        return new AppEntry
        {
            Source = AppSource.Epic,
            SourceId = appName,
            Name = name.Trim(),
            Kind = IsApplication(root) ? AppKind.App : AppKind.Game,
            Version = Str(root, "AppVersionString"),
            InstallPath = installPath,
            ExePath = exePath,
            IconSource = exePath,
            LaunchUri = $"com.epicgames.launcher://apps/{launchId}?action=launch&silent=true",
            OriginUri = "com.epicgames.launcher://library",
            SizeBytes = root.TryGetProperty("InstallSize", out var size) && size.TryGetInt64(out var bytes) && bytes > 0 ? bytes : null,
        };
    }

    public static IReadOnlyList<AppEntry> ReadManifests(string manifestsDir)
    {
        var result = new List<AppEntry>();
        foreach (var file in Directory.EnumerateFiles(manifestsDir, "*.item"))
        {
            try
            {
                if (ParseManifest(File.ReadAllText(file)) is { } entry)
                {
                    result.Add(entry);
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // Ignora manifestos corrompidos.
            }
        }

        return result;
    }

    // Unreal Engine e afins vêm com "applications" e sem "games", ou no catálogo "ue", o da própria engine.
    private static bool IsApplication(JsonElement root)
    {
        if (string.Equals(Str(root, "CatalogNamespace"), "ue", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!root.TryGetProperty("AppCategories", out var cats) || cats.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        var list = cats.EnumerateArray().Select(c => c.GetString()).ToList();
        return list.Contains("applications") && !list.Contains("games");
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;
}
