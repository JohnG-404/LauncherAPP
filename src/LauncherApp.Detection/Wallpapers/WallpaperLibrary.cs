using System.Text.Json;

namespace LauncherApp.Detection.Wallpapers;

public enum WallpaperType
{
    Video,
    Web,
    Scene,
    Application,
    Unknown,
}

/// <summary>Um papel de parede do Wallpaper Engine (item da Oficina ou projeto do usuário). Só lido, nunca copiado.</summary>
public sealed record WallpaperProject(
    string Id,
    string Title,
    WallpaperType Type,
    string Folder,
    string? MainFile,
    string? PreviewFile,
    bool IsOwn)
{
    /// <summary>Cor-tema que o autor escolheu (general.properties.schemecolor), em #RRGGBB.</summary>
    public string? SchemeColor { get; init; }

    /// <summary>Etiquetas da Oficina, como "Anime" ou "Pixel art".</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Vídeo e web tocam dentro do app; cena e aplicativo mostram só a prévia.</summary>
    public bool Animates => Type is WallpaperType.Video or WallpaperType.Web && MainFile is not null;
}

/// <summary>
/// Lê os papéis de parede instalados: Oficina em &lt;biblioteca&gt;\steamapps\workshop\content\431960\&lt;id&gt;
/// e projetos em &lt;Wallpaper Engine&gt;\projects\myprojects. Cada pasta tem um project.json.
/// </summary>
public static class WallpaperLibrary
{
    public const string AppId = "431960";

    /// <summary>A pasta do Wallpaper Engine numa das bibliotecas da Steam, se estiver instalado.</summary>
    public static string? FindInstall(IEnumerable<string> steamLibraries) =>
        steamLibraries
            .Select(l => Path.Combine(l, "steamapps", "common", "wallpaper_engine"))
            .FirstOrDefault(d => File.Exists(Path.Combine(d, "wallpaper64.exe")) || File.Exists(Path.Combine(d, "wallpaper32.exe")));

    public static IReadOnlyList<WallpaperProject> Scan(IEnumerable<string> steamLibraries, string? installDir)
    {
        var result = new List<WallpaperProject>();
        foreach (var library in steamLibraries)
        {
            result.AddRange(ScanFolder(Path.Combine(library, "steamapps", "workshop", "content", AppId), isOwn: false));
        }

        if (installDir is not null)
        {
            result.AddRange(ScanFolder(Path.Combine(installDir, "projects", "myprojects"), isOwn: true));
        }

        return result
            .GroupBy(p => p.Folder, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static WallpaperProject? Read(string folder, bool isOwn)
    {
        var json = Path.Combine(folder, "project.json");
        if (!File.Exists(json))
        {
            return null;
        }

        try
        {
            return Parse(File.ReadAllText(json), folder, isOwn);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Converte um project.json. Caminhos que saem da pasta do projeto são ignorados.</summary>
    public static WallpaperProject? Parse(string json, string folder, bool isOwn)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var title = Text(root, "title");
            var type = (Text(root, "type") ?? "").ToLowerInvariant() switch
            {
                "video" => WallpaperType.Video,
                "web" => WallpaperType.Web,
                "scene" => WallpaperType.Scene,
                "application" => WallpaperType.Application,
                _ => WallpaperType.Unknown,
            };
            var id = Path.GetFileName(Path.TrimEndingDirectorySeparator(folder));
            return new WallpaperProject(
                id,
                string.IsNullOrWhiteSpace(title) ? id : title.Trim(),
                type,
                folder,
                Inside(folder, Text(root, "file")),
                Inside(folder, Text(root, "preview")),
                isOwn)
            {
                SchemeColor = SchemeColorOf(root),
                Tags = root.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array
                    ? tags.EnumerateArray().Where(t => t.ValueKind == JsonValueKind.String).Take(20).Select(t => t.GetString()!).ToList()
                    : [],
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Interpreta a saída de "wallpaper64.exe -control getWallpaper": o caminho do arquivo do papel de parede atual.
    /// Devolve a pasta do projeto (a que tem o project.json).
    /// </summary>
    public static string? ParseCurrentWallpaper(string? output)
    {
        var line = output?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        line = line.Trim('"');
        var cut = line.LastIndexOfAny(['\\', '/']);
        var lastPart = line[(cut + 1)..];
        return lastPart.Contains('.', StringComparison.Ordinal) && cut > 0 ? line[..cut] : line;
    }

    /// <summary>A pasta com o project.json de um arquivo de papel de parede, que pode estar numa subpasta. Null se não for um projeto.</summary>
    public static string? ProjectFolder(string? file)
    {
        if (string.IsNullOrWhiteSpace(file) || !Path.IsPathFullyQualified(file))
        {
            return null;
        }

        try
        {
            var folder = Path.GetFullPath(file);
            for (var i = 0; i < 5 && folder is not null; i++)
            {
                if (File.Exists(Path.Combine(folder, "project.json")))
                {
                    return Path.TrimEndingDirectorySeparator(folder);
                }

                folder = Path.GetDirectoryName(folder);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            // caminho que o Windows não aceita
        }

        return null;
    }

    private static IEnumerable<WallpaperProject> ScanFolder(string root, bool isOwn)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        try
        {
            return Directory.EnumerateDirectories(root).Select(d => Read(d, isOwn)).OfType<WallpaperProject>().ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// "general": { "properties": { "schemecolor": { "value": "0.5 0.2 0.9" } } }: três números de 0 a 1.
    /// </summary>
    public static string? SchemeColorOf(JsonElement root)
    {
        if (!root.TryGetProperty("general", out var general) || general.ValueKind != JsonValueKind.Object
            || !general.TryGetProperty("properties", out var props) || props.ValueKind != JsonValueKind.Object
            || !props.TryGetProperty("schemecolor", out var scheme) || scheme.ValueKind != JsonValueKind.Object
            || !scheme.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var parts = (value.GetString() ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
        {
            return null;
        }

        var rgb = new byte[3];
        for (var i = 0; i < 3; i++)
        {
            if (!double.TryParse(parts[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) || double.IsNaN(v))
            {
                return null;
            }

            rgb[i] = (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        }

        return $"#{rgb[0]:X2}{rgb[1]:X2}{rgb[2]:X2}";
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? Inside(string folder, string? relative)
    {
        if (string.IsNullOrWhiteSpace(relative))
        {
            return null;
        }

        var baseDir = Path.GetFullPath(folder);
        var full = Path.GetFullPath(Path.Combine(baseDir, relative.Replace('\\', Path.DirectorySeparatorChar)));
        return full.StartsWith(Path.TrimEndingDirectorySeparator(baseDir) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ? full : null;
    }
}
