using System.Windows;
using System.Windows.Controls;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.App.Views.Dialogs;

namespace LauncherApp.App.Views;

/// <summary>Uma estante por coleção. Clique numa capa mostra o menu do item.</summary>
public partial class CollectionsPage : Page
{
    private readonly LibraryStore _store = LibraryStore.Instance;

    public CollectionsPage()
    {
        InitializeComponent();
        CollectionsList.ItemsSource = _store.Collections;
        _store.Reloaded += (_, _) => UpdateEmpty();
        UpdateEmpty();
    }

    private void UpdateEmpty() => EmptyText.Visibility = _store.Collections.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void OnNewCollection(object sender, RoutedEventArgs e) => _ = ItemActions.NewCollectionAsync([]);

    private void OnNewAutomatic(object sender, RoutedEventArgs e) => _ = RuleDialog.ShowAsync();

    private void OnRename(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: CollectionViewModel collection })
        {
            return;
        }

        if (collection.IsAutomatic)
        {
            _ = RuleDialog.ShowAsync(collection);
        }
        else if (DialogWindow.Prompt(LocalizationService.Get("Action_Rename"), LocalizationService.Get("Collection_NameLabel"), collection.Name) is { } name)
        {
            _ = _store.RenameCollectionAsync(collection.Id, name);
        }
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: CollectionViewModel collection })
        {
            return;
        }

        var body = new TextBlock { Text = LocalizationService.Get("Collection_DeleteBody"), TextWrapping = TextWrapping.Wrap };
        body.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        if (DialogWindow.Show(LocalizationService.Format("Collection_DeleteTitle", collection.Name), body, LocalizationService.Get("Action_DeleteCollection"), danger: true))
        {
            _ = _store.DeleteCollectionAsync(collection.Id);
        }
    }

    private void OnCoverClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AppItemViewModel item } element)
        {
            ItemActions.ShowMenu(element, item, element.Tag as long?);
        }
    }

    private void OnCoverContextMenu(object sender, ContextMenuEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: AppItemViewModel item } element)
        {
            LibraryPage.OpenContextMenu(element, item, e, element.Tag as long?);
        }
    }
}
