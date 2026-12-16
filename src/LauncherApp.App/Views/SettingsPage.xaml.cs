using System.Reflection;
using System.Windows.Controls;
using LauncherApp.App.Services;

namespace LauncherApp.App.Views;

public partial class SettingsPage : Page
{
    private readonly bool _ready;

    public SettingsPage()
    {
        InitializeComponent();

        var settings = App.Settings.Current;
        Select(LanguageBox, settings.Language);
        Select(ThemeBox, settings.Theme.ToString());
        VersionRun.Text = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";

        _ready = true;
    }

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || SelectedTag(LanguageBox) is not { } language)
        {
            return;
        }

        LocalizationService.Apply(language);
        App.Settings.Save(App.Settings.Current with { Language = language });
    }

    private void OnThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_ready || SelectedTag(ThemeBox) is not { } tag || !Enum.TryParse<AppTheme>(tag, out var theme))
        {
            return;
        }

        ThemeService.Apply(theme);
        App.Settings.Save(App.Settings.Current with { Theme = theme });
    }

    private static string? SelectedTag(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as string;

    private static void Select(ComboBox box, string tag) =>
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string)i.Tag == tag) ?? box.Items[0];
}
