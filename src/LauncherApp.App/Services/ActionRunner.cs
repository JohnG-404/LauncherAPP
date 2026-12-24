using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using LauncherApp.App.ViewModels;
using LauncherApp.Core.Actions;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.Services;

/// <summary>Executa as ações de um item. As regras (qual comando) ficam em <see cref="LaunchPlan"/>.</summary>
public static class ActionRunner
{
    private const int ErrorElevationRequired = 740;
    private const int ErrorCancelled = 1223;

    /// <returns>False se não abriu; o motivo, se houver, já está na tela.</returns>
    public static bool Open(AppItemViewModel item)
    {
        if (!Run(LaunchPlan.Open(item.Item.Entry, item.Item.LaunchArgs, item.Item.RunAsAdmin), item.Name, out var process))
        {
            return false;
        }

        _ = LibraryStore.Instance.MarkOpenedAsync(item.Key);
        if (item.IsGame)
        {
            MediaService.Instance.GameLaunched(process);
            PlayTracker.Track(item, process);
        }

        return true;
    }

    public static void OpenFolder(AppItemViewModel item)
    {
        // Um executável que mudou de lugar faria o Explorer abrir outra pasta: sem ele, abre a pasta do programa.
        var entry = item.Item.Entry;
        Run(LaunchPlan.OpenFolder(File.Exists(entry.ExePath) || entry.InstallPath is null ? entry : entry with { ExePath = null }), item.Name, out _);
    }

    public static void OpenInOrigin(AppItemViewModel item) => Run(LaunchPlan.OpenInOrigin(item.Item.Entry), item.Name, out _);

    /// <summary>
    /// Dispara o desinstalador oficial e reescaneia quando ele termina. O LauncherAPP nunca apaga pastas.
    /// </summary>
    public static async Task UninstallAsync(AppItemViewModel item)
    {
        var store = LibraryStore.Instance;
        var raw = item.Item.Entry.UninstallCommand;

        // Desinstalado por aqui: sai da lista no primeiro escaneamento em que não aparecer.
        store.ExpectRemoval(item.Key);

        if (raw?.StartsWith("appx:", StringComparison.OrdinalIgnoreCase) == true)
        {
            try
            {
                var error = await StoreUninstaller.RemoveAsync(raw[5..]);
                if (error is not null)
                {
                    store.ShowError(LocalizationService.Format("Notice_UninstallFailed", item.Name, error));
                    return;
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                store.ShowError(LocalizationService.Format("Notice_UninstallFailed", item.Name, ex.Message));
                return;
            }

            await store.RescanAsync();
            return;
        }

        var command = LaunchPlan.Uninstall(item.Item.Entry);
        if (command is null)
        {
            // Epic e itens sem desinstalador: o launcher de origem é quem desinstala.
            if (LaunchPlan.OpenInOrigin(item.Item.Entry) is { } origin)
            {
                Run(origin, item.Name, out _);
                store.PendingRescan = true;
                store.ShowNotice(LocalizationService.Format("Notice_UninstallInLauncher", item.Name, item.OriginName));
            }
            else
            {
                store.ShowNotice(LocalizationService.Format("Notice_NoUninstaller", item.Name));
            }

            return;
        }

        Run(command, item.Name, out var process);
        if (process is null)
        {
            // Link (steam://...) ou nada a esperar: reescaneia quando a janela voltar ao foco.
            store.PendingRescan = true;
            return;
        }

        // Quem desinstala pode ser um launcher que continua aberto (Ubisoft, Riot): a volta à janela também reescaneia.
        store.PendingRescan = true;
        try
        {
            await process.WaitForExitAsync();
        }
        catch (InvalidOperationException)
        {
            // Processo sem handle (já entregue a outro): segue.
        }

        // Muitos desinstaladores (NSIS, Inno) se copiam para a pasta temporária e o processo aberto fecha na hora,
        // antes de desinstalar. Reescaneia de novo quando a janela voltar ao foco, depois que a janela deles fechar,
        // mesmo que isso aconteça com este escaneamento ainda em andamento.
        var scan = store.RescanAsync();
        store.PendingRescan = true;
        await scan;
    }

    /// <param name="process">O processo iniciado, quando dá para acompanhar (um .exe); null para links ou erro.</param>
    /// <returns>False se nada abriu: sem comando, erro ou o usuário recusou o UAC.</returns>
    private static bool Run(ProcessCommand? command, string name, out Process? process)
    {
        process = null;
        LibraryStore.Instance.DismissError(); // nova tentativa: o erro da anterior não vale mais
        if (command is null)
        {
            LibraryStore.Instance.ShowError(LocalizationService.Format("Notice_NothingToRun", name));
            return false;
        }

        var info = new ProcessStartInfo(command.FileName, command.Arguments) { UseShellExecute = command.UseShell || command.Elevate };
        if (command.WorkingDirectory is { } folder && Directory.Exists(folder))
        {
            info.WorkingDirectory = folder;
        }

        if (command.Elevate)
        {
            info.Verb = "runas";
            return TryStart(info, name, out process);
        }

        try
        {
            process = Process.Start(info);
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorElevationRequired)
        {
            info.UseShellExecute = true;
            info.Verb = "runas";
            return TryStart(info, name, out process);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return false; // o usuário recusou o UAC
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            LibraryStore.Instance.ShowError(LocalizationService.Format("Notice_OpenFailed", name, ex.Message));
            return false;
        }
    }

    private static bool TryStart(ProcessStartInfo info, string name, out Process? process)
    {
        process = null;
        try
        {
            process = Process.Start(info);
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return false;
        }
        catch (Win32Exception ex)
        {
            LibraryStore.Instance.ShowError(LocalizationService.Format("Notice_OpenFailed", name, ex.Message));
            return false;
        }
    }
}
