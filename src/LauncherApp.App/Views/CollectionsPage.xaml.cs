using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.App.Views.Dialogs;

namespace LauncherApp.App.Views;

/// <summary>Uma estante por coleção. Clique numa capa mostra o menu do item.</summary>
public partial class CollectionsPage : Page
{
    private readonly LibraryStore _store = LibraryStore.Instance;
    private Point _dragStart;
    private CollectionViewModel? _dragged;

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

    private void OnMoveUp(object sender, RoutedEventArgs e) => _ = MoveAsync(sender, -1);

    private void OnMoveDown(object sender, RoutedEventArgs e) => _ = MoveAsync(sender, 1);

    /// <summary>Sobe ou desce uma posição. O foco vai junto, para continuar apertando o mesmo botão.</summary>
    private async Task MoveAsync(object sender, int step)
    {
        if (sender is not FrameworkElement { DataContext: CollectionViewModel collection, Tag: string tag })
        {
            return;
        }

        await _store.MoveCollectionAsync(collection.Id, _store.Collections.IndexOf(collection) + step);
        await Dispatcher.InvokeAsync(
            () =>
            {
                if (CollectionsList.ItemContainerGenerator.ContainerFromItem(collection) is not FrameworkElement container)
                {
                    return;
                }

                // Na ponta da lista o botão usado se desliga: o foco passa para o outro.
                var buttons = Children<Button>(container).Where(b => b.Tag is "Up" or "Down" && b.IsEnabled).ToList();
                (buttons.FirstOrDefault(b => (string)b.Tag == tag) ?? buttons.FirstOrDefault())?.Focus();
                container.BringIntoView();
            },
            DispatcherPriority.Loaded);
    }

    private static IEnumerable<T> Children<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found)
            {
                yield return found;
            }

            foreach (var inner in Children<T>(child))
            {
                yield return inner;
            }
        }
    }

    /// <summary>A alça é pequena: sem prender o mouse, um puxão rápido sai dela antes de o arraste começar.</summary>
    private void OnHandleDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(this);
        ((UIElement)sender).CaptureMouse();
    }

    private void OnHandleUp(object sender, MouseButtonEventArgs e) => ((UIElement)sender).ReleaseMouseCapture();

    private void OnHandleMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || sender is not FrameworkElement { DataContext: CollectionViewModel collection } handle
            || Math.Abs(e.GetPosition(this).Y - _dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        // O que está sendo arrastado fica na página: pelo Windows passa só o nome, sem depender de ele devolver o mesmo objeto.
        _dragged = collection;
        handle.ReleaseMouseCapture();
        try
        {
            DragDrop.DoDragDrop(handle, collection.Name, DragDropEffects.Move);
        }
        finally
        {
            _dragged = null;
        }
    }

    /// <summary>A linha mostra o lugar: acima desta coleção, se a arrastada vem de baixo, ou abaixo dela.</summary>
    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        ScrollNearEdge(e.GetPosition(Scroll).Y);
        if (sender is FrameworkElement { DataContext: CollectionViewModel target } section && _dragged is { } dragged && dragged != target)
        {
            e.Effects = DragDropEffects.Move;
            var up = _store.Collections.IndexOf(dragged) > _store.Collections.IndexOf(target);
            ShowLines(section, above: up, below: !up);
        }
    }

    private void OnDragLeave(object sender, DragEventArgs e) => ShowLines((FrameworkElement)sender, above: false, below: false);

    private void OnDrop(object sender, DragEventArgs e)
    {
        ShowLines((FrameworkElement)sender, above: false, below: false);
        if (sender is FrameworkElement { DataContext: CollectionViewModel target } && _dragged is { } dragged && dragged != target)
        {
            e.Handled = true;
            _ = _store.MoveCollectionAsync(dragged.Id, _store.Collections.IndexOf(target));
        }
    }

    private static void ShowLines(FrameworkElement section, bool above, bool below)
    {
        var children = ((Panel)section).Children;
        children[0].Visibility = above ? Visibility.Visible : Visibility.Hidden;
        children[^1].Visibility = below ? Visibility.Visible : Visibility.Hidden;
    }

    /// <summary>Com uma coleção grande, o destino pode estar fora da tela: perto da borda, a lista rola.</summary>
    private void ScrollNearEdge(double y)
    {
        const double Edge = 48;
        const double Step = 12;
        if (y < Edge)
        {
            Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset - Step);
        }
        else if (y > Scroll.ViewportHeight - Edge)
        {
            Scroll.ScrollToVerticalOffset(Scroll.VerticalOffset + Step);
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
