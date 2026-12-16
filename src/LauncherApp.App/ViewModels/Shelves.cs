using CommunityToolkit.Mvvm.ComponentModel;
using LauncherApp.App.Services;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.App.ViewModels;

/// <summary>Uma estante: um título e uma fileira de capas.</summary>
public sealed record ShelfViewModel(string Title, IReadOnlyList<AppItemViewModel> Items, long? CollectionId = null)
{
    public int Count => Items.Count;

    public bool IsCollection => CollectionId is not null;
}

public sealed class CollectionViewModel(Collection collection, IReadOnlyList<AppItemViewModel> items)
{
    public long Id => collection.Id;

    public string Name => collection.Name;

    public IReadOnlyList<AppItemViewModel> Items { get; } = items;
}

/// <summary>Uma linha da tela de primeira execução: origem, estado e quantos itens achou.</summary>
public sealed class SourceProgressViewModel(AppSource source) : ObservableObject
{
    private SourceScanState? _state;
    private int _count;

    public AppSource Source => source;

    public string Label => LocalizationService.Get("Source_" + source);

    public System.Windows.Media.Brush Dot => SourceBrushes.For(source);

    public string StateText => _state switch
    {
        SourceScanState.Running => LocalizationService.Get("FirstRun_Scanning"),
        SourceScanState.Done => LocalizationService.Format("Status_Items", _count),
        SourceScanState.Skipped => LocalizationService.Get("FirstRun_NotInstalled"),
        SourceScanState.Failed => LocalizationService.Get("FirstRun_Failed"),
        _ => LocalizationService.Get("FirstRun_Waiting"),
    };

    public bool IsRunning => _state == SourceScanState.Running;

    public bool IsFinished => _state is SourceScanState.Done or SourceScanState.Skipped or SourceScanState.Failed;

    public void Update(SourceScanProgress progress)
    {
        _state = progress.State;
        _count = progress.Count;
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsFinished));
    }
}
