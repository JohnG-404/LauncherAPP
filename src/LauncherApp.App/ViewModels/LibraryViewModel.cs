using System.ComponentModel;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LauncherApp.App.Services;
using LauncherApp.Core.Models;

namespace LauncherApp.App.ViewModels;

public enum LibraryFilter
{
    All,
    Games,
    Apps,
}

public sealed record SourceOption(AppSource? Source, string Label);

/// <summary>Uma tela da biblioteca (Todos, Jogos ou Aplicativos): busca, filtro de origem e modo de exibição.</summary>
public sealed class LibraryViewModel : ObservableObject
{
    private readonly LibraryStore _store = LibraryStore.Instance;
    private readonly LibraryFilter _filter;
    private string _searchText = "";
    private SourceOption? _selectedSource;
    private bool _isGrid = true;
    private IReadOnlyList<SourceOption> _sourceOptions = [];

    public LibraryViewModel(LibraryFilter filter)
    {
        _filter = filter;
        View = new ListCollectionView(_store.Items) { Filter = o => o is AppItemViewModel item && Matches(item) };
        View.SortDescriptions.Add(new SortDescription(nameof(AppItemViewModel.Name), ListSortDirection.Ascending));

        BuildSourceOptions();
        _store.Items.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(CountText)); OnPropertyChanged(nameof(IsEmpty)); };
        _store.PropertyChanged += (_, _) => { OnPropertyChanged(nameof(StatusText)); OnPropertyChanged(nameof(IsEmpty)); };
        LocalizationService.LanguageChanged += (_, _) => OnLanguageChanged();

        RescanCommand = new AsyncRelayCommand(_store.RescanAsync);
        ShowGridCommand = new RelayCommand(() => IsGrid = true);
        ShowListCommand = new RelayCommand(() => IsGrid = false);
    }

    public ListCollectionView View { get; }

    public IAsyncRelayCommand RescanCommand { get; }

    public IRelayCommand ShowGridCommand { get; }

    public IRelayCommand ShowListCommand { get; }

    public string TitleKey => _filter switch
    {
        LibraryFilter.Games => "Nav_Games",
        LibraryFilter.Apps => "Nav_Apps",
        _ => "Nav_All",
    };

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                Refresh();
            }
        }
    }

    public IReadOnlyList<SourceOption> SourceOptions
    {
        get => _sourceOptions;
        private set => SetProperty(ref _sourceOptions, value);
    }

    public SourceOption? SelectedSource
    {
        get => _selectedSource;
        set
        {
            if (SetProperty(ref _selectedSource, value))
            {
                Refresh();
            }
        }
    }

    public bool IsGrid
    {
        get => _isGrid;
        set
        {
            if (SetProperty(ref _isGrid, value))
            {
                OnPropertyChanged(nameof(IsList));
            }
        }
    }

    public bool IsList => !IsGrid;

    public string CountText => LocalizationService.Format("Status_Items", View.Count);

    public bool IsEmpty => View.Count == 0 && !_store.IsScanning;

    public string StatusText =>
        _store.IsScanning ? LocalizationService.Get("Status_Scanning")
        : _store.LastError is { } error ? LocalizationService.Format("Status_Error", error)
        : _store.LastScan is { } at ? LocalizationService.Format("Status_LastScan", at.LocalDateTime.ToShortTimeString())
        : "";

    private bool Matches(AppItemViewModel item)
    {
        var kindOk = _filter switch
        {
            LibraryFilter.Games => item.IsGame,
            LibraryFilter.Apps => !item.IsGame,
            _ => true,
        };
        var sourceOk = SelectedSource?.Source is not { } source || item.Source == source;
        var queryOk = string.IsNullOrWhiteSpace(SearchText) || item.Matches(SearchText.Trim());
        return kindOk && sourceOk && queryOk;
    }

    private void Refresh()
    {
        View.Refresh();
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void BuildSourceOptions()
    {
        var selected = _selectedSource?.Source;
        var options = new List<SourceOption> { new(null, LocalizationService.Get("Filter_AllSources")) };
        options.AddRange(Enum.GetValues<AppSource>().Select(s => new SourceOption(s, LocalizationService.Get("Source_" + s))));
        SourceOptions = options;
        _selectedSource = options.First(o => o.Source == selected);
        OnPropertyChanged(nameof(SelectedSource));
    }

    private void OnLanguageChanged()
    {
        BuildSourceOptions();
        Refresh(); // refaz os rótulos de origem e tipo nos cards
        OnPropertyChanged(nameof(StatusText));
    }
}
