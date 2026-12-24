using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LauncherApp.App.Services;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.App.ViewModels;

public enum KindFilter
{
    All,
    Games,
    Apps,
}

/// <summary>Quais jogos aparecem, pela situação que o usuário deu a eles.</summary>
public enum StatusFilter
{
    Any,
    Playing,
    Finished,
    Abandoned,
    None,
}

/// <param name="Components">A lista à parte dos componentes (drivers, bibliotecas), que ficam fora da principal.</param>
public sealed record SourceOption(AppSource? Source, string Label, bool Components = false)
{
    /// <summary>É o que o leitor de tela lê na lista.</summary>
    public override string ToString() => Label;
}

/// <summary>
/// A biblioteca, em uma das três telas (<see cref="LibraryLayout"/>) ou no modo lista,
/// com busca, filtro de tipo e filtro de origem.
/// </summary>
public sealed partial class LibraryViewModel : ObservableObject
{
    private readonly LibraryStore _store = LibraryStore.Instance;
    private string _searchText = "";
    private KindFilter _kind = KindFilter.All;
    private SourceOption? _selectedSource;
    private bool _isGrid = true;
    private IReadOnlyList<SourceOption> _sourceOptions = [];
    private LibrarySort _sort = LibrarySort.Name;
    private double _shelvesWidth = 980;
    private LibraryLayout _layout = ControllerMode.Layout;
    private bool _appsAsText = AppsAsText();
    private IReadOnlyList<(string Id, string Title, IReadOnlyList<AppItemViewModel> Items)> _shelves = [];
    private Dictionary<(string Shelf, int Row), object> _rowsByPlace = [];
    private readonly HeroRow _hero;
    private AppItemViewModel? _selected;

    /// <summary>O item que o usuário escolheu. A busca pode mostrar outro na vitrine, mas não troca esta escolha.</summary>
    private string? _chosenKey;

    /// <summary>O usuário já escolheu um dos resultados desta busca: ele fica, em vez do que melhor responde a ela.</summary>
    private bool _choseInSearch;
    private bool _rebuilding;
    private StatusFilter _status;
    private bool _collectionShelves = App.Settings.Current.CollectionShelves;
    private bool _showRecents = App.Settings.Current.ShowRecents;

    /// <summary>Itens das coleções cujo nome responde à busca.</summary>
    private HashSet<AppItemViewModel> _foundByCollection = [];

    public LibraryViewModel()
    {
        _hero = new HeroRow(this);
        var view = App.Settings.Current.LibraryView;
        _isGrid = view.IsGrid;
        _kind = view.Kind;
        _sort = view.Sort;
        BuildSourceOptions(view.Source);
        _store.Reloaded += (_, _) =>
        {
            BuildSourceOptions(_selectedSource?.Source, ShowsComponents);
            Rebuild();
            OnMarksChanged();
        };
        _store.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(LibraryStore.IsScanning) or nameof(LibraryStore.LastScan) or nameof(LibraryStore.LastError))
            {
                OnPropertyChanged(nameof(StatusText));
                OnPropertyChanged(nameof(IsEmpty));
            }
        };
        App.Settings.Changed += (_, _) =>
        {
            var (collections, recents) = (App.Settings.Current.CollectionShelves, App.Settings.Current.ShowRecents);
            if ((collections, recents) != (_collectionShelves, _showRecents))
            {
                (_collectionShelves, _showRecents) = (collections, recents);
                Rebuild();
            }
        };
        LocalizationService.LanguageChanged += (_, _) => OnLanguageChanged();
        ThemeManager.Changed += (_, _) => OnAppearanceChanged();
        ControllerMode.Changed += (_, _) =>
        {
            OnAppearanceChanged();
            OnLayoutChanged(); // quem usa a lista não muda de tela principal, mas passa dela para o Palco
        };

        RescanCommand = new AsyncRelayCommand(_store.RescanAsync);
        ShowGridCommand = new RelayCommand(() => IsGrid = true);
        ShowListCommand = new RelayCommand(() => IsGrid = false);
        SelectCommand = new RelayCommand<AppItemViewModel>(item => Selected = item);
        OpenCommand = new RelayCommand<AppItemViewModel>(item => Do(item, i => ActionRunner.Open(i)));
        PlayOtimizadorCommand = new RelayCommand<AppItemViewModel>(item => Do(item, i => _ = OtimizadorLink.Instance.PlayAsync(i)));
        OpenFolderCommand = new RelayCommand<AppItemViewModel>(item => Do(item, ActionRunner.OpenFolder));
        OpenOriginCommand = new RelayCommand<AppItemViewModel>(item => Do(item, ActionRunner.OpenInOrigin));
        Rebuild();
    }

    /// <summary>As linhas da estante: vitrine, títulos (<see cref="ShelfHeaderRow"/>) e fileiras de capas (<see cref="CoverRow"/>).</summary>
    public ObservableCollection<object> Rows { get; } = [];

    /// <summary>Os itens na fileira única do Palco: recentes, jogos e aplicativos, sem repetir.</summary>
    public ObservableCollection<AppItemViewModel> StageItems { get; } = [];

    /// <summary>Margem da página dos dois lados.</summary>
    private const double PageMargin = 56;

    /// <summary>Largura de uma capa com a margem dela (138 + 14), igual em todos os temas.</summary>
    private const double ShelfSlot = 152;

    /// <summary>A prateleira começa um pouco antes da primeira capa.</summary>
    private const double ShelfInset = 14;

    private const double CompactSlot = 112;
    private const double AppRowSlot = 190;
    private const double TextRowSlot = 340;

    /// <summary>Largura disponível para as fileiras; a tela informa quando muda.</summary>
    public double ShelvesWidth
    {
        get => _shelvesWidth;
        set
        {
            var before = (ColumnsOf<ShelfRow>(), ColumnsOf<CompactRow>(), ColumnsOf<AppListRow>());
            _shelvesWidth = value;
            if (before != (ColumnsOf<ShelfRow>(), ColumnsOf<CompactRow>(), ColumnsOf<AppListRow>()))
            {
                RebuildRows();
            }
        }
    }

    private int ColumnsOf<T>()
        where T : CoverRow
    {
        var width = _shelvesWidth - PageMargin;
        return typeof(T) == typeof(ShelfRow) ? CoverGrid.Columns(width - ShelfInset, ShelfSlot)
            : typeof(T) == typeof(CompactRow) ? CoverGrid.Columns(width, CompactSlot)
            : CoverGrid.Columns(width, _layout == LibraryLayout.Painel && !_appsAsText ? AppRowSlot : TextRowSlot);
    }

    public LibrarySort Sort
    {
        get => _sort;
        set
        {
            if (SetProperty(ref _sort, value))
            {
                OnPropertyChanged(nameof(SortText));
                SaveView();
                Rebuild();
            }
        }
    }

    public string SortText => LocalizationService.Format("Sort_Current", LocalizationService.Get("Sort_" + Sort));

    /// <summary>Filtro pela situação. Não fica salvo: numa abertura nova, um filtro esquecido pareceria jogo sumido.</summary>
    public StatusFilter Status
    {
        get => _status;
        set
        {
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(IsFilteringStatus));
                OnPropertyChanged(nameof(StatusFilterText));
                Rebuild();
            }
        }
    }

    public bool IsFilteringStatus => Status != StatusFilter.Any;

    public string StatusFilterText => LocalizationService.Format("Status_FilterText", LocalizationService.Get("Status_" + Status));

    /// <summary>Um jogo ao acaso entre os que a tela mostra ou, se não há nenhum, entre todos. Ele vai para a vitrine.</summary>
    public AppItemViewModel? PickRandom()
    {
        var item = RandomPick.Game(ListItems.Select(i => i.Item), Selected?.Key, Random.Shared);
        if (item is null && RandomPick.Game(_store.Items.Select(i => i.Item), null, Random.Shared) is not null)
        {
            SearchText = "";
            Status = StatusFilter.Any;
            ShowEverything();
            item = RandomPick.Game(ListItems.Select(i => i.Item), Selected?.Key, Random.Shared);
        }

        return item is null ? null : Selected = _store.Find(item.Entry.Key);
    }

    private void ShowEverything()
    {
        _selectedSource = SourceOptions[0];
        OnPropertyChanged(nameof(SelectedSource));
        ChangeKind(KindFilter.All);
        SaveView();
        Rebuild();
    }

    public IAsyncRelayCommand RescanCommand { get; }

    public IRelayCommand ShowGridCommand { get; }

    public IRelayCommand ShowListCommand { get; }

    public IRelayCommand<AppItemViewModel> SelectCommand { get; }

    public IRelayCommand<AppItemViewModel> OpenCommand { get; }

    public IRelayCommand<AppItemViewModel> PlayOtimizadorCommand { get; }

    public IRelayCommand<AppItemViewModel> OpenFolderCommand { get; }

    public IRelayCommand<AppItemViewModel> OpenOriginCommand { get; }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                _choseInSearch = false;
                Rebuild();
            }
        }
    }

    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);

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
                if (value.Components)
                {
                    ChangeKind(KindFilter.All); // componente não é jogo nem aplicativo
                }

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
                OnLayoutChanged();
                SaveView();
            }
        }
    }

    /// <summary>No modo controle a biblioteca é sempre o Palco, mesmo para quem usa a lista.</summary>
    public bool IsList => !IsGrid && !ControllerMode.IsOn;

    /// <summary>Vitrine no alto e capas sobre prateleiras.</summary>
    public bool IsShelf => !IsList && _layout == LibraryLayout.Prateleira;

    /// <summary>A arte do item escolhido na janela inteira.</summary>
    public bool IsStage => !IsList && _layout == LibraryLayout.Palco;

    /// <summary>Capas pequenas com os detalhes à direita.</summary>
    public bool IsPanel => !IsList && _layout == LibraryLayout.Painel;

    /// <summary>As duas telas feitas de fileiras (<see cref="Rows"/>).</summary>
    public bool HasRows => IsShelf || IsPanel;

    /// <summary>Itens filtrados, na ordem escolhida (modo lista).</summary>
    public ObservableCollection<AppItemViewModel> ListItems { get; } = [];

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
                _choseInSearch = true;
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

    /// <summary>Passa para o filtro vizinho: tudo, jogos, aplicativos e de novo tudo.</summary>
    public void MoveKind(int step)
    {
        var count = Enum.GetValues<KindFilter>().Length;
        SetKind(true, (KindFilter)(((int)_kind + step + count) % count));
    }

    private void SetKind(bool on, KindFilter kind)
    {
        if (!on || _kind == kind)
        {
            return;
        }

        if (ShowsComponents)
        {
            _selectedSource = SourceOptions[0];
            OnPropertyChanged(nameof(SelectedSource));
        }

        ChangeKind(kind);
        SaveView();
        Rebuild();
    }

    private void ChangeKind(KindFilter kind)
    {
        _kind = kind;
        OnPropertyChanged(nameof(IsAll));
        OnPropertyChanged(nameof(IsGames));
        OnPropertyChanged(nameof(IsApps));
    }

    private bool ShowsComponents => _selectedSource?.Components == true;

    private void SaveView()
    {
        var settings = App.Settings.Current;
        App.Settings.TrySave(settings with { LibraryView = new LibraryViewSettings { IsGrid = _isGrid, Kind = _kind, Source = _selectedSource?.Source, Sort = _sort } });
    }

    private bool Matches(AppItemViewModel item)
    {
        var kindOk = _kind switch
        {
            KindFilter.Games => item.IsGame,
            KindFilter.Apps => !item.IsGame && _store.IsMain(item),
            _ => ShowsComponents ? item.IsComponent : IsSearching || _store.IsMain(item),
        };
        var sourceOk = SelectedSource?.Source is not { } source || item.Source == source;
        var queryOk = string.IsNullOrWhiteSpace(SearchText) || item.Matches(SearchText.Trim()) || _foundByCollection.Contains(item);
        var statusOk = _status == StatusFilter.Any
            || (item.IsGame && (_status == StatusFilter.None ? item.Item.Status is null : item.Item.Status?.ToString() == _status.ToString()));
        return kindOk && sourceOk && queryOk && statusOk;
    }

    /// <summary>Refaz as estantes: Recentes, Favoritos, uma por coleção, Jogos e Aplicativos, já filtrados.</summary>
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
        _foundByCollection = IsSearching
            ? _store.Collections.Where(c => Core.Text.SearchText.Contains(c.Name, SearchText.Trim())).SelectMany(c => c.Items).ToHashSet()
            : [];
        var filtered = LibraryOrder.Apply(_store.Items.Where(Matches), i => i.Item, Sort).ToList();
        CollectionSync.Apply(ListItems, filtered);

        var shelves = new List<(string Id, string Title, IReadOnlyList<AppItemViewModel> Items)>();
        var recent = _showRecents ? Recents.Of(filtered, i => i.Item, 8) : [];
        if (recent.Count > 0)
        {
            shelves.Add(("recent", LocalizationService.Get("Shelf_Recent"), recent));
        }

        var favorites = filtered.Where(i => i.IsFavorite).ToList();
        if (favorites.Count > 0)
        {
            shelves.Add(("favorites", LocalizationService.Get("Shelf_Favorites"), favorites));
        }

        if (_collectionShelves)
        {
            foreach (var collection in _store.Collections)
            {
                // Na ordem e com os filtros da Biblioteca, como as outras estantes.
                var members = collection.Items.ToHashSet();
                var items = filtered.Where(members.Contains).ToList();
                if (items.Count > 0)
                {
                    shelves.Add(("collection:" + collection.Id, collection.Name, items));
                }
            }
        }

        var games = filtered.Where(i => i.IsGame).ToList();
        if (games.Count > 0)
        {
            shelves.Add(("games", LocalizationService.Get("Nav_Games"), games));
        }

        var components = filtered.Where(i => ShowsComponents || !_store.IsMain(i)).ToList();
        var apps = filtered.Where(i => !i.IsGame).Except(components).ToList();
        if (apps.Count > 0)
        {
            shelves.Add(("apps", LocalizationService.Get("Nav_Apps"), apps));
        }

        if (components.Count > 0)
        {
            shelves.Add(("components", LocalizationService.Get("Shelf_Components"), components));
        }

        _shelves = shelves;
        CollectionSync.Apply(StageItems, [.. recent, .. games.Except(recent), .. apps.Except(recent), .. components.Except(recent)]);
        RebuildRows();

        Selected = (IsSearching && !_choseInSearch ? BestMatch(filtered) : filtered.FirstOrDefault(i => i.Key == _chosenKey))
            ?? recent.FirstOrDefault()
            ?? favorites.FirstOrDefault()
            ?? filtered.FirstOrDefault();

        // Sem escolha ainda (ou o escolhido saiu da biblioteca): com a lista inteira à mostra, o item da vitrine passa a
        // ser ele, para não ficar trocando a cada recarga.
        if (!IsSearching && !IsFilteringStatus && _kind == KindFilter.All && SelectedSource is not { Source: not null } and not { Components: true } && _store.Items.All(i => i.Key != _chosenKey))
        {
            _chosenKey = Selected?.Key;
        }

        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(IsEmpty));
    }

    /// <summary>O resultado que Enter abre: o nome que melhor responde à busca e, no empate, o usado por último.</summary>
    private AppItemViewModel? BestMatch(IEnumerable<AppItemViewModel> results)
    {
        var query = SearchText.Trim();
        return results.OrderBy(i => Core.Text.SearchText.Rank(i.Name, query)).ThenByDescending(i => i.Item.LastPlayed).FirstOrDefault();
    }

    /// <summary>
    /// Divide as estantes em fileiras. Cada linha continua o mesmo objeto enquanto estiver no mesmo lugar, e só as
    /// capas que mudaram são redesenhadas.
    /// </summary>
    private void RebuildRows()
    {
        var rows = new List<object>();
        if (_layout == LibraryLayout.Prateleira)
        {
            rows.Add(_hero);
        }

        var byPlace = new Dictionary<(string Shelf, int Row), object>();
        foreach (var (id, title, items) in _shelves)
        {
            var header = Row<ShelfHeaderRow>(id, -1);
            header.Title = title;
            header.Count = items.Count;
            if (id is "apps" or "components" && (_layout == LibraryLayout.Painel || _appsAsText))
            {
                Fill<AppListRow>(id, items);
            }
            else if (_layout == LibraryLayout.Painel)
            {
                Fill<CompactRow>(id, items);
            }
            else
            {
                Fill<ShelfRow>(id, items);
            }
        }

        _rowsByPlace = byPlace;
        CollectionSync.Apply(Rows, rows);

        void Fill<T>(string shelf, IReadOnlyList<AppItemViewModel> items)
            where T : CoverRow, new()
        {
            var columns = ColumnsOf<T>();
            for (var i = 0; i * columns < items.Count; i++)
            {
                var row = Row<T>(shelf, i);
                if (row is AppListRow list)
                {
                    list.Columns = columns;
                }

                CollectionSync.Apply(row.Items, items.Skip(i * columns).Take(columns).ToList());
            }
        }

        T Row<T>(string shelf, int index)
            where T : class, new()
        {
            var row = _rowsByPlace.GetValueOrDefault((shelf, index)) as T ?? new T();
            byPlace[(shelf, index)] = row;
            rows.Add(row);
            return row;
        }
    }

    /// <summary>No Terminal os aplicativos são uma lista de texto, como num monitor antigo.</summary>
    private static bool AppsAsText() =>
        ThemeManager.ThemeFor(ThemeRegion.Estantes, App.Settings.Current.Appearance) == LauncherApp.Core.Themes.ThemeCatalog.Terminal;

    /// <summary>Outra tela principal ou outro tema: refaz as fileiras só se elas mudam.</summary>
    private void OnAppearanceChanged()
    {
        var (layout, text) = (ControllerMode.Layout, AppsAsText());
        if (layout == _layout && text == _appsAsText)
        {
            return;
        }

        (_layout, _appsAsText) = (layout, text);
        RebuildRows();
        OnLayoutChanged();
    }

    private void OnLayoutChanged()
    {
        foreach (var name in new[] { nameof(IsList), nameof(IsShelf), nameof(IsStage), nameof(IsPanel), nameof(HasRows) })
        {
            OnPropertyChanged(name);
        }
    }

    /// <summary>Só as origens que têm itens, com a contagem. A escolhida fica, mesmo vazia, para o filtro não mudar sozinho.</summary>
    private void BuildSourceOptions(AppSource? selected, bool components = false)
    {
        var counts = _store.Items.Where(_store.IsMain).CountBy(i => i.Source).ToDictionary();
        var options = new List<SourceOption> { new(null, LocalizationService.Get("Filter_AllSources")) };
        options.AddRange(Enum.GetValues<AppSource>()
            .Where(s => counts.ContainsKey(s) || s == selected)
            .Select(s => new SourceOption(s, $"{LocalizationService.Get("Source_" + s)} ({counts.GetValueOrDefault(s)})")));
        if (_store.Items.Count(i => i.IsComponent) is > 0 and var count)
        {
            options.Add(new SourceOption(null, $"{LocalizationService.Get("Shelf_Components")} ({count})", Components: true));
        }

        if (options.SequenceEqual(SourceOptions))
        {
            return;
        }

        SourceOptions = options;
        _selectedSource = options.FirstOrDefault(o => o.Source == selected && o.Components == components) ?? options[0];
        OnPropertyChanged(nameof(SelectedSource));
    }

    private void OnLanguageChanged()
    {
        BuildSourceOptions(_selectedSource?.Source, ShowsComponents);
        foreach (var item in _store.Items.Concat(_store.HiddenItems))
        {
            item.RefreshTexts();
        }

        foreach (var collection in _store.Collections)
        {
            collection.RefreshTexts();
        }

        Rebuild();
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(SortText));
        OnPropertyChanged(nameof(StatusFilterText));
        OnMarksChanged();
    }
}
