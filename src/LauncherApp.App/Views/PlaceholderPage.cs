using System.Windows;
using System.Windows.Controls;

namespace LauncherApp.App.Views;

/// <summary>
/// Página provisória da Fase 0: título e um aviso de estado vazio.
/// As telas reais da biblioteca substituem estas na Fase 1.
/// </summary>
public abstract class PlaceholderPage : Page
{
    protected PlaceholderPage(string titleKey, string messageKey)
    {
        var title = new TextBlock { FontSize = 28, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) };
        title.SetResourceReference(TextBlock.TextProperty, titleKey);
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");

        var message = new TextBlock { FontSize = 14, TextWrapping = TextWrapping.Wrap, MaxWidth = 640, HorizontalAlignment = HorizontalAlignment.Left };
        message.SetResourceReference(TextBlock.TextProperty, messageKey);
        message.SetResourceReference(TextBlock.ForegroundProperty, "TextFillColorSecondaryBrush");

        Content = new StackPanel { Margin = new Thickness(32, 24, 32, 24), Children = { title, message } };
    }
}

public sealed class AllAppsPage() : PlaceholderPage("Nav_All", "Empty_Library");

public sealed class GamesPage() : PlaceholderPage("Nav_Games", "Empty_Games");

public sealed class ProgramsPage() : PlaceholderPage("Nav_Apps", "Empty_Apps");

public sealed class FavoritesPage() : PlaceholderPage("Nav_Favorites", "Empty_Favorites");
