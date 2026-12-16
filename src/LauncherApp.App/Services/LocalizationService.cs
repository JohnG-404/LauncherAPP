using System.Globalization;
using System.Windows;

namespace LauncherApp.App.Services;

/// <summary>
/// Troca o dicionário de textos da interface. Os textos usam DynamicResource,
/// então a janela muda de idioma na hora, sem reiniciar.
/// </summary>
public static class LocalizationService
{
    public static readonly IReadOnlyList<string> Supported = ["pt-BR", "en"];

    public static string DefaultLanguage() =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt" ? "pt-BR" : "en";

    public static void Apply(string language)
    {
        if (!Supported.Contains(language))
        {
            language = "en";
        }

        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var current = dictionaries.FirstOrDefault(d => d.Source?.OriginalString.Contains("Resources/Strings.") == true);
        var next = new ResourceDictionary { Source = new Uri($"Resources/Strings.{language}.xaml", UriKind.Relative) };

        if (current is null)
        {
            dictionaries.Add(next);
        }
        else
        {
            dictionaries[dictionaries.IndexOf(current)] = next;
        }

        var culture = CultureInfo.GetCultureInfo(language);
        CultureInfo.CurrentUICulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
    }
}
