using System.Collections.Concurrent;
using System.Diagnostics;
using LauncherApp.App.ViewModels;
using LauncherApp.Core.Library;
using LauncherApp.Core.Text;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.Services;

/// <summary>
/// Mede o tempo de uso dos jogos abertos pelo app. Jogos de launcher (steam://, uplay://...) não devolvem
/// o processo; então o app procura, por alguns minutos, um processo rodando de dentro da pasta do jogo
/// e conta até o último deles fechar. A partida fica no banco enquanto dura: se o app fechar no meio, a próxima
/// abertura continua contando ou soma o que já tinha.
/// </summary>
public static class PlayTracker
{
    /// <summary>Partidas mais curtas não contam.</summary>
    public static readonly TimeSpan Minimum = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan FindFor = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan FindEvery = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan WatchEvery = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(1);

    /// <summary>Itens sendo medidos: true depois que o jogo começou a rodar. Só um acompanhamento por item.</summary>
    private static readonly ConcurrentDictionary<string, bool> Watching = new(StringComparer.Ordinal);

    public static void Track(AppItemViewModel item, Process? started) =>
        Run(item.Key, () => MeasureAsync(item.Key, FolderOf(item), started));

    /// <summary>Partidas que ficaram abertas quando o app fechou: continua as que ainda rodam e soma as outras.</summary>
    public static void Resume(IReadOnlyList<PlaySession> sessions)
    {
        var items = LibraryStore.Instance.Items.Concat(LibraryStore.Instance.HiddenItems).ToDictionary(i => i.Key, StringComparer.Ordinal);
        foreach (var session in sessions)
        {
            var folder = items.GetValueOrDefault(session.AppKey) is { } item ? FolderOf(item) : null;
            Run(session.AppKey, () => ResumeAsync(session, folder));
        }
    }

    /// <summary>O app vai fechar: guarda até agora o tempo dos jogos que estão rodando.</summary>
    public static void SaveProgress()
    {
        var running = Watching.Where(w => w.Value).Select(w => w.Key).ToList();
        if (running.Count > 0)
        {
            LibraryStore.Instance.TouchSessions(running);
        }
    }

    private static string? FolderOf(AppItemViewModel item) =>
        item.InstallPath is { } dir && PathText.Normalize(dir) is { } normalized && PathText.Depth(normalized) >= 3 ? dir : null;

    private static void Run(string key, Func<Task> measure)
    {
        if (!Watching.TryAdd(key, false))
        {
            return; // já está sendo medido
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await measure();
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or OperationCanceledException)
            {
                // processo sumiu no meio da leitura, ou o app está fechando: a partida continua no banco e é somada na próxima abertura
            }
            finally
            {
                Watching.TryRemove(key, out _);
            }
        });
    }

    private static async Task ResumeAsync(PlaySession session, string? folder)
    {
        var running = folder is null ? [] : ProcessPaths.Inside(folder);
        if (session.ContinuesIn(ProcessPaths.OldestStart(running)))
        {
            await WatchFolderAsync(session.AppKey, folder!, running, session.StartedAt);
            return;
        }

        foreach (var p in running)
        {
            p.Dispose();
        }

        await LibraryStore.Instance.EndSessionAsync(session.AppKey, session.StartedAt, session.LastSeenAt);
    }

    private static async Task MeasureAsync(string key, string? folder, Process? started)
    {
        if (folder is null)
        {
            // Sem pasta: só dá para medir o processo que o app abriu.
            if (started is { HasExited: false })
            {
                var begin = Begin(key, DateTimeOffset.Now);
                Pause(started);
                var exit = started.WaitForExitAsync();
                while (await Task.WhenAny(exit, Task.Delay(SaveEvery)) != exit)
                {
                    LibraryStore.Instance.TouchSessions([key]);
                }

                await LibraryStore.Instance.EndSessionAsync(key, begin, DateTimeOffset.Now);
            }

            return;
        }

        var deadline = DateTimeOffset.Now + FindFor;
        while (DateTimeOffset.Now < deadline)
        {
            var running = ProcessPaths.Inside(folder);
            if (running.Count > 0)
            {
                await WatchFolderAsync(key, folder, running, Begin(key, DateTimeOffset.Now));
                return;
            }

            await Task.Delay(FindEvery);
        }
    }

    private static DateTimeOffset Begin(string key, DateTimeOffset startedAt)
    {
        LibraryStore.Instance.StartSession(key, startedAt);
        Watching[key] = true;
        return startedAt;
    }

    /// <summary>Espera o último processo da pasta fechar, guardando o andamento.</summary>
    private static async Task WatchFolderAsync(string key, string folder, IReadOnlyList<Process> running, DateTimeOffset startedAt)
    {
        Watching[key] = true;
        foreach (var p in running)
        {
            Pause(p);
        }

        LibraryStore.Instance.TouchSessions([key]);
        var saved = DateTimeOffset.Now;
        while (running.Count > 0)
        {
            await Task.Delay(WatchEvery);
            foreach (var p in running)
            {
                p.Dispose();
            }

            running = ProcessPaths.Inside(folder);
            if (running.Count > 0 && DateTimeOffset.Now - saved >= SaveEvery)
            {
                LibraryStore.Instance.TouchSessions([key]);
                saved = DateTimeOffset.Now;
            }
        }

        await LibraryStore.Instance.EndSessionAsync(key, startedAt, DateTimeOffset.Now);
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
