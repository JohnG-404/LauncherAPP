using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LauncherApp.App.Services;
using LauncherApp.Core.Models;

namespace LauncherApp.App.ViewModels;

public enum KindFilter
{
    All,
    Games,
    Apps,
}

public sealed record SourceOption(AppSource? Source, string Label);

/// <summary>
/// A estante (layout v2): vitrine com o item selecionado e estantes de capas,
/// com busca, filtro de tipo, filtro de origem e modo lista.
/// </summary>
public sealed class LibraryViewModel : ObservableObject
{
    private readonly LibraryStore _store = LibraryStore.Instance;
    private string _searchText = "";
    private KindFilter _kind = KindFilter.All;
    private SourceOption? _selectedSource;
    private bool _isGrid = true;
    private IReadOnlyList<SourceOption> _sourceOptions = [];
    private IReadOnlyList<AppItemViewModel> _listItems = [];
    private AppItemViewModel? _selected;

    /// <summary>O item que o usuário escolheu. A busca pode mostrar outro na vitrine, mas não troca esta escolha.</summary>
    private string? _chosenKey;
    private bool _rebuilding;

    public LibraryViewModel()
    {
        var view = App.Settings.Current.LibraryView;
        _isGrid = view.IsGrid;
        _kind = view.Kind;
        BuildSourceOptions(view.Source);
        _store.Reloaded += (_, _) => Rebuild();
        _store.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(LibraryStore.IsScanning) or nameof(LibraryStore.LastScan) or nameof(LibraryStore.LastError))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(IsEmpty));
            }
        };
        LocalizationService.LanguageChanged += (_, _) => OnLanguageChanged();

        RescanCommand = new AsyncRelayCommand(_store.RescanAsync);
        ShowGridCommand = new RelayCommand(() => IsGrid = true);
        ShowListCommand = new RelayCommand(() => IsGrid = false);
        SelectCommand = new RelayCommand<AppItemViewModel>(item => Selected = item);
        OpenCommand = new RelayCommand<AppItemViewModel>(item => Do(item, ActionRunner.Open));
        OpenFolderCommand = new RelayCommand<AppItemViewModel>(item => Do(item, ActionRunner.OpenFolder));
        OpenOriginCommand = new RelayCommand<AppItemViewModel>(item => Do(item, ActionRunner.OpenInOrigin));
        Rebuild();
    }

    public ObservableCollection<ShelfViewModel> Shelves { get; } = [];

    public IAsyncRelayCommand RescanCommand { get; }

    public IRelayCommand ShowGridCommand { get; }

    public IRelayCommand ShowListCommand { get; }

    public IRelayCommand<AppItemViewModel> SelectCommand { get; }

    public IRelayCommand<AppItemViewModel> OpenCommand { get; }

    public IRelayCommand<AppItemViewModel> OpenFolderCommand { get; }

    public IRelayCommand<AppItemViewModel> OpenOriginCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                Rebuild();
            }
        }
    }

    public bool IsAll
    {
        get => _kind == KindFilter.All;
        set => SetKind(value, KindFilter.All);
    }

    public bool IsGames
    {
        get => _kind == KindFilter.Games;
        set => SetKind(value, KindFilter.Games);
    }

    public bool IsApps
    {
        get => _kind == KindFilter.Apps;
        set => SetKind(value, KindFilter.Apps);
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
            // Ao trocar o idioma a lista é refeita e o ComboBox manda null por um instante: não é escolha do usuário.
            if (value is not null && SetProperty(ref _selectedSource, value))
            {
                SaveView();
                Rebuild();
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
                SaveView();
            }
        }
    }

    public bool IsList => !IsGrid;

    /// <summary>Itens filtrados, em ordem alfabética (modo lista).</summary>
    public IReadOnlyList<AppItemViewModel> ListItems
    {
        get => _listItems;
        private set => SetProperty(ref _listItems, value);
    }

    /// <summary>O item da vitrine.</summary>
    public AppItemViewModel? Selected
    {
        get => _selected;
        set
        {
            // Durante Rebuild quem escolhe é o app; e a ListBox manda null quando a lista troca.
            if (!_rebuilding && value is not null)
            {
                _chosenKey = value.Key;
            }

            var old = _selected;
            if (SetProperty(ref _selected, value))
            {
                old?.IsSelected = false;
                value?.IsSelected = true;
                OnPropertyChanged(nameof(HasSelection));
            }
        }
    }

    public bool HasSelection => Selected is not null;

    public string CountText => LocalizationService.Format("Status_Items", ListItems.Count);

    public bool IsEmpty => ListItems.Count == 0 && !_store.IsScanning;

    public string StatusText =>
        _store.IsScanning ? LocalizationService.Get("Status_Scanning")
        : _store.LastError is { } error ? LocalizationService.Format("Status_Error", error)
        : _store.LastScan is { } at ? LocalizationService.Format("Status_LastScan", at.LocalDateTime.ToShortTimeString())
        : "";

    private void Do(AppItemViewModel? item, Action<AppItemViewModel> action)
    {
        if ((item ?? Selected) is { } target)
        {
            _chosenKey = target.Key; // usou o item: ele continua na vitrine depois de limpar a busca
            action(target);
        }
    }

    private void SetKind(bool on, KindFilter kind)
    {
        if (!on || _kind == kind)
        {
            return;
        }

        _kind = kind;
        OnPropertyChanged(nameof(IsAll));
        OnPropertyChanged(nameof(IsGames));
        OnPropertyChanged(nameof(IsApps));
        SaveView();
        Rebuild();
    }

    private void SaveView()
    {
        var settings = App.Settings.Current;
        App.Settings.TrySave(settings with { LibraryView = new LibraryViewSettings { IsGrid = _isGrid, Kind = _kind, Source = _selectedSource?.Source } });
    }

    private bool Matches(AppItemViewModel item)
    {
        var kindOk = _kind switch
        {
            KindFilter.Games => item.IsGame,
            KindFilter.Apps => !item.IsGame,
            _ => true,
        };
        var sourceOk = SelectedSource?.Source is not { } source || item.Source == source;
        var queryOk = string.IsNullOrWhiteSpace(SearchText) || item.Matches(SearchText.Trim());
        return kindOk && sourceOk && queryOk;
    }

    /// <summary>Refaz as estantes: Recentes, Favoritos, Jogos e Aplicativos, já filtrados.</summary>
    private void Rebuild()
    {
        _rebuilding = true;
        try
        {
            RebuildShelves();
        }
        finally
        {
            _rebuilding = false;
        }
    }

    private void RebuildShelves()
    {
        var filtered = _store.Items.Where(Matches)
            .OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        ListItems = filtered;

        Shelves.Clear();
        var recent = filtered.Where(i => i.Item.LastPlayed is not null)
            .OrderByDescending(i => i.Item.LastPlayed)
            .Take(8)
            .ToList();
        if (recent.Count > 0)
        {
            Shelves.Add(new ShelfViewModel(LocalizationService.Get("Shelf_Recent"), recent));
        }

        var favorites = filtered.Where(i => i.IsFavorite).ToList();
        if (favorites.Count > 0)
        {
            Shelves.Add(new ShelfViewModel(LocalizationService.Get("Shelf_Favorites"), favorites));
        }

        var games = filtered.Where(i => i.IsGame).ToList();
        if (games.Count > 0)
        {
            Shelves.Add(new ShelfViewModel(LocalizationService.Get("Nav_Games"), games));
        }

        var apps = filtered.Where(i => !i.IsGame).ToList();
        if (apps.Count > 0)
        {
            Shelves.Add(new ShelfViewModel(LocalizationService.Get("Nav_Apps"), apps));
        }

        Selected = filtered.FirstOrDefault(i => i.Key == _chosenKey)
            ?? recent.FirstOrDefault()
            ?? favorites.FirstOrDefault()
            ?? filtered.FirstOrDefault();

        // Sem escolha ainda (ou o escolhido saiu da biblioteca): com a lista inteira à mostra, o item da vitrine passa a
        // ser ele, para não ficar trocando a cada recarga.
        if (filtered.Count == _store.Items.Count && _store.Items.All(i => i.Key != _chosenKey))
        {
            _chosenKey = Selected?.Key;
        }

        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void BuildSourceOptions(AppSource? selected)
    {
        var options = new List<SourceOption> { new(null, LocalizationService.Get("Filter_AllSources")) };
        options.AddRange(Enum.GetValues<AppSource>().Select(s => new SourceOption(s, LocalizationService.Get("Source_" + s))));
        SourceOptions = options;
        _selectedSource = options.FirstOrDefault(o => o.Source == selected) ?? options[0];
        OnPropertyChanged(nameof(SelectedSource));
    }

    private void OnLanguageChanged()
    {
        BuildSourceOptions(_selectedSource?.Source);
        foreach (var item in _store.Items)
        {
            item.RefreshTexts();
        }

        Rebuild();
        OnPropertyChanged(nameof(StatusText));
    }
}
