using System.Globalization;

namespace LauncherApp.Core.Text;

/// <summary>Busca como as pessoas digitam: maiúsculas e acentos não importam ("aplicacao" acha "Aplicação").</summary>
public static class SearchText
{
    public static bool Contains(string? text, string query) =>
        text is not null
        && CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    /// <summary>Quão bem o nome responde à busca: 0 começa com ela, 1 uma palavra começa, 2 está no meio, 3 não está no nome.</summary>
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

        return Contains(name, query) ? 2 : 3;
    }
}
