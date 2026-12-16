using System.Text.RegularExpressions;

namespace LauncherApp.Detection.Icons;

/// <summary>
/// Escolhe o melhor arquivo de logo de um pacote da Microsoft Store.
/// O manifesto declara "Assets\Square44x44Logo.png", mas no disco existem variantes como
/// "Square44x44Logo.targetsize-256_altform-unplated.png". A preferida é a maior sem placa colorida.
/// </summary>
public static partial class StoreLogoPicker
{
    /// <param name="files">Nomes de arquivo (sem pasta) que existem na pasta do logo.</param>
    /// <param name="declared">Nome declarado no manifesto, ex.: "Square44x44Logo.png".</param>
    public static string? Pick(IEnumerable<string> files, string declared)
    {
        var stem = Path.GetFileNameWithoutExtension(declared);
        var ext = Path.GetExtension(declared);
        return files
            .Where(f => f.StartsWith(stem, StringComparison.OrdinalIgnoreCase) && f.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
            .Where(f => f.Length == declared.Length || f[stem.Length] == '.')
            .Select(f => (File: f, Score: Score(f)))
            .OrderByDescending(x => x.Score)
            .Select(x => x.File)
            .FirstOrDefault();
    }

    /// <summary>Maior tamanho primeiro; entre iguais, sem placa ganha; variante para tema claro perde.</summary>
    internal static int Score(string file)
    {
        var lower = file.ToLowerInvariant();
        var size = TargetSize().Match(lower) is { Success: true } t ? int.Parse(t.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)
            : Scale().Match(lower) is { Success: true } s ? 44 * int.Parse(s.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) / 100
            : 44;
        var score = Math.Min(size, 256) * 10;
        if (lower.Contains("altform-unplated", StringComparison.Ordinal))
        {
            score += 5;
        }

        if (lower.Contains("lightunplated", StringComparison.Ordinal) || lower.Contains("contrast-", StringComparison.Ordinal))
        {
            score -= 2000;
        }

        return score;
    }

    [GeneratedRegex(@"targetsize-(\d+)")]
    private static partial Regex TargetSize();

    [GeneratedRegex(@"scale-(\d+)")]
    private static partial Regex Scale();
}
