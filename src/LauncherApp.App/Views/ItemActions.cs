using System.Windows;
using System.Windows.Controls;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.App.Views.Dialogs;
using LauncherApp.Core.Actions;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.App.Views;

/// <summary>
/// O menu de um item (botão "···" da vitrine e clique direito numa capa) e as ações que pedem confirmação.
/// </summary>
public static class ItemActions
{
    /// <summary>Monta o menu na hora, para refletir favoritos e coleções atuais.</summary>
    /// <param name="select">Começa a seleção de vários itens por este; null onde ela não existe.</param>
    public static ContextMenu BuildMenu(AppItemViewModel item, long? fromCollection = null, Action? select = null)
    {
        var store = LibraryStore.Instance;
        var menu = new ContextMenu();
        Enlarge(menu);

        menu.Items.Add(Entry(item.LaunchLabel, () => ActionRunner.Open(item), item.CanOpen));
        if (item.CanPlayOtimizador)
        {
            menu.Items.Add(Entry(LocalizationService.Get("Action_PlayOtimizador"), () => _ = OtimizadorLink.Instance.PlayAsync(item)));
        }

        menu.Items.Add(Entry(LocalizationService.Get("Action_OpenFolder"), () => ActionRunner.OpenFolder(item), item.CanOpenFolder));
        if (item.CanOpenOrigin)
        {
            menu.Items.Add(Entry(item.OriginLabel, () => ActionRunner.OpenInOrigin(item)));
        }

        menu.Items.Add(new Separator());

        menu.Items.Add(Entry(item.FavoriteLabel, () => _ = store.SetFavoriteAsync(item, !item.IsFavorite)));

        var collections = new MenuItem { Header = LocalizationService.Get("Action_AddToCollection") };
        AddCollections(collections, [item], collection => _ = store.AddToCollectionAsync(collection.Id, [item.Key]), () => _ = NewCollectionAsync([item]));
        menu.Items.Add(collections);

        if (fromCollection is { } current)
        {
            menu.Items.Add(Entry(LocalizationService.Get("Action_RemoveFromCollection"), () => _ = store.RemoveFromCollectionAsync(current, [item.Key])));
        }

        if (item.Item.IsRecent && App.Settings.Current.ShowRecents)
        {
            menu.Items.Add(Entry(LocalizationService.Get("Action_RemoveRecent"), () => _ = RemoveFromRecentsAsync(item)));
        }

        if (select is not null)
        {
            menu.Items.Add(Entry(LocalizationService.Get("Action_SelectMany"), select));
        }

        if (item.IsGame)
        {
            menu.Items.Add(BuildStatusMenu(item));
        }

        menu.Items.Add(BuildCustomizeMenu(item));
        menu.Items.Add(Entry(LocalizationService.Get("Action_Shortcut"), () => CreateShortcut(item), LaunchPlan.Open(item.Item.Entry) is not null));
        if (item.IsGame)
        {
            menu.Items.Add(Entry(LocalizationService.Get("Action_History"), () => _ = HistoryDialog.ShowAsync(item)));
        }

        menu.Items.Add(Entry(LocalizationService.Get("Action_Properties"), () => ShowProperties(item)));
        menu.Items.Add(new Separator());

        if (item.Item.Hidden)
        {
            menu.Items.Add(Entry(LocalizationService.Get("Action_Unhide"), () => _ = store.SetHiddenAsync(item.Key, false)));
        }
        else
        {
            menu.Items.Add(Entry(LocalizationService.Get("Action_Hide"), () => _ = HideAsync(item)));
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

    /// <summary>Submenu "Situação": a troca rápida, e o diálogo com a nota e as anotações.</summary>
    private static MenuItem BuildStatusMenu(AppItemViewModel item)
    {
        var sub = new MenuItem { Header = LocalizationService.Get("Status_Menu") };
        AddStatuses(sub, [item], status => _ = LibraryStore.Instance.SetStatusAsync([item.Key], status));
        sub.Items.Add(new Separator());
        sub.Items.Add(Entry(LocalizationService.Get("Review_Action"), () => _ = ReviewDialog.ShowAsync(item)));
        return sub;
    }

    /// <summary>Uma opção por situação, marcada quando é a de todos estes jogos.</summary>
    public static void AddStatuses(ItemsControl menu, IReadOnlyList<AppItemViewModel> items, Action<GameStatus?> set)
    {
        foreach (var status in Enum.GetValues<GameStatus>().Cast<GameStatus?>().Append(null))
        {
            var entry = Entry(LocalizationService.Get("Status_" + (status?.ToString() ?? "None")), () => set(status));
            entry.IsChecked = items.All(i => i.Item.Status == status);
            menu.Items.Add(entry);
        }
    }

    /// <summary>Uma opção por coleção, marcada quando todos estes itens já estão nela, e a de criar outra.</summary>
    public static void AddCollections(ItemsControl menu, IReadOnlyList<AppItemViewModel> items, Action<CollectionViewModel> add, Action create)
    {
        foreach (var collection in LibraryStore.Instance.Collections.Where(c => !c.IsAutomatic))
        {
            var already = items.All(collection.Items.Contains);
            var entry = Entry(collection.Name, () => add(collection), !already);
            entry.IsChecked = already;
            menu.Items.Add(entry);
        }

        if (menu.Items.Count > 0)
        {
            menu.Items.Add(new Separator());
        }

        menu.Items.Add(Entry(LocalizationService.Get("Action_NewCollection"), create));
    }

    /// <summary>Um menu é uma janela à parte: no modo controle ele não cresce junto com a tela.</summary>
    public static void Enlarge(ContextMenu menu)
    {
        if (ControllerMode.IsOn)
        {
            menu.LayoutTransform = new System.Windows.Media.ScaleTransform(ControllerMode.Scale, ControllerMode.Scale);
        }
    }

    /// <summary>Submenu "Personalizar": nome, ícone, capa e executar como administrador.</summary>
    private static MenuItem BuildCustomizeMenu(AppItemViewModel item)
    {
        var store = LibraryStore.Instance;
        var sub = new MenuItem { Header = LocalizationService.Get("Action_CustomizeItem") };
        sub.Items.Add(Entry(LocalizationService.Get("Action_Rename"), () => Rename(item)));
        sub.Items.Add(Entry(LocalizationService.Get("Action_ChangeIcon"), () => _ = ChangeIconAsync(item)));
        sub.Items.Add(Entry(LocalizationService.Get("Action_ResetIcon"), () => _ = store.SetCustomIconAsync(item, null), item.Item.CustomIcon is not null));
        sub.Items.Add(Entry(LocalizationService.Get("Action_FindWebIcon"), () => _ = store.RefetchIconAsync(item)));
        sub.Items.Add(Entry(LocalizationService.Get("Action_ResetWebIcon"), () => _ = store.ResetWebIconAsync(item), !string.IsNullOrEmpty(item.Item.WebIcon)));
        sub.Items.Add(new Separator());
        sub.Items.Add(Entry(LocalizationService.Get("Action_ChangeCover"), () => _ = ChangeCoverAsync(item)));
        sub.Items.Add(Entry(LocalizationService.Get("Action_FindCover"), () => _ = store.RefetchCoverAsync(item)));
        sub.Items.Add(Entry(LocalizationService.Get("Action_RemoveCover"), () => _ = store.RemoveCoverAsync(item.Key), item.Cover is not null));
        sub.Items.Add(new Separator());
        var admin = Entry(LocalizationService.Get("Action_RunAsAdmin"), () => _ = store.SetRunAsAdminAsync(item, !item.Item.RunAsAdmin), item.CanElevate);
        admin.IsCheckable = true;
        admin.IsChecked = item.Item.RunAsAdmin;
        if (!item.CanElevate)
        {
            admin.ToolTip = LocalizationService.Get("Action_RunAsAdminNo");
            ToolTipService.SetShowOnDisabled(admin, true);
        }

        sub.Items.Add(admin);
        var arguments = Entry(LocalizationService.Get("Action_LaunchArgs"), () => EditLaunchArgs(item), item.CanTakeArguments);
        if (!item.CanTakeArguments)
        {
            arguments.ToolTip = LocalizationService.Get("LaunchArgs_No");
            ToolTipService.SetShowOnDisabled(arguments, true);
        }

        sub.Items.Add(arguments);
        sub.Items.Add(new Separator());

        // Trocar para o tipo que a detecção já deu volta ao automático.
        AppKind[] others = item.Item.Kind switch
        {
            AppKind.Game => [AppKind.App],
            AppKind.App => [AppKind.Game, AppKind.Component],
            _ => [AppKind.App, AppKind.Game],
        };
        foreach (var other in others)
        {
            sub.Items.Add(Entry(LocalizationService.Get("Action_MarkAs" + other), () => _ = store.SetKindAsync(item, other == item.Item.Entry.Kind ? null : other)));
        }

        return sub;
    }

    private static void EditLaunchArgs(AppItemViewModel item)
    {
        var args = DialogWindow.Prompt(LocalizationService.Get("Action_LaunchArgs"), LocalizationService.Get(item.CanElevate ? "LaunchArgs_Label" : "LaunchArgs_SteamLabel"), item.Item.LaunchArgs ?? "", allowEmpty: true);
        if (args is not null)
        {
            _ = LibraryStore.Instance.SetLaunchArgsAsync(item, args);
        }
    }

    public static void Rename(AppItemViewModel item)
    {
        var name = DialogWindow.Prompt(LocalizationService.Get("Action_Rename"), LocalizationService.Format("Rename_Label", item.Item.Entry.Name), item.Name);
        if (name is not null)
        {
            // Vazio ou igual ao detectado volta ao nome original.
            _ = LibraryStore.Instance.RenameAsync(item, name.Trim() == item.Item.Entry.Name ? null : name);
        }
    }

    private static async Task ChangeIconAsync(AppItemViewModel item)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = LocalizationService.Get("Action_ChangeIcon"),
            Filter = LocalizationService.Get("Icon_Filter") + "|*.exe;*.ico;*.png;*.jpg;*.jpeg;*.dll",
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        // Fora da thread da interface: um .exe grande ou num disco lento prenderia a janela.
        var file = dialog.FileName;
        var png = await Task.Run(() => new LauncherApp.Detection.Windows.IconCache(LauncherApp.Detection.Windows.IconCache.DefaultDir).GetOrCreate(file));
        if (png is null)
        {
            LibraryStore.Instance.ShowError(LocalizationService.Get("Notice_IconFailed"));
            return;
        }

        await LibraryStore.Instance.SetCustomIconAsync(item, png);
    }

    private static async Task ChangeCoverAsync(AppItemViewModel item)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = LocalizationService.Get("Action_ChangeCover"),
            Filter = LocalizationService.Get("Mine_Filter") + "|*.png;*.jpg;*.jpeg;*.webp;*.bmp",
        };
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        try
        {
            var (file, key) = (dialog.FileName, item.Key);
            var cover = await Task.Run(() => CoverService.Import(file, key));
            await LibraryStore.Instance.SetCoverAsync(key, cover);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            LibraryStore.Instance.ShowError(LocalizationService.Format("Mine_CopyFailed", ex.Message));
        }
    }

    public static void CreateShortcut(AppItemViewModel item)
    {
        var entry = item.Item.Entry;
        if (LaunchPlan.Open(entry, item.Item.LaunchArgs) is not { } command)
        {
            return;
        }

        // O atalho de um jogo passa pelo app, para contar o tempo. O de um aplicativo abre direto, sem depender dele.
        if (item.IsGame && Environment.ProcessPath is { } app)
        {
            command = new ProcessCommand(app, OpenRequests.ArgumentFor(item.Key));
        }

        var icon = ShellIcons.For(item.Item);
        try
        {
            LauncherApp.Detection.Windows.DesktopShortcut.Create(item.Name, command.FileName, command.Arguments, icon, command.WorkingDirectory ?? entry.InstallPath);
            LibraryStore.Instance.ShowNotice(LocalizationService.Format("Notice_ShortcutCreated", item.Name));
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            LibraryStore.Instance.ShowError(LocalizationService.Format("Notice_ShortcutFailed", ex.Message));
        }
    }

    /// <summary>Abre o menu embaixo de um botão (o "···" da vitrine).</summary>
    public static void ShowMenu(FrameworkElement anchor, AppItemViewModel item, long? fromCollection = null, Action? select = null) =>
        ShowMenu(anchor, BuildMenu(item, fromCollection, select));

    public static void ShowMenu(FrameworkElement anchor, ContextMenu menu)
    {
        menu.PlacementTarget = anchor;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    /// <returns>False se o usuário desistiu.</returns>
    public static async Task<bool> NewCollectionAsync(IReadOnlyList<AppItemViewModel> items)
    {
        var name = DialogWindow.Prompt(LocalizationService.Get("Collection_NewTitle"), LocalizationService.Get("Collection_NameLabel"));
        if (name is null)
        {
            return false;
        }

        await LibraryStore.Instance.CreateCollectionAsync(name, items.Select(i => i.Key).ToList());
        return true;
    }

    /// <summary>Uma mudança em vários itens de uma vez, com "Desfazer" no aviso.</summary>
    /// <param name="set">Recebe as chaves e se é para aplicar (true) ou desfazer (false).</param>
    public static Task ChangeManyAsync(IReadOnlyList<AppItemViewModel> items, string notice, Func<IReadOnlyCollection<string>, bool, Task> set)
    {
        var keys = items.Select(i => i.Key).ToList();
        LibraryStore.Instance.ShowNotice(notice, LocalizationService.Get("Action_Undo"), () => _ = set(keys, false));
        return set(keys, true);
    }

    public static Task HideAsync(AppItemViewModel item)
    {
        var store = LibraryStore.Instance;
        var key = item.Key;
        store.ShowNotice(
            LocalizationService.Format("Notice_Hidden", item.Name),
            LocalizationService.Get("Action_Undo"),
            () => _ = store.SetHiddenAsync(key, false));
        return store.SetHiddenAsync(key, true);
    }

    private static Task RemoveFromRecentsAsync(AppItemViewModel item)
    {
        var store = LibraryStore.Instance;
        var (key, before) = (item.Key, item.Item.RemovedFromRecentsAt);
        store.ShowNotice(
            LocalizationService.Format("Notice_RecentRemoved", item.Name),
            LocalizationService.Get("Action_Undo"),
            () => _ = store.SetRemovedFromRecentsAsync(key, before));
        return store.SetRemovedFromRecentsAsync(key, DateTimeOffset.Now);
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
            (LocalizationService.Get("Col_Size"), item.Item.SizeBytes is null ? null : item.SizeText),
            (LocalizationService.Get("Col_Installed"), entry.InstalledAt is null ? null : item.InstalledText),
            (LocalizationService.Get("Prop_Folder"), entry.InstallPath),
            (LocalizationService.Get("Prop_Executable"), entry.ExePath),
            (LocalizationService.Get("Prop_Arguments"), item.Item.LaunchArgs),
            (LocalizationService.Get("Prop_PlayTime"), item.Item.PlayTime > TimeSpan.Zero ? AppItemViewModel.FormatDuration(item.Item.PlayTime) : null),
            (LocalizationService.Get("Prop_LastPlayed"), item.Item.LastPlayed?.LocalDateTime.ToString("g")),
            (LocalizationService.Get("Col_Fps"), item.FpsText is { } fps ? $"{fps}. {item.FpsWhen}" : null),
            (LocalizationService.Get("Status_Menu"), item.IsGame && item.Item.Status is not null ? item.StatusText : null),
            (LocalizationService.Get("Review_Rating"), item.IsGame && item.Item.Rating is not null ? item.RatingText : null),
            (LocalizationService.Get("Review_Notes"), item.Notes),
            (LocalizationService.Get("Prop_RunAsAdmin"), item.Item.RunAsAdmin ? LocalizationService.Get("Yes") : null),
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
        if (entry.Source == AppSource.Folder)
        {
            // Portátil: não há desinstalador, e o app não apaga pastas. Mostra onde ele está.
            LibraryStore.Instance.ShowNotice(
                LocalizationService.Format("Notice_NoUninstallerFolder", item.Name), LocalizationService.Get("Action_OpenFolder"), () => ActionRunner.OpenFolder(item));
            return;
        }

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
            (LocalizationService.Get("Col_Size"), item.Item.SizeBytes is null ? null : item.SizeText),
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

    public static MenuItem Entry(string header, Action action, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => action();
        return item;
    }
}
