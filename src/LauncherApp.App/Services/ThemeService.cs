using Wpf.Ui.Appearance;

namespace LauncherApp.App.Services;

public static class ThemeService
{
    public static void Apply(AppTheme theme) =>
        ApplicationThemeManager.Apply(theme == AppTheme.Light ? ApplicationTheme.Light : ApplicationTheme.Dark);
}
