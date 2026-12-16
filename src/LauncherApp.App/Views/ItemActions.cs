using System.Windows;
using System.Windows.Controls;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.App.Views.Dialogs;
using LauncherApp.Core.Actions;

namespace LauncherApp.App.Views;

/// <summary>
/// O menu de um item (botão "···" da vitrine e clique direito numa capa) e as ações que pedem confirmação.
/// </summary>
public static class ItemActions
{
    /// <summary>Monta o menu na hora, para refletir favoritos e coleções atuais.</summary>
    public static ContextMenu BuildMenu(AppItemViewModel item, long? fromCollection = null)
    {
        var store = LibraryStore.Instance;
        var menu = new ContextMenu();

        menu.Items.Add(Entry(item.LaunchLabel, () => ActionRunner.Open(item)));
        menu.Items.Add(Entry(LocalizationService.Get("Action_OpenFolder"), () => ActionRunner.OpenFolder(item), item.CanOpenFolder));
        menu.Items.Add(Entry(item.OriginLabel, () => ActionRunner.OpenInOrigin(item), item.CanOpenOrigin));
        menu.Items.Add(new Separator());

        menu.Items.Add(Entry(item.FavoriteLabel, () => _ = store.SetFavoriteAsync(item, !item.IsFavorite)));

        var collections = new MenuItem { Header = LocalizationService.Get("Action_AddToCollection") };
        foreach (var collection in store.Collections)
        {
            var already = collection.Items.Any(i => i.Key == item.Key);
            var id = collection.Id;
            var entry = Entry(collection.Name, () => _ = store.AddToCollectionAsync(id, item), !already);
            entry.IsChecked = already;
            collections.Items.Add(entry);
        }

        if (store.Collections.Count > 0)
        {
            collections.Items.Add(new Separator());
        }

        collections.Items.Add(Entry(LocalizationService.Get("Action_NewCollection"), () => _ = NewCollectionAsync(item)));
        menu.Items.Add(collections);

        if (fromCollection is { } current)
        {
            menu.Items.Add(Entry(LocalizationService.Get("Action_RemoveFromCollection"), () => _ = store.RemoveFromCollectionAsync(current, item)));
        }

        menu.Items.Add(Entry(LocalizationService.Get("Action_Properties"), () => ShowProperties(item)));
        menu.Items.Add(new Separator());

        if (item.Item.Hidden)
        {
            menu.Items.Add(Entry(LocalizationService.Get("Action_Unhide"), () => _ = store.SetHiddenAsync(item.Key, false)));
        }
        else
        {
            menu.Items.Add(Entry(LocalizationService.Get("Action_Hide"), () => Hide(item)));
        }

        if (item.IsManual)
        {
            menu.Items.Add(Entry(LocalizationService.Get("Action_RemoveManual"), () => _ = store.RemoveManualAsync(item)));
        }
        else
        {
            var uninstall = Entry(LocalizationService.Get("Action_Uninstall"), () => _ = ConfirmUninstallAsync(item));
            uninstall.SetResourceReference(Control.ForegroundProperty, "Theme.Danger");
            menu.Items.Add(uninstall);
        }

        return menu;
    }

    /// <summary>Abre o menu embaixo de um botão (o "···" da vitrine).</summary>
    public static void ShowMenu(FrameworkElement anchor, AppItemViewModel item, long? fromCollection = null)
    {
        var menu = BuildMenu(item, fromCollection);
        menu.PlacementTarget = anchor;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    public static async Task NewCollectionAsync(AppItemViewModel? firstItem = null)
    {
        var name = DialogWindow.Prompt(LocalizationService.Get("Collection_NewTitle"), LocalizationService.Get("Collection_NameLabel"));
        if (name is not null)
        {
            await LibraryStore.Instance.CreateCollectionAsync(name, firstItem);
        }
    }

    public static void Hide(AppItemViewModel item)
    {
        _ = LibraryStore.Instance.SetHiddenAsync(item.Key, true);
        LibraryStore.Instance.ShowNotice(LocalizationService.Format("Notice_Hidden", item.Name));
    }

    public static void ShowProperties(AppItemViewModel item)
    {
        var entry = item.Item.Entry;
        var rows = new (string, string?)[]
        {
            (LocalizationService.Get("Col_Name"), item.Name),
            (LocalizationService.Get("Col_Kind"), item.KindLabel),
            (LocalizationService.Get("Col_Source"), item.SourceLabel),
            (LocalizationService.Get("Prop_Publisher"), entry.Publisher),
            (LocalizationService.Get("Prop_Version"), entry.Version),
            (LocalizationService.Get("Col_Size"), entry.SizeBytes is null ? null : item.SizeText),
            (LocalizationService.Get("Col_Installed"), entry.InstalledAt is null ? null : item.InstalledText),
            (LocalizationService.Get("Prop_Folder"), entry.InstallPath),
            (LocalizationService.Get("Prop_Executable"), entry.ExePath),
            (LocalizationService.Get("Prop_Arguments"), item.Item.LaunchArgs),
            (LocalizationService.Get("Prop_Uninstall"), entry.UninstallCommand),
            (LocalizationService.Get("Prop_Id"), entry.Key),
        };
        DialogWindow.Show(LocalizationService.Get("Action_Properties"), DialogWindow.KeyValues(rows), primaryText: null, closeText: LocalizationService.Get("Dialog_Close"));
    }

    /// <summary>
    /// Mostra o que vai rodar antes de desinstalar. O padrão (Enter/Esc) é cancelar.
    /// </summary>
    public static async Task ConfirmUninstallAsync(AppItemViewModel item)
    {
        var entry = item.Item.Entry;
        var command = LaunchPlan.Uninstall(entry);
        string how = entry.UninstallCommand?.StartsWith("appx:", StringComparison.OrdinalIgnoreCase) == true
            ? LocalizationService.Get("Uninstall_ViaStore")
            : command is null
                ? LocalizationService.Format("Uninstall_ViaLauncher", item.OriginName)
                : (command.FileName + " " + command.Arguments).Trim();

        var body = new StackPanel();
        body.Children.Add(DialogWindow.KeyValues(
        [
            (LocalizationService.Get("Col_Name"), item.Name),
            (LocalizationService.Get("Col_Source"), item.SourceLabel),
            (LocalizationService.Get("Col_Size"), entry.SizeBytes is null ? null : item.SizeText),
            (LocalizationService.Get("Prop_Folder"), entry.InstallPath),
            (LocalizationService.Get("Uninstall_Runs"), how),
        ]));
        var warning = new TextBlock
        {
            Text = LocalizationService.Get("Uninstall_Warning"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 14, 0, 0),
        };
        warning.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        body.Children.Add(warning);

        var ok = DialogWindow.Show(
            LocalizationService.Format("Uninstall_Title", item.Name),
            body,
            LocalizationService.Get("Action_UninstallConfirm"),
            danger: true);
        if (ok)
        {
            await ActionRunner.UninstallAsync(item);
        }
    }

    private static MenuItem Entry(string header, Action action, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => action();
        return item;
    }
}
