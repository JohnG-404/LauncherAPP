using LauncherApp.Core.Models;
using System.Text.RegularExpressions;
using LauncherApp.Core.Text;

namespace LauncherApp.Core.Library;

/// <summary>
/// Junta o que todos os detectores acharam numa lista sem duplicatas.
/// Quando dois detectores apontam para o mesmo programa, fica o de origem mais específica:
/// uma loja (Steam, Epic, GOG, Microsoft Store) ganha do registro, que ganha de uma pasta extra e do Menu Iniciar.
/// </summary>
public static partial class LibraryMerger
{
    /// <summary>Pastas com menos partes que isto não "reivindicam" subpastas (evita que um C:\Program Files mal cadastrado engula tudo).</summary>
    private const int MinDepthToClaimChildren = 3;

    public static int Priority(AppSource source) => source switch
    {
        AppSource.Manual => 0,
        AppSource.Steam => 1,
        AppSource.Epic => 1,
        AppSource.Gog => 1,
        AppSource.Ubisoft or AppSource.EA or AppSource.BattleNet or AppSource.Riot => 1,
        AppSource.MicrosoftStore => 1,
        AppSource.Adobe => 2,
        AppSource.Registry => 2,
        AppSource.Folder => 3,
        AppSource.StartMenu => 4,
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
        var claimedDirs = new List<(string Dir, int Index)>();
        var claimedExes = new Dictionary<string, int>(StringComparer.Ordinal);
        var claimedNames = new Dictionary<string, int>(StringComparer.Ordinal);
        var claimedBaseNames = new Dictionary<string, int>(StringComparer.Ordinal);
        var claimedShortNames = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var entry in ordered)
        {
            if (!keys.Add(entry.Key))
            {
                continue;
            }

            var dir = IsOfficeProgram(entry) ? null : PathText.Normalize(entry.InstallPath);
            var exe = PathText.Normalize(entry.ExePath);
            var name = NormalizeName(entry.Name);
            var baseName = BaseName(entry.Name);

            if (FindDuplicate(entry, dir, exe, name, baseName, claimedDirs, claimedExes, claimedNames, claimedBaseNames, claimedShortNames) is { } existing)
            {
                // O que fica herda ícone e executável do repetido, quando não tem (ex.: MSI sem ícone + atalho com ícone).
                result[existing] = Enrich(result[existing], entry);
                continue;
            }

            var index = result.Count;
            result.Add(entry);

            if (dir is not null)
            {
                claimedDirs.Add((dir, index));
            }

            if (exe is not null)
            {
                claimedExes.TryAdd(exe, index);
            }

            claimedNames.TryAdd(name, index);
            if (baseName.Length > 0)
            {
                claimedBaseNames.TryAdd(baseName, index);
            }

            if (WithoutPublisher(entry) is { } shortName)
            {
                claimedShortNames.TryAdd(shortName, index);
            }
        }

        return result;
    }

    /// <summary>
    /// Nome sem versão nem arquitetura no fim: "aTube Catcher 26.1.2" e "WinRAR 7.20 (64-bit)" viram "atubecatcher" e "winrar".
    /// </summary>
    public static string BaseName(string name)
    {
        var text = ArchTag().Replace(name, " ");
        string previous;
        do
        {
            previous = text;
            text = TrailingVersion().Replace(text, "");
        }
        while (text != previous);

        return NormalizeName(text);
    }

    /// <summary>
    /// Nome de um programa do registro sem o fabricante na frente: "Microsoft OneDrive", da Microsoft Corporation, vira "onedrive".
    /// Só quando o registro não diz o executável: com ele, o atalho já é reconhecido pelo caminho. Null quando não se aplica.
    /// </summary>
    private static string? WithoutPublisher(AppEntry entry)
    {
        var maker = entry.Publisher?.Trim().Split(' ')[0];
        if (entry.Source != AppSource.Registry || entry.ExePath is not null || string.IsNullOrEmpty(maker)
            || !entry.Name.StartsWith(maker + " ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var name = BaseName(entry.Name[maker.Length..]);
        return name.Length >= 4 ? name : null;
    }

    /// <summary>
    /// Word, Excel e os outros programas do Office. Todos ficam na mesma pasta, dentro da do pacote, e mesmo assim são
    /// programas diferentes: a pasta não serve para dizer que um é repetição do outro.
    /// </summary>
    private static bool IsOfficeProgram(AppEntry entry) =>
        entry.Source == AppSource.StartMenu && PathText.Normalize(entry.ExePath) is { } exe && OfficeProgram().IsMatch(exe);

    private static AppEntry Enrich(AppEntry kept, AppEntry duplicate)
    {
        var icon = kept.IconSource ?? duplicate.IconSource ?? duplicate.ExePath;
        if (kept.ExePath is not null || kept.LaunchUri is not null || kept.Kind == AppKind.Component)
        {
            return kept with { IconSource = icon };
        }

        // O comando inteiro: um atalho pode abrir o programa por outro, com argumentos (Update.exe --processStart X.exe).
        return kept with
        {
            IconSource = icon,
            ExePath = duplicate.ExePath,
            LaunchUri = duplicate.LaunchUri,
            WorkingDirectory = kept.WorkingDirectory ?? duplicate.WorkingDirectory,
        };
    }

    private static int? FindDuplicate(
        AppEntry entry, string? dir, string? exe, string name, string baseName,
        List<(string Dir, int Index)> claimedDirs, Dictionary<string, int> claimedExes,
        Dictionary<string, int> claimedNames, Dictionary<string, int> claimedBaseNames, Dictionary<string, int> claimedShortNames)
    {
        if (exe is not null && claimedExes.TryGetValue(exe, out var byExe))
        {
            return byExe;
        }

        if (dir is not null)
        {
            foreach (var (c, index) in claimedDirs)
            {
                if (c == dir || (PathText.Depth(c) >= MinDepthToClaimChildren && PathText.IsSameOrInside(dir, c)))
                {
                    return index;
                }
            }
        }

        // Um atalho do Menu Iniciar que aponta para dentro da pasta de algo já listado é o mesmo programa.
        if (exe is not null && entry.Source == AppSource.StartMenu && !IsOfficeProgram(entry))
        {
            foreach (var (c, index) in claimedDirs)
            {
                if (PathText.Depth(c) >= MinDepthToClaimChildren && PathText.IsSameOrInside(exe, c))
                {
                    return index;
                }
            }
        }

        // Uma pasta extra com o programa de algo já listado (instalado sem dizer a pasta) é o mesmo programa.
        if (dir is not null && entry.Source == AppSource.Folder)
        {
            foreach (var (c, index) in claimedExes)
            {
                if (PathText.IsSameOrInside(c, dir))
                {
                    return index;
                }
            }
        }

        // Mesmo nome vindo do registro duas vezes (64 e 32 bits, máquina e usuário) ou do Menu Iniciar.
        if (entry.Source is AppSource.Registry or AppSource.Adobe or AppSource.StartMenu && claimedNames.TryGetValue(name, out var byName))
        {
            return byName;
        }

        // Atalho "aTube Catcher" para o programa "aTube Catcher 26.1": mesmo nome sem a versão.
        // Só para atalhos: duas versões instaladas (Unity 6000.3 e 6000.5) continuam separadas.
        if (entry.Source == AppSource.StartMenu && baseName.Length >= 3 && claimedBaseNames.TryGetValue(baseName, out var byBase))
        {
            return byBase;
        }

        // Atalho "OneDrive" para o programa "Microsoft OneDrive", da Microsoft.
        if (entry.Source == AppSource.StartMenu && claimedShortNames.TryGetValue(baseName, out var byShort))
        {
            return byShort;
        }

        return null;
    }

    internal static string NormalizeName(string name) =>
        new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    [GeneratedRegex(@"\((?:[^)]*\b(?:64|32)[- ]?bits?|x64|x86|arm64|amd64)\)|\b(?:x64|x86|arm64|amd64|64[- ]bits?|32[- ]bits?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ArchTag();

    [GeneratedRegex(@"\\office\d*\\(winword|excel|powerpnt|outlook|onenote|msaccess|mspub|visio|winproj|lync)\.exe$")]
    private static partial Regex OfficeProgram();

    [GeneratedRegex(@"[\s_-]+(?:v(?:ersion)?\s*)?\d+(?:[._]\d+)*[a-z]?\d*\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingVersion();
}
