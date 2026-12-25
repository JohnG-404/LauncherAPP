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

    /// <summary>Um launcher pode atualizar o jogo antes de abrir.</summary>
    private static readonly TimeSpan FindForInLauncher = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan FindEvery = TimeSpan.FromSeconds(5);

    /// <summary>Depois dos primeiros minutos, procura menos vezes.</summary>
    private static readonly TimeSpan FindLaterEvery = TimeSpan.FromSeconds(15);

    private static readonly TimeSpan JustOpened = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan WatchEvery = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(1);

    /// <summary>Itens sendo medidos: true depois que o jogo começou a rodar. Só um acompanhamento por item.</summary>
    private static readonly ConcurrentDictionary<string, bool> Watching = new(StringComparer.Ordinal);

    public static void Track(AppItemViewModel item, Process? started) =>
        Run(item.Key, () => MeasureAsync(item.Key, FolderOf(item), started, item.Item.Entry.LaunchUri is null ? FindFor : FindForInLauncher));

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

    public static bool IsWatching(string key) => Watching.ContainsKey(key);

    /// <summary>O jogo já começou a rodar; <see cref="IsWatching"/> vale também enquanto ele é só esperado.</summary>
    public static bool IsPlaying(string key) => Watching.GetValueOrDefault(key);

    /// <summary>O jogo já está rodando, aberto por fora do app.</summary>
    public static void TrackRunning(AppItemViewModel item)
    {
        if (FolderOf(item) is { } folder)
        {
            Run(item.Key, () => MeasureRunningAsync(item.Key, folder));
        }
    }

    /// <summary>A pasta do jogo; null se é rasa demais para dizer que tudo dentro dela é dele.</summary>
    public static string? FolderOf(AppItemViewModel item) =>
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
            await WatchFolderAsync(session.AppKey, folder!, running, new PlayClock(session.StartedAt, DateTimeOffset.Now));
            return;
        }

        foreach (var p in running)
        {
            p.Dispose();
        }

        await LibraryStore.Instance.EndSessionAsync(session.AppKey, session.StartedAt, session.LastSeenAt);
    }

    private static async Task MeasureAsync(string key, string? folder, Process? started, TimeSpan findFor)
    {
        if (folder is null)
        {
            // Sem pasta: só dá para medir o processo que o app abriu.
            if (started is { HasExited: false })
            {
                var clock = Begin(key);
                Pause(started);
                var exit = started.WaitForExitAsync();
                var saved = DateTimeOffset.Now;
                while (await Task.WhenAny(exit, Task.Delay(WatchEvery)) != exit)
                {
                    saved = Save(key, clock, saved);
                }

                await EndAsync(key, clock);
            }

            return;
        }

        var asked = DateTimeOffset.Now;
        while (DateTimeOffset.Now - asked < findFor)
        {
            var running = ProcessPaths.Inside(folder);
            if (running.Count > 0)
            {
                await WatchFolderAsync(key, folder, running, Begin(key));
                return;
            }

            await Task.Delay(DateTimeOffset.Now - asked < FindFor ? FindEvery : FindLaterEvery);
        }
    }

    private static async Task MeasureRunningAsync(string key, string folder)
    {
        var running = ProcessPaths.Inside(folder);
        if (running.Count == 0)
        {
            return;
        }

        // Percebido logo depois de abrir, conta desde o começo. Se já rodava antes do app, não dá para saber quanto tempo
        // o PC ficou suspenso: conta de agora.
        var now = DateTimeOffset.Now;
        var start = ProcessPaths.OldestStart(running) is { } opened && opened <= now && now - opened < JustOpened ? opened : now;
        await WatchFolderAsync(key, folder, running, Begin(key, start));
    }

    private static PlayClock Begin(string key, DateTimeOffset? startedAt = null)
    {
        var now = DateTimeOffset.Now;
        LibraryStore.Instance.StartSession(key, startedAt ?? now);
        Watching[key] = true;
        return new PlayClock(startedAt ?? now, now);
    }

    /// <summary>Guarda o andamento de tempos em tempos, e na hora quando o PC volta da suspensão.</summary>
    /// <returns>Quando o andamento foi guardado pela última vez.</returns>
    private static DateTimeOffset Save(string key, PlayClock clock, DateTimeOffset saved)
    {
        var now = DateTimeOffset.Now;
        if (clock.Tick(now))
        {
            LibraryStore.Instance.MoveSession(key, clock.StartedAt, now);
            return now;
        }

        if (now - saved < SaveEvery)
        {
            return saved;
        }

        LibraryStore.Instance.TouchSessions([key]);
        return now;
    }

    private static Task EndAsync(string key, PlayClock clock)
    {
        var now = DateTimeOffset.Now;
        clock.Tick(now);
        return LibraryStore.Instance.EndSessionAsync(key, clock.StartedAt, now);
    }

    /// <summary>Espera o último processo da pasta fechar, guardando o andamento.</summary>
    private static async Task WatchFolderAsync(string key, string folder, IReadOnlyList<Process> running, PlayClock clock)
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
            if (running.Count > 0)
            {
                saved = Save(key, clock, saved);
            }
        }

        await EndAsync(key, clock);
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
