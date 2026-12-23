using System.Text.RegularExpressions;

namespace LauncherApp.Detection.Registry;

/// <summary>
/// Acha o executável principal na pasta de um programa cujo registro não diz qual é
/// (sem DisplayIcon, comum em instaladores MSI). Serve para o ícone e, quando o nome bate, para abrir.
/// </summary>
public static partial class ExeGuesser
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
        var candidates = exePaths.Where(IsMain).ToList();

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

    /// <summary>Falso para desinstaladores, atualizadores, relatórios de erro e outros que não são o programa.</summary>
    public static bool IsMain(string exePath)
    {
        var stem = Normalize(Stem(exePath));
        return !NotMain.Any(n => stem.Contains(n, StringComparison.Ordinal));
    }

    /// <summary>Como <see cref="IsMain"/>, mas "CrashBandicoot.exe" é o programa principal de "Crash Bandicoot".</summary>
    public static bool IsMainOf(string exePath, string displayName)
    {
        var stem = Normalize(Stem(exePath));
        return IsMain(exePath) || (stem.Length >= 5 && Normalize(displayName).Contains(stem, StringComparison.Ordinal));
    }

    /// <summary>O nome já diz que é um driver ou uma biblioteca: um .exe qualquer na pasta não é um programa para abrir.</summary>
    public static bool IsComponentName(string displayName) => ComponentName().IsMatch(displayName);

    /// <summary>"Driver de vídeo", "Driver 17 for SQL Server", "Graphics Driver"; mas "Driver Booster" é um programa.</summary>
    [GeneratedRegex(@"\b(drivers? (de|do|da|for|\d)|(graphics|audio|display|chipset|network|usb|printer|bluetooth|wi-?fi|lan) drivers?|odbc|physx|redistributable)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ComponentName();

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
