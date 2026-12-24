using LauncherApp.Core.Actions;
using LauncherApp.Core.Text;

namespace LauncherApp.Core.Library;

/// <summary>Um processo aberto na sessão do usuário.</summary>
/// <param name="Started">Null quando o Windows não informa (programa protegido).</param>
/// <param name="HasWindow">Tem janela na tela ou na barra de tarefas; sem ela, está em segundo plano.</param>
public sealed record OpenProgram(int Id, string Path, DateTimeOffset? Started, long MemoryBytes, bool HasWindow);

/// <summary>Um item da biblioteca que está aberto, com todos os processos dele.</summary>
public sealed record RunningItem(LibraryItem Item, IReadOnlyList<OpenProgram> Programs)
{
    public DateTimeOffset? Since => Programs.Min(p => p.Started);

    public long MemoryBytes => Programs.Sum(p => p.MemoryBytes);

    public bool HasWindow => Programs.Any(p => p.HasWindow);
}

/// <summary>De qual item da biblioteca é cada processo aberto.</summary>
public static class RunningItems
{
    /// <summary>C:\Jogos não é a pasta de um programa só; C:\Jogos\X é.</summary>
    private const int MinDepth = 3;

    /// <param name="foldersOf">A pasta e, quando ela é um atalho de sistema, o destino dela.</param>
    /// <param name="shared">Pastas que juntam muitos programas.</param>
    /// <param name="excluded">Pastas de que nada entra: a do Windows e a do próprio app.</param>
    public static IReadOnlyList<RunningItem> Match(
        IEnumerable<LibraryItem> items, IEnumerable<OpenProgram> programs, Func<string, IEnumerable<string>> foldersOf,
        IEnumerable<string> shared, IEnumerable<string> excluded)
    {
        var sharedFolders = shared.Select(PathText.Normalize).ToHashSet();
        var excludedFolders = excluded.Select(PathText.Normalize).OfType<string>().ToList();
        var byExe = new Dictionary<string, LibraryItem>(StringComparer.Ordinal);
        var byFolder = new Dictionary<string, LibraryItem?>(StringComparer.Ordinal);
        foreach (var item in items.Where(i => !i.Missing))
        {
            foreach (var exe in new[] { item.Entry.ExePath, LaunchPlan.Open(item.Entry)?.FileName }.Select(PathText.Normalize).OfType<string>())
            {
                byExe.TryAdd(exe, item);
            }

            if (item.Entry.InstallPath is not { } install)
            {
                continue;
            }

            foreach (var folder in foldersOf(install).Select(PathText.Normalize).OfType<string>().Distinct())
            {
                if (PathText.Depth(folder) >= MinDepth && !sharedFolders.Contains(folder))
                {
                    // A mesma pasta em dois itens não diz de qual deles é o processo.
                    byFolder[folder] = byFolder.ContainsKey(folder) ? null : item;
                }
            }
        }

        return programs
            .Select(p => (Program: p, Path: PathText.Normalize(p.Path)))
            .Where(p => p.Path is not null && !excludedFolders.Any(f => PathText.IsSameOrInside(p.Path, f)))
            .Select(p => (p.Program, Item: byExe.GetValueOrDefault(p.Path!) ?? ByFolder(p.Path!)))
            .Where(p => p.Item is not null)
            .GroupBy(p => p.Item!.Entry.Key)
            .Select(g => new RunningItem(g.First().Item!, g.Select(p => p.Program).ToList()))
            .ToList();

        // Da pasta do processo para cima: a mais próxima ganha, e um jogo dentro da pasta da Steam não vira a Steam.
        LibraryItem? ByFolder(string path)
        {
            for (var folder = PathText.Directory(path); folder is not null; folder = PathText.Directory(folder))
            {
                if (byFolder.TryGetValue(folder, out var item))
                {
                    return item;
                }
            }

            return null;
        }
    }
}
