using System.IO;
using System.Windows;
using System.Windows.Controls;
using LauncherApp.App.Services;
using LauncherApp.Core.Models;
using LauncherApp.Detection.Windows;
using Microsoft.Win32;

namespace LauncherApp.App.Views.Dialogs;

/// <summary>"Adicionar manualmente": escolhe um .exe ou atalho, dá nome, tipo, coleção e argumentos.</summary>
public static class AddManualDialog
{
    public static async Task ShowAsync()
    {
        var store = LibraryStore.Instance;
        string? exe = null;
        string? folder = null;

        var pathText = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        pathText.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        pathText.Text = LocalizationService.Get("Manual_NoFile");

        var nameBox = new Wpf.Ui.Controls.TextBox();
        var kindBox = new ComboBox { Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
        kindBox.Items.Add(new ComboBoxItem { Content = LocalizationService.Get("Kind_App"), Tag = AppKind.App });
        kindBox.Items.Add(new ComboBoxItem { Content = LocalizationService.Get("Kind_Game"), Tag = AppKind.Game });
        kindBox.SelectedIndex = 0;

        var collectionBox = new ComboBox { Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
        collectionBox.Items.Add(new ComboBoxItem { Content = LocalizationService.Get("Manual_NoCollection"), Tag = null });
        foreach (var c in store.Collections.Where(c => !c.IsAutomatic))
        {
            collectionBox.Items.Add(new ComboBoxItem { Content = c.Name, Tag = c.Id });
        }

        collectionBox.SelectedIndex = 0;
        var argsBox = new Wpf.Ui.Controls.TextBox { Name = "ManualArguments" };
        var filledArgs = "";

        var pick = new Wpf.Ui.Controls.Button { Name = "ManualPick", Content = LocalizationService.Get("Manual_Pick"), Icon = new Wpf.Ui.Controls.SymbolIcon(Wpf.Ui.Controls.SymbolRegular.FolderOpen24) };
        pick.Click += (_, _) =>
        {
            var dialog = new OpenFileDialog
            {
                Filter = LocalizationService.Get("Manual_Filter") + "|*.exe;*.lnk;*.bat;*.cmd",
                CheckFileExists = true,
                DereferenceLinks = false, // o próprio .lnk, para ler também os argumentos e a pasta dele
            };
            if (dialog.ShowDialog(Application.Current.MainWindow) != true)
            {
                return;
            }

            var picked = dialog.FileName;
            var target = picked.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutResolver.Resolve(picked) : null;
            var chosen = target?.Path ?? picked;

            exe = chosen;
            folder = target?.WorkingDirectory;
            pathText.Text = chosen;

            // Os argumentos do atalho; o que o usuário já escreveu fica.
            if (string.IsNullOrWhiteSpace(argsBox.Text) || argsBox.Text == filledArgs)
            {
                filledArgs = target?.Arguments ?? "";
                argsBox.Text = filledArgs;
            }

            if (string.IsNullOrWhiteSpace(nameBox.Text))
            {
                // Com argumentos o nome do programa não diz o que abre ("Google Chrome"); o do atalho diz.
                nameBox.Text = target?.Arguments is null && File.Exists(chosen)
                    ? ShortcutResolver.FriendlyName(chosen)
                    : Path.GetFileNameWithoutExtension(picked);
            }
        };

        System.Windows.Automation.AutomationProperties.SetName(nameBox, LocalizationService.Get("Col_Name"));
        System.Windows.Automation.AutomationProperties.SetName(kindBox, LocalizationService.Get("Col_Kind"));
        System.Windows.Automation.AutomationProperties.SetName(collectionBox, LocalizationService.Get("Manual_Collection"));
        System.Windows.Automation.AutomationProperties.SetName(argsBox, LocalizationService.Get("Prop_Arguments"));

        var body = new StackPanel
        {
            Children =
            {
                pick,
                pathText,
                Label("Col_Name"),
                nameBox,
                Label("Col_Kind"),
                kindBox,
                Label("Manual_Collection"),
                collectionBox,
                Label("Prop_Arguments"),
                argsBox,
            },
        };

        var ok = DialogWindow.Show(
            LocalizationService.Get("Action_AddManual"),
            body,
            LocalizationService.Get("Manual_Add"),
            canConfirm: () => exe is not null && !string.IsNullOrWhiteSpace(nameBox.Text));
        if (!ok || exe is null)
        {
            return;
        }

        var args = string.IsNullOrWhiteSpace(argsBox.Text) ? null : argsBox.Text.Trim();
        var entry = new AppEntry
        {
            Source = AppSource.Manual,
            SourceId = AppKeys.ManualId(exe, args),
            Name = nameBox.Text.Trim(),
            Kind = (AppKind)((ComboBoxItem)kindBox.SelectedItem).Tag,
            InstallPath = Path.GetDirectoryName(exe),
            ExePath = exe,
            WorkingDirectory = folder,
            IconSource = exe,
            InstalledAt = DateTimeOffset.Now,
        };
        await store.AddManualAsync(entry, args, ((ComboBoxItem)collectionBox.SelectedItem).Tag as long?);
        store.ShowNotice(LocalizationService.Format("Notice_Added", entry.Name));
    }

    private static TextBlock Label(string key)
    {
        var label = new TextBlock { Text = LocalizationService.Get(key), Margin = new Thickness(0, 14, 0, 6) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        return label;
    }
}
