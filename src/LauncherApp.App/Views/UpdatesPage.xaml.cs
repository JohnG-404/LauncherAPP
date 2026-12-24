using System.Windows;
using System.Windows.Controls;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.App.Views.Dialogs;

namespace LauncherApp.App.Views;

/// <summary>Os programas do computador com versão nova no WinGet.</summary>
public partial class UpdatesPage : Page
{
    /// <summary>Quantos nomes cabem na confirmação.</summary>
    private const int NamesShown = 10;

    private readonly UpdatesViewModel _viewModel = new();

    public UpdatesPage()
    {
        InitializeComponent();
        DataContext = _viewModel;
        Loaded += (_, _) => _ = _viewModel.ShowAsync();
    }

    private void OnCheck(object sender, RoutedEventArgs e) => _ = _viewModel.CheckAsync();

    private void OnStop(object sender, RoutedEventArgs e) => _viewModel.Stop();

    private void OnUpdateAll(object sender, RoutedEventArgs e) => Confirm(_viewModel.Pending);

    private void OnUpdate(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: UpdateRow row })
        {
            Confirm([row]);
        }
    }

    private void Confirm(IReadOnlyList<UpdateRow> rows)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var names = rows.Take(NamesShown).Select(r => $"{r.Name} ({r.VersionsText})").ToList();
        if (rows.Count > NamesShown)
        {
            names.Add(LocalizationService.Format("Updates_More", rows.Count - NamesShown));
        }

        var list = new TextBlock { Text = string.Join(Environment.NewLine, names), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) };
        list.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink");
        var note = new TextBlock { Text = LocalizationService.Get("Updates_ConfirmBody"), TextWrapping = TextWrapping.Wrap };
        note.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        var title = rows.Count == 1 ? LocalizationService.Format("Updates_ConfirmOne", rows[0].Name) : LocalizationService.Format("Updates_ConfirmMany", rows.Count);
        if (DialogWindow.Show(title, new StackPanel { Children = { list, note } }, LocalizationService.Get("Updates_Update")))
        {
            _ = _viewModel.UpdateAsync(rows);
        }
    }
}
