using LauncherApp.Core.Models;
using LauncherApp.Core.Text;

namespace LauncherApp.Core.Library;

/// <summary>
/// Junta o que todos os detectores acharam numa lista sem duplicatas.
/// Quando dois detectores apontam para o mesmo programa, fica o de origem mais específica:
/// uma loja (Steam, Epic, GOG, Microsoft Store) ganha do registro, que ganha do Menu Iniciar.
/// </summary>
public static class LibraryMerger
{
    /// <summary>Pastas com menos partes que isto não "reivindicam" subpastas (evita que um C:\Program Files mal cadastrado engula tudo).</summary>
    private const int MinDepthToClaimChildren = 3;

    public static int Priority(AppSource source) => source switch
    {
        AppSource.Manual => 0,
        AppSource.Steam => 1,
        AppSource.Epic => 1,
        AppSource.Gog => 1,
        AppSource.MicrosoftStore => 1,
        AppSource.Adobe => 2,
        AppSource.Registry => 2,
        AppSource.StartMenu => 3,
        _ => 9,
    };

    public static IReadOnlyList<AppEntry> Merge(IEnumerable<AppEntry> entries)
    {
        var ordered = entries
            .Select((e, i) => (Entry: e, Index: i))
            .OrderBy(x => Priority(x.Entry.Source))
            .ThenBy(x => x.Index)
            .Select(x => x.Entry);

        var result = new List<AppEntry>();
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var claimedDirs = new List<string>();
        var claimedExes = new HashSet<string>(StringComparer.Ordinal);
        var claimedNames = new HashSet<string>(StringComparer.Ordinal);

        foreach (var entry in ordered)
        {
            if (!keys.Add(entry.Key))
            {
                continue;
            }

            var dir = PathText.Normalize(entry.InstallPath);
            var exe = PathText.Normalize(entry.ExePath);
            var name = NormalizeName(entry.Name);

            if (IsDuplicate(entry, dir, exe, name, claimedDirs, claimedExes, claimedNames))
            {
                continue;
            }

            result.Add(entry);

            if (dir is not null)
            {
                claimedDirs.Add(dir);
            }

            if (exe is not null)
            {
                claimedExes.Add(exe);
            }

            claimedNames.Add(name);
        }

        return result;
    }

    private static bool IsDuplicate(
        AppEntry entry, string? dir, string? exe, string name,
        List<string> claimedDirs, HashSet<string> claimedExes, HashSet<string> claimedNames)
    {
        if (exe is not null && claimedExes.Contains(exe))
        {
            return true;
        }

        if (dir is not null && claimedDirs.Any(c => c == dir || (PathText.Depth(c) >= MinDepthToClaimChildren && PathText.IsSameOrInside(dir, c))))
        {
            return true;
        }

        // Um atalho do Menu Iniciar que aponta para dentro da pasta de algo já listado é o mesmo programa.
        if (exe is not null && entry.Source == AppSource.StartMenu
            && claimedDirs.Any(c => PathText.Depth(c) >= MinDepthToClaimChildren && PathText.IsSameOrInside(exe, c)))
        {
            return true;
        }

        // Mesmo nome vindo do registro duas vezes (64 e 32 bits, máquina e usuário) ou do Menu Iniciar.
        return entry.Source is AppSource.Registry or AppSource.Adobe or AppSource.StartMenu && claimedNames.Contains(name);
    }

    internal static string NormalizeName(string name) =>
        new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
}
