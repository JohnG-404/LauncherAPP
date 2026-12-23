using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using LauncherApp.App.ViewModels;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Data;
using LauncherApp.Detection.Icons;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.Services;

/// <summary>
/// A biblioteca carregada na memória, compartilhada por todas as telas.
/// Abre do banco na hora e reescaneia em segundo plano.
/// </summary>
public sealed class LibraryStore : ObservableObject
{
    private readonly LibraryRepository _repository = new(LibraryRepository.DefaultPath);
    private readonly IconCache _icons = new(IconCache.DefaultDir);
    private readonly WebArtService _webArt;
    private readonly CoverService _covers;
    private readonly DispatcherTimer _noticeTimer = new() { Interval = TimeSpan.FromSeconds(6) };
    private readonly SemaphoreSlim _reloadGate = new(1);
    private readonly HashSet<string> _uninstalled = new(StringComparer.Ordinal);
    private Task _scan = Task.CompletedTask;
    private bool _scanAgain;
    private bool _fillingArt;
    private bool _fillArtAgain;
    private bool _isScanning;
    private bool _isFirstRun;
    private DateTimeOffset? _lastScan;
    private string? _lastError;
    private string? _notice;

    private LibraryStore()
    {
        _webArt = new WebArtService(_repository);
        _covers = new CoverService(_webArt, _repository);
        _noticeTimer.Tick += (_, _) =>
        {
            _noticeTimer.Stop();
            Notice = null;
        };
    }

    public static LibraryStore Instance { get; } = new();

    /// <summary>Itens visíveis (não escondidos).</summary>
    public ObservableCollection<AppItemViewModel> Items { get; } = [];

    public ObservableCollection<AppItemViewModel> HiddenItems { get; } = [];

    public ObservableCollection<CollectionViewModel> Collections { get; } = [];

    /// <summary>Andamento por origem durante o escaneamento (tela de primeira execução).</summary>
    public ObservableCollection<SourceProgressViewModel> Progress { get; } = [];

    /// <summary>Disparado depois de cada recarga, para as telas refazerem estantes e filtros.</summary>
    public event EventHandler? Reloaded;

    public bool IsScanning
    {
        get => _isScanning;
        private set => SetProperty(ref _isScanning, value);
    }

    /// <summary>A biblioteca estava vazia ao abrir: mostra a tela de boas-vindas até o primeiro escaneamento terminar.</summary>
    public bool IsFirstRun
    {
        get => _isFirstRun;
        set => SetProperty(ref _isFirstRun, value);
    }

    public DateTimeOffset? LastScan
    {
        get => _lastScan;
        private set => SetProperty(ref _lastScan, value);
    }

    public string? LastError
    {
        get => _lastError;
        private set => SetProperty(ref _lastError, value);
    }

    /// <summary>Aviso curto no rodapé da janela (ex.: "Não foi possível abrir...").</summary>
    public string? Notice
    {
        get => _notice;
        private set => SetProperty(ref _notice, value);
    }

    /// <summary>Uma desinstalação foi entregue a um launcher; reescaneia quando a janela voltar ao foco.</summary>
    public bool PendingRescan { get; set; }

    public IReadOnlyList<SourceScanReport> LastReports { get; private set; } = [];

    public void ShowNotice(string text)
    {
        Notice = text;
        _noticeTimer.Stop();
        _noticeTimer.Start();
    }

    /// <summary>Chamado uma vez quando a janela abre.</summary>
    public async Task StartAsync()
    {
        try
        {
            await Task.Run(_repository.Initialize);
            await ReloadAsync();
            IsFirstRun = Items.Count == 0 && HiddenItems.Count == 0;
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            LastError = ex.Message;
        }

        await RescanAsync();
    }

    /// <summary>
    /// Escaneia o computador. Termina quando a lista está pronta; ícones e capas chegam depois, em segundo plano.
    /// Pedido no meio de um escaneamento não se perde: ele roda de novo no fim.
    /// </summary>
    public Task RescanAsync()
    {
        PendingRescan = false;
        if (IsScanning)
        {
            _scanAgain = true;
            return _scan;
        }

        IsScanning = true;
        return _scan = ScanAsync();
    }

    /// <summary>O usuário mandou desinstalar: quando não aparecer mais num escaneamento, o item sai na hora.</summary>
    public void ExpectRemoval(string key) => _uninstalled.Add(key);

    private async Task ScanAsync()
    {
        try
        {
            do
            {
                _scanAgain = false;
                await ScanOnceAsync();
            }
            while (_scanAgain);
        }
        finally
        {
            IsScanning = false;
        }

        _ = FillArtAsync();
    }

    private async Task ScanOnceAsync()
    {
        LastError = null;
        try
        {
            var disabled = App.Settings.Current.DisabledSources;
            var service = new ScanService(DefaultSources.Create().Where(s => !disabled.Contains(s.Source)));

            Progress.Clear();
            foreach (var source in service.Sources)
            {
                Progress.Add(new SourceProgressViewModel(source));
            }

            // Progress<T> devolve os avisos na thread da interface.
            var progress = new Progress<SourceScanProgress>(p => Progress.FirstOrDefault(x => x.Source == p.Source)?.Update(p));
            var result = await service.ScanAsync(progress);
            LastReports = result.Sources;
            // Origem que falhou ou disco desconectado: os itens deles ficam, em vez de sumirem no próximo escaneamento.
            var keep = UnseenPolicy.Create(result.Sources, Directory.Exists);
            var uninstalled = _uninstalled.ToHashSet(StringComparer.Ordinal);
            await Task.Run(() => _repository.ApplyScan(result.Entries, DateTimeOffset.Now, keep, uninstalled));
            LastScan = DateTimeOffset.Now;
            await ReloadAsync();
            _uninstalled.IntersectWith(Items.Concat(HiddenItems).Select(i => i.Key));
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            LastError = ex.Message;
        }
    }

    /// <summary>Ícones e capas que faltam, uma busca por vez, sem prender o botão de reescanear.</summary>
    private async Task FillArtAsync()
    {
        if (_fillingArt)
        {
            _fillArtAgain = true; // um escaneamento terminou durante a busca: há itens que ela não viu
            return;
        }

        _fillingArt = true;
        try
        {
            do
            {
                _fillArtAgain = false;
                if (await Task.Run(ExtractMissingIcons) > 0)
                {
                    await ReloadAsync();
                }

                if (await FillMissingCoversAsync() > 0)
                {
                    await ReloadAsync();
                }

                if (await FillWebIconsAsync() > 0)
                {
                    await ReloadAsync();
                }
            }
            while (_fillArtAgain);
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            LastError = ex.Message;
        }
        finally
        {
            _fillingArt = false;
        }
    }

    public Task SetFavoriteAsync(AppItemViewModel item, bool favorite) => Change(() => _repository.SetFavorite(item.Key, favorite));

    public Task RenameAsync(AppItemViewModel item, string? name) => Change(() => _repository.SetCustomName(item.Key, name));

    public Task SetCustomIconAsync(AppItemViewModel item, string? iconPath) => Change(() => _repository.SetCustomIcon(item.Key, iconPath));

    public Task SetCoverAsync(string key, string? coverPath) => Change(() => _repository.SetCover(key, coverPath));

    public Task RemoveCoverAsync(string key) => Change(() => _repository.SetCover(key, "", removedByUser: true));

    public Task SetRunAsAdminAsync(AppItemViewModel item, bool value) => Change(() => _repository.SetRunAsAdmin(item.Key, value));

    /// <summary>Jogo ou aplicativo à mão; null volta ao que a detecção disse.</summary>
    public Task SetKindAsync(AppItemViewModel item, AppKind? kind) => Change(() => _repository.SetKindOverride(item.Key, kind));

    public Task SetLaunchArgsAsync(AppItemViewModel item, string? args) => Change(() => _repository.SetLaunchArgs(item.Key, args));

    /// <summary>Chamado de fora da thread da interface (fim de uma sessão de jogo).</summary>
    public Task RecordPlayAsync(string key, DateTimeOffset startedAt, TimeSpan duration) =>
        System.Windows.Application.Current.Dispatcher.InvokeAsync(() => Change(() => _repository.RecordPlay(key, startedAt, duration))).Task.Unwrap();

    public Task SetHiddenAsync(string key, bool hidden) => Change(() => _repository.SetHidden(key, hidden));

    public Task AddManualAsync(AppEntry entry, string? launchArgs, long? collectionId) => Change(() =>
    {
        _repository.AddManual(entry, launchArgs, DateTimeOffset.Now);
        if (collectionId is { } id)
        {
            _repository.AddToCollection(id, entry.Key);
        }

        if (entry.IconSource is not null && _icons.GetOrCreate(entry.IconSource) is { } png)
        {
            _repository.SetIconPath(entry.Key, png);
        }
    });

    public Task RemoveManualAsync(AppItemViewModel item) => Change(() => _repository.RemoveManual(item.Key));

    public async Task<long> CreateCollectionAsync(string name, AppItemViewModel? firstItem = null)
    {
        long id = 0;
        await Change(() =>
        {
            id = _repository.CreateCollection(name);
            if (firstItem is not null)
            {
                _repository.AddToCollection(id, firstItem.Key);
            }
        });
        return id;
    }

    public Task RenameCollectionAsync(long id, string name) => Change(() => _repository.RenameCollection(id, name));

    public Task DeleteCollectionAsync(long id) => Change(() => _repository.DeleteCollection(id));

    public Task AddToCollectionAsync(long id, AppItemViewModel item) => Change(() => _repository.AddToCollection(id, item.Key));

    public Task RemoveFromCollectionAsync(long id, AppItemViewModel item) => Change(() => _repository.RemoveFromCollection(id, item.Key));

    private async Task Change(Action write)
    {
        try
        {
            await Task.Run(write);
            await ReloadAsync();
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            ShowNotice(LocalizationService.Format("Status_Error", ex.Message));
        }
    }

    private async Task ReloadAsync()
    {
        // Uma recarga por vez: sem isso, uma leitura antiga (da busca de capas) poderia aparecer por cima de uma
        // mudança que o usuário acabou de fazer.
        await _reloadGate.WaitAsync();
        try
        {
            var (items, collections) = await Task.Run(() => (_repository.GetAll(), _repository.GetCollections()));
            Show(items, collections);
        }
        finally
        {
            _reloadGate.Release();
        }
    }

    private void Show(IReadOnlyList<LibraryItem> items, IReadOnlyList<Collection> collections)
    {
        Items.Clear();
        HiddenItems.Clear();
        var byKey = new Dictionary<string, AppItemViewModel>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            var vm = new AppItemViewModel(item);
            byKey[vm.Key] = vm;
            (item.Hidden ? HiddenItems : Items).Add(vm);
        }

        Collections.Clear();
        foreach (var c in collections)
        {
            Collections.Add(new CollectionViewModel(c, c.AppKeys.Select(k => byKey.GetValueOrDefault(k)).OfType<AppItemViewModel>().Where(i => !i.Item.Hidden).ToList()));
        }

        Reloaded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Gera os ícones que faltam ou que vieram de uma versão antiga do extrator (32 px).</summary>
    private int ExtractMissingIcons()
    {
        var count = 0;
        foreach (var item in _repository.GetAll())
        {
            var entry = item.Entry;
            if (entry.IconSource is null || (IconCache.IsCurrent(entry.IconPath, entry.IconSource) && File.Exists(entry.IconPath)))
            {
                continue;
            }

            if (_icons.GetOrCreate(entry.IconSource) is { } png)
            {
                _repository.SetIconPath(entry.Key, png);
                _repository.ResetIconCheck(entry.Key); // ícone novo: avalia de novo
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Procura capas para os jogos que ainda não têm. Quem não tem nenhuma é procurado de novo depois de 30 dias;
    /// se faltou internet, já no próximo escaneamento. Capa tirada pelo usuário não volta sozinha.
    /// </summary>
    private async Task<int> FillMissingCoversAsync()
    {
        var settings = App.Settings.Current;
        var games = Items.Select(i => i.Item)
            .Where(i => i.Kind == AppKind.Game && string.IsNullOrEmpty(i.CoverPath) && !i.CoverRemovedByUser)
            .ToList();
        var pending = await Task.Run(() => games.Where(i => _covers.ShouldSearch(i, settings)).ToList());
        var count = 0;
        using var gate = new SemaphoreSlim(4);
        await Task.WhenAll(pending.Select(async item =>
        {
            await gate.WaitAsync();
            try
            {
                var path = await _covers.FindAsync(item, settings);
                if (path is null)
                {
                    return; // não deu para procurar em tudo: tenta de novo no próximo escaneamento
                }

                var changed = await Task.Run(() => _repository.FillCover(item.Entry.Key, path));
                if (changed && path.Length > 0)
                {
                    Interlocked.Increment(ref count);
                }
            }
            catch (Exception ex) when (IsStorageError(ex))
            {
                // uma capa com problema (arquivo em uso, por exemplo) não para as outras; tenta de novo no próximo escaneamento
            }
            finally
            {
                gate.Release();
            }
        }));

        return count;
    }

    /// <summary>Esquece a capa e procura de novo (cache da Steam, CDN ou SteamGridDB).</summary>
    public async Task RefetchCoverAsync(AppItemViewModel item)
    {
        var path = await _covers.FindAsync(item.Item with { CoverPath = null }, App.Settings.Current);
        if (path is not null)
        {
            await Change(() => _repository.SetCover(item.Key, path));
        }

        if (string.IsNullOrEmpty(path))
        {
            ShowNotice(LocalizationService.Format("Notice_NoCover", item.Name));
        }
    }

    /// <summary>
    /// Avalia os ícones ainda não avaliados pelas regras atuais. O do PC, quando é bom, já é a logo verdadeira e
    /// fica; pequeno, genérico ou ausente é trocado por um da internet, quando há. Quatro buscas por vez.
    /// </summary>
    private async Task<int> FillWebIconsAsync()
    {
        var settings = App.Settings.Current;
        var pending = Items.Concat(HiddenItems).Select(i => i.Item)
            .Where(i => i.NeedsIconCheck)
            .ToList();
        var count = 0;
        using var gate = new SemaphoreSlim(4);
        await Task.WhenAll(pending.Select(async item =>
        {
            await gate.WaitAsync();
            try
            {
                var grade = await Task.Run(() => IconGrader.Grade(item.Entry.IconSource, item.Entry.IconPath));
                if (grade == IconGrade.Good)
                {
                    await Task.Run(() => _repository.FillWebIcon(item.Entry.Key, ""));
                    if (!string.IsNullOrEmpty(item.WebIcon))
                    {
                        Interlocked.Increment(ref count);
                    }

                    return;
                }

                if (settings.DownloadIcons && await _webArt.FindIconAsync(item, settings, grade) is { } path)
                {
                    await Task.Run(() => _repository.FillWebIcon(item.Entry.Key, path));
                    Interlocked.Increment(ref count);
                }
            }
            catch (Exception ex) when (IsStorageError(ex))
            {
                // um item com problema não para os outros
            }
            finally
            {
                gate.Release();
            }
        }));

        return count;
    }

    /// <summary>Procura de novo um ícone na internet, mesmo que o local seja bom ou a busca já tenha falhado.</summary>
    public async Task RefetchIconAsync(AppItemViewModel item)
    {
        var path = await _webArt.FindIconAsync(item.Item, App.Settings.Current, IconGrade.None, force: true);
        if (path is null)
        {
            ShowNotice(LocalizationService.Format("Notice_NoWebIcon", item.Name));
            return;
        }

        await Change(() => _repository.SetWebIcon(item.Key, path, byUser: true));
    }

    /// <summary>Volta ao ícone detectado no PC.</summary>
    public Task ResetWebIconAsync(AppItemViewModel item) => Change(() => _repository.SetWebIcon(item.Key, "", byUser: true));

    private static bool IsStorageError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException;
}
