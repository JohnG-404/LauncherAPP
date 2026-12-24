using System.Globalization;
using System.Text.Json;

namespace LauncherApp.Detection.Wallpapers;

/// <summary>O papel de parede de um monitor da área de trabalho.</summary>
/// <param name="Monitor">Nome que o Wallpaper Engine dá ao monitor, como "Monitor0".</param>
/// <param name="Index">O número que a linha de comando dele espera (começa em 0).</param>
/// <param name="Folder">Pasta do projeto escolhido, ou null quando não dá para saber.</param>
public sealed record DesktopWallpaper(string Monitor, int Index, string? Folder);

/// <summary>
/// Lê o config.json do Wallpaper Engine, só para saber que papel de parede está em cada monitor:
/// <c>&lt;usuário&gt;.general.wallpaperconfig.selectedwallpapers.&lt;monitor&gt;.file</c>. O arquivo nunca é alterado.
/// </summary>
public static class WallpaperConfig
{
    public const string FileName = "config.json";
    private const long MaxBytes = 64 * 1024 * 1024;

    public static IReadOnlyList<DesktopWallpaper> Read(string installDir, string? user)
    {
        try
        {
            // O Wallpaper Engine pode estar gravando agora: abre sem travar o arquivo para ele.
            using var file = new FileStream(Path.Combine(installDir, FileName), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (file.Length > MaxBytes)
            {
                return [];
            }

            using var reader = new StreamReader(file);
            return Parse(reader.ReadToEnd(), user);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Os monitores, na ordem dos números. O arquivo tem uma parte por usuário do Windows; sem a deste, vale a primeira que tiver monitores.</summary>
    public static IReadOnlyList<DesktopWallpaper> Parse(string json, string? user)
    {
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return [];
            }

            return doc.RootElement.EnumerateObject()
                .OrderByDescending(p => string.Equals(p.Name, user, StringComparison.OrdinalIgnoreCase))
                .Select(p => Monitors(p.Value))
                .FirstOrDefault(m => m.Count > 0) ?? [];
        }
        catch (JsonException)
        {
            return []; // pego no meio da gravação: a próxima mudança do arquivo avisa de novo
        }
    }

    private static List<DesktopWallpaper> Monitors(JsonElement user)
    {
        if (Child(Child(Child(user, "general"), "wallpaperconfig"), "selectedwallpapers") is not { ValueKind: JsonValueKind.Object } selected)
        {
            return [];
        }

        return selected.EnumerateObject()
            .Select((m, order) => new DesktopWallpaper(
                m.Name,
                m.Name.StartsWith("Monitor", StringComparison.OrdinalIgnoreCase) && int.TryParse(m.Name.AsSpan(7), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : order,
                WallpaperLibrary.ProjectFolder(Child(m.Value, "file") is { ValueKind: JsonValueKind.String } file ? file.GetString() : null)))
            .OrderBy(m => m.Index)
            .ToList();
    }

    private static JsonElement? Child(JsonElement? element, string name) =>
        element is { ValueKind: JsonValueKind.Object } e && e.TryGetProperty(name, out var value) ? value : null;
}
