using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LauncherApp.App.Services;
using LauncherApp.Core.Library;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.ViewModels;

/// <summary>Um item aberto. É o mesmo objeto enquanto ele continuar aberto: a lista se atualiza sem piscar nem perder o foco.</summary>
public sealed class RunningRow(AppItemViewModel app, RunningItem running) : ObservableObject
{
    /// <summary>Depois disto sem fechar, o mais provável é que o programa esteja esperando uma resposta.</summary>
    private static readonly TimeSpan CloseTime = TimeSpan.FromSeconds(10);

    private DateTimeOffset? _askedAt;

    public AppItemViewModel App => app;

    public RunningItem Running { get; private set; } = running;

    public string StateText
    {
        get
        {
            if (_askedAt is { } asked)
            {
                return LocalizationService.Get(DateTimeOffset.Now - asked < CloseTime ? "Running_Closing" : "Running_StillOpen");
            }

            var text = Running.Since is { } since
                ? LocalizationService.Format("Running_Since", AppItemViewModel.FormatDuration(DateTimeOffset.Now - since))
                : LocalizationService.Get("Running_Window");
            return Running.HasWindow ? text : text + ", " + LocalizationService.Get("Running_Background");
        }
    }

    public string MemoryText => AppItemViewModel.FormatSize(Running.MemoryBytes);

    public bool CanClose => Running.HasWindow;

    public string CloseTip => CanClose ? CloseName : LocalizationService.Get("Running_NoWindow");

    public string CloseName => LocalizationService.Format("Running_CloseNamed", App.Name);

    public string KillName => LocalizationService.Format("Running_KillNamed", App.Name);

    public void Update(RunningItem running)
    {
        Running = running;
        if (!running.HasWindow)
        {
            _askedAt = null; // a janela fechou e o programa ficou perto do relógio, como muitos fazem
        }

        OnPropertyChanged(string.Empty);
    }

    /// <summary>É o que o leitor de tela lê na lista.</summary>
    public override string ToString() => App.Name;

    public void MarkAsked()
    {
        _askedAt = DateTimeOffset.Now;
        OnPropertyChanged(nameof(StateText));
    }
}

/// <summary>A tela "Aberto agora": o que da biblioteca está rodando, para ver e fechar.</summary>
public sealed class RunningViewModel : ObservableObject
{
    private readonly LibraryStore _store = LibraryStore.Instance;
    private readonly IReadOnlyList<string> _shared = BackgroundWork.SharedFolders();
    private readonly string[] _excluded = [Environment.GetFolderPath(Environment.SpecialFolder.Windows), AppContext.BaseDirectory];

    /// <summary>Descobrir se uma pasta é um atalho lê o disco, e a lista é refeita a cada poucos segundos.</summary>
    private readonly ConcurrentDictionary<string, IReadOnlyList<string>> _folders = new(StringComparer.OrdinalIgnoreCase);
    private bool _refreshing;
    private bool _loaded;

    public ObservableCollection<RunningRow> Rows { get; } = [];

    public string SummaryText
    {
        get
        {
            var memory = AppItemViewModel.FormatSize(Rows.Sum(r => r.Running.MemoryBytes));
            return Rows.Count switch
            {
                0 => "",
                1 => LocalizationService.Format("Running_One", memory),
                var count => LocalizationService.Format("Running_Summary", count, memory),
            };
        }
    }

    public bool IsEmpty => _loaded && Rows.Count == 0;

    public async Task RefreshAsync()
    {
        if (_refreshing)
        {
            return;
        }

        _refreshing = true;
        try
        {
            // Escondido é o que o usuário não quer ver, e um componente (driver) não é coisa para se fechar por aqui.
            var items = _store.Items.Where(_store.IsMain).Select(i => i.Item).ToList();
            var running = await Task.Run(() => RunningItems.Match(
                items, OpenPrograms.List(), folder => _folders.GetOrAdd(folder, ProcessPaths.FoldersOf), _shared, _excluded));
            var known = Rows.ToDictionary(r => r.App.Key);
            var rows = new List<RunningRow>();
            foreach (var item in running)
            {
                if (known.TryGetValue(item.Item.Entry.Key, out var row))
                {
                    row.Update(item);
                    rows.Add(row);
                }
                else if (_store.Find(item.Item.Entry.Key) is { } app)
                {
                    rows.Add(new RunningRow(app, item));
                }
            }

            _loaded = true;
            CollectionSync.Apply(Rows, [.. rows.OrderByDescending(r => r.Running.HasWindow).ThenBy(r => r.App.Name, StringComparer.CurrentCultureIgnoreCase)]);
            OnPropertyChanged(nameof(SummaryText));
            OnPropertyChanged(nameof(IsEmpty));
        }
        finally
        {
            _refreshing = false;
        }
    }

    public async Task CloseAsync(RunningRow row)
    {
        var programs = row.Running.Programs;
        switch (await Task.Run(() => OpenPrograms.AskToClose(programs)))
        {
            case CloseResult.Asked:
                row.MarkAsked();
                break;
            case CloseResult.Denied:
                _store.ShowError(LocalizationService.Format("Running_Denied", row.App.Name));
                break;
            default:
                await RefreshAsync(); // a janela fechou nesse meio-tempo
                break;
        }
    }

    public async Task KillAsync(RunningRow row)
    {
        var programs = row.Running.Programs;
        if (!await Task.Run(() => OpenPrograms.Kill(programs)))
        {
            _store.ShowError(LocalizationService.Format("Running_KillFailed", row.App.Name));
        }

        await RefreshAsync();
    }
}
