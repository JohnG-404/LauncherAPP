using System.Diagnostics;
using LauncherApp.App.ViewModels;
using LauncherApp.Core.Text;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.Services;

/// <summary>
/// Mede o tempo de uso dos jogos abertos pelo app. Jogos de launcher (steam://, uplay://...) não devolvem
/// o processo; então o app procura, por alguns minutos, um processo rodando de dentro da pasta do jogo
/// e conta até o último deles fechar.
/// </summary>
public static class PlayTracker
{
    private static readonly TimeSpan FindFor = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan FindEvery = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan WatchEvery = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Minimum = TimeSpan.FromSeconds(30);
    private static readonly HashSet<string> Watching = new(StringComparer.Ordinal);

    public static void Track(AppItemViewModel item, Process? started)
    {
        if (!Watching.Add(item.Key))
        {
            return; // já está sendo medido
        }

        var key = item.Key;
        var folder = item.InstallPath is { } dir && PathText.Normalize(dir) is { } normalized && PathText.Depth(normalized) >= 3 ? dir : null;
        _ = Task.Run(async () =>
        {
            try
            {
                var (startedAt, duration) = await MeasureAsync(folder, started);
                if (duration >= Minimum)
                {
                    await LibraryStore.Instance.RecordPlayAsync(key, startedAt, duration);
                }
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // processo sumiu no meio da leitura: sessão perdida, sem erro para o usuário
            }
            finally
            {
                System.Windows.Application.Current.Dispatcher.Invoke(() => Watching.Remove(key));
            }
        });
    }

    private static async Task<(DateTimeOffset StartedAt, TimeSpan Duration)> MeasureAsync(string? folder, Process? started)
    {
        if (folder is null)
        {
            // Sem pasta: só dá para medir o processo que o app abriu.
            if (started is null || started.HasExited)
            {
                return (DateTimeOffset.Now, TimeSpan.Zero);
            }

            var begin = DateTimeOffset.Now;
            Pause(started);
            await started.WaitForExitAsync();
            return (begin, DateTimeOffset.Now - begin);
        }

        var deadline = DateTimeOffset.Now + FindFor;
        IReadOnlyList<Process> running = [];
        while (DateTimeOffset.Now < deadline)
        {
            running = ProcessPaths.Inside(folder);
            if (running.Count > 0)
            {
                break;
            }

            await Task.Delay(FindEvery);
        }

        if (running.Count == 0)
        {
            return (DateTimeOffset.Now, TimeSpan.Zero);
        }

        var startedAt = DateTimeOffset.Now;
        foreach (var p in running)
        {
            Pause(p);
        }

        while (running.Count > 0)
        {
            await Task.Delay(WatchEvery);
            foreach (var p in running)
            {
                p.Dispose();
            }

            running = ProcessPaths.Inside(folder);
        }

        return (startedAt, DateTimeOffset.Now - startedAt);
    }

    /// <summary>O fundo animado e o Wallpaper Engine pausam enquanto o jogo roda.</summary>
    private static void Pause(Process process)
    {
        try
        {
            var copy = Process.GetProcessById(process.Id); // o tracker descarta os seus; o MediaService fica com este
            System.Windows.Application.Current.Dispatcher.BeginInvoke(() => MediaService.Instance.GameLaunched(copy));
        }
        catch (ArgumentException)
        {
            // já fechou
        }
    }
}
