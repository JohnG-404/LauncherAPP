using LauncherApp.Core.Models;
using LauncherApp.Core.Sources;
using LauncherApp.Core.Text;
using LauncherApp.Detection.Registry;

namespace LauncherApp.Detection.Folders;

/// <summary>
/// Jogos portáteis nas pastas escolhidas pelo usuário: cada subpasta com um programa é um jogo, e um .exe solto na
/// pasta também. Só lê; nunca apaga nem muda nada nelas.
/// </summary>
/// <param name="manualExes">Programas que o usuário já adicionou à mão: não aparecem de novo.</param>
public sealed class FolderAppSource(IReadOnlyList<string> folders, IReadOnlyCollection<string> manualExes) : IAppSource
{
    /// <summary>Até onde procurar o programa dentro da pasta do jogo (ex.: Jogo\Binaries\Win64\jogo.exe).</summary>
    private const int MaxDepth = 3;

    /// <summary>Pastas de instaladores que acompanham o jogo.</summary>
    private static readonly string[] NotGame = ["redist", "directx", "__installer"];

    private readonly HashSet<string> _roots = folders.Select(PathText.Normalize).OfType<string>().ToHashSet(StringComparer.Ordinal);
    private readonly IReadOnlyList<string> _manual = manualExes.Select(PathText.Normalize).OfType<string>().ToList();

    public AppSource Source => AppSource.Folder;

    public bool IsAvailable() => folders.Count > 0;

    public Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default)
    {
        var entries = new List<AppEntry>();
        foreach (var root in folders.Where(Directory.Exists))
        {
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!HoldsChosenFolder(dir) && !IsNotGame(dir) && !HasManual(dir) && FindMain(dir) is { } exe)
                {
                    entries.Add(Entry(dir, Path.GetFileName(dir), dir, exe));
                }
            }

            entries.AddRange(Directory.EnumerateFiles(root, "*.exe")
                .Where(f => ExeGuesser.IsMain(f) && !_manual.Contains(PathText.Normalize(f)))
                .Select(f => Entry(f, Path.GetFileNameWithoutExtension(f), null, f)));
        }

        return Task.FromResult<IReadOnlyList<AppEntry>>(entries);
    }

    private static AppEntry Entry(string id, string name, string? dir, string exe) => new()
    {
        Source = AppSource.Folder,
        SourceId = id,
        Name = name.Replace('_', ' ').Trim(),
        Kind = AppKind.Game,
        InstallPath = dir,
        ExePath = exe,
        IconSource = exe,
        InstalledAt = dir is null ? File.GetCreationTime(exe) : Directory.GetCreationTime(dir),
    };

    /// <summary>Outra pasta escolhida pelo usuário fica aqui dentro: ela é uma pasta de jogos, não um jogo.</summary>
    private bool HoldsChosenFolder(string dir) => PathText.Normalize(dir) is { } d && _roots.Any(r => PathText.IsSameOrInside(r, d));

    private bool HasManual(string dir) => PathText.Normalize(dir) is { } d && _manual.Any(m => PathText.IsSameOrInside(m, d));

    private static bool IsNotGame(string dir) => NotGame.Any(n => Path.GetFileName(dir).Contains(n, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// O programa principal: o mais perto da pasta do jogo, com o nome dela; sem um com o nome, o maior.
    /// </summary>
    private static string? FindMain(string game)
    {
        List<string> level = [game];
        for (var depth = 0; depth <= MaxDepth && level.Count > 0; depth++)
        {
            var exes = level.SelectMany(d => List(d, Directory.EnumerateFiles, "*.exe")).Where(ExeGuesser.IsMain).ToList();
            if (exes.Count > 0)
            {
                return ExeGuesser.Pick(exes, Path.GetFileName(game))?.Path ?? exes.MaxBy(f => new FileInfo(f).Length);
            }

            level = level.SelectMany(d => List(d, Directory.EnumerateDirectories, "*")).Where(d => !IsNotGame(d)).ToList();
        }

        return null;
    }

    /// <summary>Uma subpasta sem permissão não derruba as outras.</summary>
    private static IReadOnlyList<string> List(string dir, Func<string, string, IEnumerable<string>> read, string pattern)
    {
        try
        {
            return read(dir, pattern).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
