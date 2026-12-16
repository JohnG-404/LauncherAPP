namespace LauncherApp.Detection.Registry;

/// <summary>
/// Acha o executável principal na pasta de um programa cujo registro não diz qual é
/// (sem DisplayIcon, comum em instaladores MSI). Serve para o ícone e, quando o nome bate, para abrir.
/// </summary>
public static class ExeGuesser
{
    private static readonly string[] NotMain =
    [
        "unins", "uninst", "setup", "install", "update", "crash", "report", "helper", "elevat", "service", "notif", "repair", "vcredist", "dxsetup",
    ];

    /// <param name="exePaths">Caminhos de .exe encontrados na pasta.</param>
    /// <returns>O executável escolhido e se o nome dele bate com o do programa.</returns>
    public static (string Path, bool NameMatches)? Pick(IEnumerable<string> exePaths, string displayName)
    {
        var name = Normalize(displayName);
        var candidates = exePaths
            .Where(p => !NotMain.Any(n => Normalize(Stem(p)).Contains(n, StringComparison.Ordinal)))
            .ToList();

        var matching = candidates
            .Select(p => (Path: p, Stem: Normalize(Stem(p))))
            .Where(x => x.Stem.Length >= 3 && (name.Contains(x.Stem, StringComparison.Ordinal) || x.Stem.Contains(name, StringComparison.Ordinal)))
            .OrderByDescending(x => x.Stem == name)
            .ThenByDescending(x => x.Stem.Length)
            .FirstOrDefault();
        if (matching.Path is not null)
        {
            return (matching.Path, true);
        }

        return candidates.Count == 1 ? (candidates[0], false) : null;
    }

    /// <summary>Nome do arquivo sem extensão, aceitando "\" e "/" (os testes rodam fora do Windows).</summary>
    private static string Stem(string path)
    {
        var file = path[(path.LastIndexOfAny(['\\', '/']) + 1)..];
        var dot = file.LastIndexOf('.');
        return dot > 0 ? file[..dot] : file;
    }

    private static string Normalize(string text) =>
        new string(text.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
}
