using System.IO;
using System.Windows;
using System.Windows.Controls;
using LauncherApp.App.Services;
using LauncherApp.App.ViewModels;
using LauncherApp.App.Views.Dialogs;
using LauncherApp.Core;
using LauncherApp.Data;
using Microsoft.Data.Sqlite;
using Microsoft.Win32;

namespace LauncherApp.App.Views;

/// <summary>Backup, restauração e limpeza de arquivos sem uso.</summary>
public partial class SettingsPage
{
    private async void OnBackup(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Filter = LocalizationService.Get("Backup_Filter") + "|*.zip",
            FileName = $"LauncherAPP-backup-{DateTime.Now:yyyy-MM-dd}.zip",
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        BackupButton.IsEnabled = false;
        try
        {
            await Task.Run(() => CreateBackup(dialog.FileName));
            _store.ShowNotice(LocalizationService.Format("Backup_Done", dialog.FileName));
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            _store.ShowError(LocalizationService.Format("Backup_Failed", ex.Message));
        }
        finally
        {
            BackupButton.IsEnabled = true;
        }
    }

    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = LocalizationService.Get("Backup_Filter") + "|*.zip" };
        var automatic = AutoBackup.FolderIn(AppPaths.DataDir);
        if (Directory.Exists(automatic))
        {
            dialog.InitialDirectory = automatic;
        }

        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
        {
            return;
        }

        RestoreButton.IsEnabled = false;
        try
        {
            var file = dialog.FileName;
            var info = await Task.Run(() => LibraryBackup.Read(file));
            if (!Confirm("Restore_Title", LocalizationService.Format("Restore_Body", info.CreatedAt.LocalDateTime.ToString("g"), info.Items), "Restore_Confirm"))
            {
                return;
            }

            await Task.Run(() =>
            {
                var folder = AutoBackup.FolderIn(AppPaths.DataDir);
                Directory.CreateDirectory(folder);
                CreateBackup(Path.Combine(folder, $"antes-de-restaurar-{DateTime.Now:yyyy-MM-dd-HHmmss}.zip"));
                new LibraryBackup(AppPaths.DataDir).Stage(file);
            });
            App.Restart();
        }
        catch (BackupException ex)
        {
            _store.ShowError(LocalizationService.Get("Restore_" + ex.Problem));
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            _store.ShowError(LocalizationService.Format("Restore_Failed", ex.Message));
        }
        finally
        {
            RestoreButton.IsEnabled = true;
        }
    }

    private async void OnClean(object sender, RoutedEventArgs e)
    {
        CleanButton.IsEnabled = false;
        try
        {
            if (await _store.FindUnusedFilesAsync() is not { } unused)
            {
                _store.ShowNotice(LocalizationService.Get("Clean_Busy"));
            }
            else if (unused.Files.Count == 0)
            {
                _store.ShowNotice(LocalizationService.Get("Clean_Nothing"));
            }
            else if (Confirm("Clean_Title", LocalizationService.Format("Clean_Body", unused.Files.Count, AppItemViewModel.FormatSize(unused.Bytes)), "Clean_Confirm"))
            {
                var freed = await _store.DeleteUnusedFilesAsync(unused);
                _store.ShowNotice(LocalizationService.Format("Clean_Done", AppItemViewModel.FormatSize(freed)));
            }
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            _store.ShowError(LocalizationService.Format("Status_Error", ex.Message));
        }
        finally
        {
            CleanButton.IsEnabled = true;
        }
    }

    private static void CreateBackup(string file) => new LibraryBackup(AppPaths.DataDir).Create(file, Updater.Current.ToString(3), DateTimeOffset.Now);

    private static bool Confirm(string title, string text, string confirm)
    {
        var body = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        body.SetResourceReference(TextBlock.ForegroundProperty, "Theme.Ink2");
        return DialogWindow.Show(LocalizationService.Get(title), body, LocalizationService.Get(confirm));
    }

    private static bool IsFileError(Exception ex) => ex is IOException or UnauthorizedAccessException or SqliteException;
}
