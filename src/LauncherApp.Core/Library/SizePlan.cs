using LauncherApp.Core.Models;
using LauncherApp.Core.Text;

namespace LauncherApp.Core.Library;

/// <summary>Uma pasta a medir.</summary>
/// <param name="Exclude">Pastas de outros itens dentro dela (os jogos dentro da pasta da Steam), normalizadas: contam só para eles.</param>
public sealed record SizeTarget(string Key, string Folder, IReadOnlySet<string> Exclude);

/// <summary>De quais itens o app precisa calcular o tamanho, porque a origem não informa, e em qual pasta.</summary>
public static class SizePlan
{
    /// <summary>Um tamanho calculado há mais tempo que isto é calculado de novo.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    /// <summary>Pastas em que alguns programas guardam o executável; o programa inteiro está na de cima.</summary>
    private static readonly HashSet<string> InnerFolders =
        new(["bin", "bin32", "bin64", "x64", "x86", "win32", "win64", "binaries", "app", "application"], StringComparer.OrdinalIgnoreCase);

    /// <param name="items">Todos, inclusive os escondidos: é assim que se sabe de quem é cada pasta.</param>
    /// <param name="shared">Pastas do Windows e do usuário (Arquivos de Programas, Downloads...), que não são de um programa só.</param>
    /// <param name="windowsDir">Nada dentro dela é medido.</param>
    public static IReadOnlyList<SizeTarget> Due(IReadOnlyList<LibraryItem> items, IEnumerable<string> shared, string? windowsDir, DateTimeOffset now)
    {
        var general = shared.Select(PathText.Normalize).OfType<string>().ToList();
        var windows = PathText.Normalize(windowsDir);
        var folders = OwnFolders(items, general, windows);
        return items
            .Where(i => i.Entry.SizeBytes is null && !i.Missing && !(i.MeasuredAt is { } at && now - at < MaxAge) && folders.ContainsKey(i.Entry.Key))
            .Select(i =>
            {
                var (folder, path) = folders[i.Entry.Key];
                var inside = folders.Values.Select(f => f.Path).Where(p => p != path && PathText.IsSameOrInside(p, path));
                return new SizeTarget(i.Entry.Key, folder, inside.ToHashSet(StringComparer.Ordinal));
            })
            .ToList();
    }

    /// <summary>A pasta de cada item. Fica de fora quem divide a pasta com outro: não dá para dizer quanto é de cada um.</summary>
    private static Dictionary<string, (string Folder, string Path)> OwnFolders(IReadOnlyList<LibraryItem> items, IReadOnlyList<string> general, string? windows) =>
        items.Select(i => (i.Entry.Key, Folder: FolderOf(i.Entry, general, windows)))
            .Where(x => x.Folder is not null)
            .Select(x => (x.Key, Folder: x.Folder!, Path: PathText.Normalize(x.Folder)!))
            .GroupBy(x => x.Path, StringComparer.Ordinal)
            .Where(g => g.Count() == 1)
            .Select(g => g.First())
            .ToDictionary(x => x.Key, x => (x.Folder, x.Path), StringComparer.Ordinal);

    private static string? FolderOf(AppEntry entry, IReadOnlyList<string> general, string? windows)
    {
        // Num atalho, a pasta é só a do executável; numa origem que informa a pasta, ela já é a do programa.
        var guessed = entry.Source is AppSource.StartMenu or AppSource.Manual || string.IsNullOrWhiteSpace(entry.InstallPath);
        var folder = string.IsNullOrWhiteSpace(entry.InstallPath)
            ? string.IsNullOrWhiteSpace(entry.ExePath) ? null : PathText.Directory(Clean(entry.ExePath))
            : Clean(entry.InstallPath);
        while (guessed && folder is not null && InnerFolders.Contains(PathText.FileName(folder)) && PathText.Directory(folder) is { } parent && IsOneProgram(parent, general, windows))
        {
            folder = parent;
        }

        return folder is not null && IsOneProgram(folder, general, windows) ? folder : null;
    }

    private static string Clean(string path) => path.Trim().Trim('"').Trim().Replace('/', '\\').TrimEnd('\\');

    /// <summary>Uma pasta local que não é, nem contém, uma pasta geral do Windows ou do usuário.</summary>
    private static bool IsOneProgram(string folder, IReadOnlyList<string> general, string? windows) =>
        PathText.Normalize(folder) is { } path
        && !path.StartsWith(@"\\", StringComparison.Ordinal)
        && PathText.Depth(path) >= 2
        && !(windows is not null && PathText.IsSameOrInside(path, windows))
        && !general.Any(g => PathText.IsSameOrInside(g, path));
}
