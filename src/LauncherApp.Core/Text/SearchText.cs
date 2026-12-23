using System.Globalization;

namespace LauncherApp.Core.Text;

/// <summary>Busca como as pessoas digitam: maiúsculas e acentos não importam ("aplicacao" acha "Aplicação").</summary>
public static class SearchText
{
    public static bool Contains(string? text, string query) =>
        text is not null
        && CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
}
