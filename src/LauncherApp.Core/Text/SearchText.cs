using System.Globalization;
using System.Text;

namespace LauncherApp.Core.Text;

/// <summary>Busca como as pessoas digitam: maiúsculas e acentos não importam ("aplicacao" acha "Aplicação").</summary>
public static class SearchText
{
    public static bool Contains(string? text, string query) =>
        text is not null
        && CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    /// <summary>Quão bem o nome responde à busca: 0 começa com ela, 1 uma palavra começa, 2 é a abreviação, 3 está no meio, 4 não está no nome.</summary>
    public static int Rank(string name, string query)
    {
        const CompareOptions Loose = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        if (compare.IsPrefix(name, query, Loose))
        {
            return 0;
        }

        for (var i = 1; i < name.Length; i++)
        {
            if (!char.IsLetterOrDigit(name[i - 1]) && char.IsLetterOrDigit(name[i]) && compare.IsPrefix(name[i..], query, Loose))
            {
                return 1;
            }
        }

        return IsAbbreviation(name, query) ? 2 : Contains(name, query) ? 3 : 4;
    }

    /// <summary>Palavras que as abreviações costumam pular: "gw" e "gow" são God of War.</summary>
    private static readonly HashSet<string> SmallWords = ["the", "a", "an", "of", "and", "o", "os", "as", "de", "do", "da", "dos", "das", "e"];

    private static readonly Dictionary<string, string> Romans = new()
    {
        ["ii"] = "2", ["iii"] = "3", ["iv"] = "4", ["v"] = "5", ["vi"] = "6", ["vii"] = "7", ["viii"] = "8", ["ix"] = "9", ["x"] = "10",
    };

    /// <summary>
    /// "rdr2" é Red Dead Redemption 2: a primeira letra de cada palavra, desde a primeira, com os números inteiros. Pode
    /// parar antes da última palavra, e um número romano vale também como algarismo ("gta5" é Grand Theft Auto V).
    /// </summary>
    public static bool IsAbbreviation(string? name, string query)
    {
        var letters = string.Concat(Words(query));
        return name is not null && letters.Length >= 2 && Abbreviates(Words(name), 0, letters, 0);
    }

    private static bool Abbreviates(IReadOnlyList<string> words, int used, string rest, int index)
    {
        if (rest.Length == 0)
        {
            return used >= 2;
        }

        if (index == words.Count)
        {
            return false;
        }

        var word = words[index];
        return (SmallWords.Contains(word) && Abbreviates(words, used, rest, index + 1))
            || Takes(char.IsDigit(word[0]) ? word : word[..1])
            || (Romans.TryGetValue(word, out var number) && (Takes(word) || Takes(number)));

        bool Takes(string part) => rest.StartsWith(part, StringComparison.Ordinal) && Abbreviates(words, used + 1, rest[part.Length..], index + 1);
    }

    /// <summary>As palavras em minúsculas e sem acento. O apóstrofo não separa: "Baldur's" é uma só.</summary>
    internal static List<string> Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormD) + " ")
        {
            if (char.IsLetterOrDigit(c))
            {
                word.Append(char.ToLowerInvariant(c));
            }
            else if (c is not ('\'' or '’') && CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }

        return words;
    }
}
