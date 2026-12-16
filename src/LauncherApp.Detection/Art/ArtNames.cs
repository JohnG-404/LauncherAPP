using System.Text.RegularExpressions;

namespace LauncherApp.Detection.Art;

/// <summary>
/// Nomes usados para procurar arte na internet: o nome do app sem versão, arquitetura, idioma e marcas,
/// e o nome curto do fabricante. Também decide se um título encontrado é mesmo o app (para não trazer imagem errada).
/// </summary>
public static partial class ArtNames
{
    /// <summary>"GIMP 3.2.4" vira "GIMP"; "Microsoft 365 - en-us" vira "Microsoft 365"; "Rustup: the Rust toolchain installer" vira "Rustup".</summary>
    public static string Clean(string name)
    {
        var text = Marks().Replace(name, "");
        text = ArchTag().Replace(text, " ");
        text = LocaleTag().Replace(text, " ");
        text = Parenthesis().Replace(text, " ");

        // Subtítulo longo depois de ":" ou " - " é descrição ("Rustup: the Rust toolchain installer");
        // curto faz parte do nome ("Arena Breakout: Infinite").
        text = CutDescription(text, ":");
        text = CutDescription(text, " - ");

        string previous;
        do
        {
            previous = text;
            text = TrailingVersion().Replace(text, "").Trim();
        }
        while (text != previous);

        return Spaces().Replace(text, " ").Trim(' ', '-', '_', '.', ',');
    }

    private static string CutDescription(string text, string separator)
    {
        var cut = text.IndexOf(separator, StringComparison.Ordinal);
        if (cut < 2)
        {
            return text;
        }

        var rest = text[(cut + separator.Length)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return rest.Length >= 3 ? text[..cut] : text;
    }

    /// <summary>"NVIDIA Corporation" vira "NVIDIA"; "Google LLC" vira "Google". Null se não sobrar nada útil.</summary>
    public static string? Publisher(string? publisher)
    {
        if (string.IsNullOrWhiteSpace(publisher))
        {
            return null;
        }

        var text = Marks().Replace(publisher, "");
        text = CompanySuffix().Replace(text, "");
        text = Spaces().Replace(text, " ").Trim(' ', ',', '.', '-');
        return text.Length < 2 ? null : text;
    }

    /// <summary>Só letras e dígitos, minúsculas: "osu!" e "Osu!" viram "osu".</summary>
    public static string Key(string text) => new string(text.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    /// <summary>
    /// O título de uma página (ex.: "Blender (software)", "Osu!") é o mesmo app que o nome procurado.
    /// Ignora o que está entre parênteses e um prefixo de fabricante conhecido (ex.: "Microsoft Edge" e "Edge").
    /// </summary>
    public static bool TitleMatches(string title, string query, string? publisher = null)
    {
        var t = Key(Parenthesis().Replace(title, ""));
        var q = Key(query);
        if (t.Length == 0 || q.Length == 0)
        {
            return false;
        }

        if (t == q)
        {
            return true;
        }

        if (Publisher(publisher) is { } pub)
        {
            var p = Key(pub);
            return (q.StartsWith(p, StringComparison.Ordinal) && q[p.Length..] == t)
                || (t.StartsWith(p, StringComparison.Ordinal) && t[p.Length..] == q);
        }

        return false;
    }

    [GeneratedRegex(@"[®™©]")]
    private static partial Regex Marks();

    [GeneratedRegex(@"\((?:[^)]*\b(?:64|32)[- ]?bits?|x64|x86|arm64|amd64)\)|\b(?:x64|x86|arm64|amd64|64[- ]bits?|32[- ]bits?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ArchTag();

    [GeneratedRegex(@"\s-\s[a-z]{2}-[a-z]{2}\b", RegexOptions.IgnoreCase)]
    private static partial Regex LocaleTag();

    [GeneratedRegex(@"\([^)]*\)|\[[^\]]*\]")]
    private static partial Regex Parenthesis();

    // Só versão com ponto ou com "v"/"version": "Microsoft 365", "Destiny 2" e "Path of Exile 2" ficam inteiros.
    [GeneratedRegex(@"[\s_-]+(?:(?:v|version)\s*\d+(?:[._]\d+)*|\d+(?:[._]\d+)+)[a-z]?\d*\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingVersion();

    [GeneratedRegex(@",?\s+(?:Corporation|Corp\.?|Incorporated|Inc\.?|LLC|L\.L\.C\.|Ltd\.?|Limited|GmbH|S\.?A\.?|Co\.?,?\s*Ltd\.?|Co\.?|Pty|AG|B\.V\.)\b\.?", RegexOptions.IgnoreCase)]
    private static partial Regex CompanySuffix();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
