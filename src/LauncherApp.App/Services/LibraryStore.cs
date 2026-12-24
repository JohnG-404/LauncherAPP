using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using LauncherApp.App.ViewModels;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Core.Sources;
using LauncherApp.Data;
using LauncherApp.Detection.Folders;
using LauncherApp.Detection.Icons;
using LauncherApp.Detection.Usage;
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
    private static readonly TimeSpan NoticeTime = TimeSpan.FromSeconds(6);

    /// <summary>Um aviso com botão dá tempo de ler e clicar.</summary>
    private static readonly TimeSpan NoticeTimeWithAction = TimeSpan.FromSeconds(12);

    private readonly DispatcherTimer _noticeTimer = new();
    private readonly SemaphoreSlim _reloadGate = new(1);
    private readonly HashSet<string> _uninstalled = new(StringComparer.Ordinal);
    private Dictionary<string, AppItemViewModel> _byKey = new(StringComparer.Ordinal);
    private readonly TaskCompletionSource _loaded = new();
    private HashSet<string> _inCollections = [];
    private bool _backingUp;
    private int _warming;
    private Task _scan = Task.CompletedTask;
    private bool _scanAgain;
    private bool _fillingArt;
    private bool _fillArtAgain;
    private bool _isMeasuring;
    private bool _measureAgain;
    private bool _isScanning;
    private bool _isFirstRun;
    private DateTimeOffset? _lastScan;
    private string? _lastError;
    private string? _notice;
    private string? _noticeActionLabel;
    private Action? _noticeAction;
    private string? _error;
    private bool _isErrorNotice;
    private string? _downloadText;
    private int _downloadPercent;

    private LibraryStore()
    {
        _webArt = new WebArtService(_repository);
        _covers = new CoverService(_webArt, _repository);
        _noticeTimer.Tick += (_, _) =>
        {
            ClearNotice();
        };
        NoticeCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(() =>
        {
            var action = _noticeAction;
            ClearNotice();
            action?.Invoke();
        });
        CloseNoticeCommand = new CommunityToolkit.Mvvm.Input.RelayCommand(CloseError);
    }

    public static LibraryStore Instance { get; } = new();

    /// <summary>Itens visíveis (não escondidos).</summary>
    public ObservableCollection<AppItemViewModel> Items { get; } = [];

    public ObservableCollection<AppItemViewModel> HiddenItems { get; } = [];

    public ObservableCollection<CollectionViewModel> Collections { get; } = [];

    /// <summary>Andamento por origem durante o escaneamento (tela de primeira execução).</summary>
    public ObservableCollection<SourceProgressViewModel> Progress { get; } = [];

    /// <summary>Termina quando a biblioteca guardada foi lida pela primeira vez, ou não pôde ser.</summary>
    public Task Loaded => _loaded.Task;

    /// <summary>O item desta chave, mesmo escondido.</summary>
    public AppItemViewModel? Find(string key) => _byKey.GetValueOrDefault(key);

    /// <summary>
    /// Fica na lista principal. Um componente (driver, biblioteca) só fica se o usuário mostrou que o quer: favorito ou
    /// numa coleção.
    /// </summary>
    public bool IsMain(AppItemViewModel item) => !item.IsComponent || item.IsFavorite || _inCollections.Contains(item.Key);

    /// <summary>Os usados por último. Vazio se o usuário desligou os recentes.</summary>
    public IReadOnlyList<AppItemViewModel> Recent(int count) =>
        App.Settings.Current.ShowRecents ? Recents.Of(Items, i => i.Item, count) : [];

    /// <summary>Disparado depois de cada recarga, para as telas refazerem estantes e filtros.</summary>
    public event EventHandler? Reloaded;

    public bool IsScanning
    {
        get => _isScanning;
        private set => SetProperty(ref _isScanning, value);
    }

    /// <summary>Calculando o tamanho das pastas de quem não informa.</summary>
    public bool IsMeasuring
    {
        get => _isMeasuring;
        private set => SetProperty(ref _isMeasuring, value);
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

    /// <summary>Texto do botão do aviso ("Desfazer"); null = aviso sem botão.</summary>
    public string? NoticeActionLabel
    {
        get => _noticeActionLabel;
        private set => SetProperty(ref _noticeActionLabel, value);
    }

    public System.Windows.Input.ICommand NoticeCommand { get; }

    /// <summary>O aviso na tela é de um erro: não some sozinho e tem um botão de fechar.</summary>
    public bool IsErrorNotice
    {
        get => _isErrorNotice;
        private set => SetProperty(ref _isErrorNotice, value);
    }

    public System.Windows.Input.ICommand CloseNoticeCommand { get; }

    /// <summary>Andamento do download da atualização, à parte dos avisos: fica até terminar.</summary>
    public string? DownloadText
    {
        get => _downloadText;
        private set => SetProperty(ref _downloadText, value);
    }

    public int DownloadPercent
    {
        get => _downloadPercent;
        private set => SetProperty(ref _downloadPercent, value);
    }

    /// <summary>Uma desinstalação foi entregue a um launcher; reescaneia quando a janela voltar ao foco.</summary>
    public bool PendingRescan { get; set; }

    public IReadOnlyList<SourceScanReport> LastReports { get; private set; } = [];

    /// <param name="actionLabel">Texto do botão ao lado do aviso, com <paramref name="action"/>.</param>
    public void ShowNotice(string text, string? actionLabel = null, Action? action = null, TimeSpan? time = null)
    {
        Notice = text;
        IsErrorNotice = false;
        NoticeActionLabel = actionLabel;
        _noticeAction = action;
        _noticeTimer.Stop();
        _noticeTimer.Interval = time ?? (action is null ? NoticeTime : NoticeTimeWithAction);
        _noticeTimer.Start();
    }

    /// <summary>Um erro fica na tela até ser fechado. Um aviso curto pode passar por cima, e o erro volta depois dele.</summary>
    public void ShowError(string text)
    {
        _error = text;
        ClearNotice();
    }

    /// <summary>Fecha o erro, se houver um.</summary>
    /// <returns>False se não havia erro.</returns>
    public bool DismissError()
    {
        if (_error is null)
        {
            return false;
        }

        CloseError();
        return true;
    }

    private void CloseError()
    {
        _error = null;
        if (IsErrorNotice)
        {
            ClearNotice();
        }
    }

    /// <summary>Tira um aviso que deixou de fazer sentido, se for ele que ainda está na tela.</summary>
    public void CloseNotice(string text)
    {
        if (Notice == text)
        {
            ClearNotice();
        }
    }

    /// <summary>Mostra o andamento do download; null tira da tela.</summary>
    public void ShowDownload(string? text, int percent = 0)
    {
        DownloadText = text;
        DownloadPercent = percent;
    }

    /// <summary>Tira o aviso da tela. Se um erro ainda não foi fechado, é ele que aparece.</summary>
    private void ClearNotice()
    {
        _noticeTimer.Stop();
        Notice = _error;
        IsErrorNotice = _error is not null;
        NoticeActionLabel = null;
        _noticeAction = null;
    }

    /// <summary>Chamado uma vez quando a janela abre.</summary>
    public async Task StartAsync()
    {
        try
        {
            await Task.Run(_repository.Initialize);
            await ReloadAsync();
            IsFirstRun = Items.Count == 0 && HiddenItems.Count == 0;
            PlayTracker.Resume(await Task.Run(_repository.GetOpenSessions));
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            LastError = ex.Message;
        }
        finally
        {
            _loaded.TrySetResult();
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

    /// <summary>Troca as pastas extras e escaneia. Os itens de uma pasta tirada da lista saem já.</summary>
    public Task SetGameFoldersAsync(IReadOnlyList<string> folders)
    {
        foreach (var item in Items.Concat(HiddenItems).Where(i => i.Source == AppSource.Folder && !PortableFolders.IsInside(i.Item.Entry.ExePath, folders)))
        {
            ExpectRemoval(item.Key);
        }

        App.Settings.Save(App.Settings.Current with { GameFolders = [.. folders] });
        return RescanAsync();
    }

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
        _ = MeasureSizesAsync();
        _ = BackupAsync();
    }

    /// <summary>O backup automático, se já é hora de fazer outro.</summary>
    public async Task BackupAsync()
    {
        if (_backingUp || IsScanning)
        {
            return;
        }

        _backingUp = true;
        try
        {
            await Task.Run(() => new AutoBackup(Core.AppPaths.DataDir).Run(Updater.Current.ToString(3), DateTimeOffset.Now));
        }
        catch (Exception ex) when (IsStorageError(ex) || ex is BackupException)
        {
            CrashLog.Write(ex, "Backup automático"); // sem espaço ou pasta protegida: tenta de novo na próxima hora
        }
        finally
        {
            _backingUp = false;
        }
    }

    private async Task ScanOnceAsync()
    {
        LastError = null;
        try
        {
            var disabled = App.Settings.Current.DisabledSources;
            var folders = App.Settings.Current.GameFolders;
            var manual = Items.Concat(HiddenItems).Where(i => i.IsManual).Select(i => i.Item.Entry.ExePath).OfType<string>().ToList();
            IAppSource[] sources = [.. DefaultSources.Create(), new FolderAppSource(folders, manual)];
            var service = new ScanService(sources.Where(s => !disabled.Contains(s.Source)));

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
            var keep = PortableFolders.KeepOnlyChosen(UnseenPolicy.Create(result.Sources, Directory.Exists), folders);
            var uninstalled = _uninstalled.ToHashSet(StringComparer.Ordinal);
            await Task.Run(() =>
            {
                _repository.ApplyScan(result.Entries, DateTimeOffset.Now, keep, uninstalled);
                _repository.SetWindowsUse(UserAssist.Match(_repository.GetAll(), WindowsUsage.Read()));
            });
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

    /// <summary>
    /// Calcula os tamanhos que faltam, uma pasta por vez e com o disco em segundo plano. Os já calculados aparecem aos poucos.
    /// </summary>
    private async Task MeasureSizesAsync()
    {
        if (IsMeasuring)
        {
            _measureAgain = true;
            return;
        }

        IsMeasuring = true;
        try
        {
            do
            {
                _measureAgain = false;
                var due = await Task.Run(() => SizePlan.Due(
                    _repository.GetAll(), BackgroundWork.SharedFolders(), Environment.GetFolderPath(Environment.SpecialFolder.Windows), DateTimeOffset.Now));
                var shown = Environment.TickCount64;
                var pending = false;
                foreach (var target in due)
                {
                    pending |= await BackgroundWork.Run(() =>
                    {
                        if (!IsLocalFolder(target.Folder))
                        {
                            return false; // disco desligado ou de rede: tenta de novo no próximo escaneamento
                        }

                        _repository.SetMeasuredSize(target.Key, FolderSize.Measure(target.Folder, target.Exclude), DateTimeOffset.Now);
                        return true;
                    });
                    if (pending && Environment.TickCount64 - shown > 10_000)
                    {
                        await ReloadAsync();
                        (shown, pending) = (Environment.TickCount64, false);
                    }
                }

                if (pending)
                {
                    await ReloadAsync();
                }
            }
            while (_measureAgain);
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            CrashLog.Write(ex, "Tamanho das pastas"); // o que faltou é calculado no próximo escaneamento
        }
        finally
        {
            IsMeasuring = false;
        }
    }

    private static bool IsLocalFolder(string folder) =>
        UnseenPolicy.RootOf(folder) is { } root && new DriveInfo(root).DriveType != DriveType.Network && Directory.Exists(folder);

    public Task SetFavoriteAsync(IReadOnlyCollection<string> keys, bool favorite) => Change(() => _repository.SetFavorite(keys, favorite));

    public Task SetFavoriteAsync(AppItemViewModel item, bool favorite) => Change(() => _repository.SetFavorite(item.Key, favorite));

    public Task RenameAsync(AppItemViewModel item, string? name) => Change(() => _repository.SetCustomName(item.Key, name));

    public Task SetCustomIconAsync(AppItemViewModel item, string? iconPath) => Change(() => _repository.SetCustomIcon(item.Key, iconPath));

    public Task SetCoverAsync(string key, string? coverPath) => Change(() => _repository.SetCover(key, coverPath));

    public Task RemoveCoverAsync(string key) => Change(() => _repository.SetCover(key, "", removedByUser: true));

    public Task SetRunAsAdminAsync(AppItemViewModel item, bool value) => Change(() => _repository.SetRunAsAdmin(item.Key, value));

    /// <summary>Jogo ou aplicativo à mão; null volta ao que a detecção disse.</summary>
    public Task SetKindAsync(AppItemViewModel item, AppKind? kind) => Change(() => _repository.SetKindOverride(item.Key, kind));

    public Task SetLaunchArgsAsync(AppItemViewModel item, string? args) => Change(() => _repository.SetLaunchArgs(item.Key, args));

    /// <param name="status">Null tira a situação.</param>
    public Task SetStatusAsync(IReadOnlyCollection<string> keys, GameStatus? status) => Change(() => _repository.SetStatus(keys, status));

    public Task SetReviewAsync(string key, GameStatus? status, int? rating, string? notes) => Change(() => _repository.SetReview(key, status, rating, notes));

    /// <summary>Um jogo começou a rodar. Se o banco não deixar gravar, o tempo ainda é somado no fim.</summary>
    public void StartSession(string key, DateTimeOffset startedAt) => TryWrite(() => _repository.StartSession(key, startedAt));

    /// <summary>Guarda até quando estes jogos foram vistos rodando.</summary>
    public void TouchSessions(IReadOnlyCollection<string> keys) => TryWrite(() => _repository.TouchSessions(keys, DateTimeOffset.Now));

    /// <summary>Desconta de uma partida o tempo em que o PC ficou suspenso.</summary>
    public void MoveSession(string key, DateTimeOffset startedAt, DateTimeOffset now) => TryWrite(() => _repository.MoveSession(key, startedAt, now));

    /// <summary>As partidas terminadas de um jogo, ou de todos com null. Vazio se o banco não deixar ler.</summary>
    public async Task<IReadOnlyList<PlayRecord>> GetHistoryAsync(string? key)
    {
        try
        {
            return await Task.Run(() => _repository.GetPlayHistory(key));
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            ShowError(LocalizationService.Format("Status_Error", ex.Message));
            return [];
        }
    }

    /// <summary>Chamado de fora da thread da interface (fim de uma sessão de jogo).</summary>
    public Task EndSessionAsync(string key, DateTimeOffset startedAt, DateTimeOffset endedAt) =>
        System.Windows.Application.Current.Dispatcher.InvokeAsync(() => Change(() => _repository.EndSession(key, startedAt, endedAt, PlayTracker.Minimum))).Task.Unwrap();

    private static void TryWrite(Action write)
    {
        try
        {
            write();
        }
        catch (Exception ex) when (IsStorageError(ex))
        {
            // banco ocupado ou disco cheio: a próxima gravação tenta de novo
        }
    }

    /// <summary>Um item foi aberto: entra em Recentes na hora, sem esperar o fim da sessão.</summary>
    public Task MarkOpenedAsync(string key)
    {
        var now = DateTimeOffset.Now;
        return Change(() => _repository.RecordPlay(key, now, TimeSpan.Zero));
    }

    /// <summary>Tira de Recentes até o próximo uso; null devolve.</summary>
    public Task SetRemovedFromRecentsAsync(string key, DateTimeOffset? at) => Change(() => _repository.SetRemovedFromRecents(key, at));

    public Task SetHiddenAsync(IReadOnlyCollection<string> keys, bool hidden) => Change(() => _repository.SetHidden(keys, hidden));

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

    /// <param name="keys">Os itens com que ela já começa.</param>
    public Task CreateCollectionAsync(string name, IReadOnlyCollection<string> keys) => Change(() => _repository.AddToCollection(_repository.CreateCollection(name), keys));

    /// <summary>Uma coleção automática.</summary>
    public Task CreateCollectionAsync(string name, CollectionRule rule) => Change(() => _repository.CreateCollection(name, rule));

    public Task UpdateCollectionAsync(long id, string name, CollectionRule rule) => Change(() => _repository.UpdateCollection(id, name, rule));

    public Task RenameCollectionAsync(long id, string name) => Change(() => _repository.RenameCollection(id, name));

    /// <summary>Leva a coleção para o lugar da que está em <paramref name="index"/>.</summary>
    public Task MoveCollectionAsync(long id, int index)
    {
        var ids = Collections.Select(c => c.Id).Where(i => i != id).ToList();
        ids.Insert(Math.Clamp(index, 0, ids.Count), id);
        return Change(() => _repository.SetCollectionOrder(ids));
    }

    public Task DeleteCollectionAsync(long id) => Change(() => _repository.DeleteCollection(id));

    public Task AddToCollectionAsync(long id, IReadOnlyCollection<string> keys) => Change(() => _repository.AddToCollection(id, keys));

    public Task RemoveFromCollectionAsync(long id, IReadOnlyCollection<string> keys) => Change(() => _repository.RemoveFromCollection(id, keys));

    /// <summary>Null enquanto um escaneamento ou a busca de capas estão criando arquivos.</summary>
    public async Task<UnusedFiles?> FindUnusedFilesAsync()
    {
        if (IsScanning || _fillingArt)
        {
            return null;
        }

        return await Task.Run(() =>
        {
            var unused = StorageCleanup.FindUnused(Core.AppPaths.DataDir, _repository.GetImagePaths(), DateTimeOffset.Now);

            // Com outra pasta de dados (testes de tela), os instaladores são os do app de verdade.
            return Core.AppPaths.IsCustom ? unused : unused.With(StorageCleanup.FindOldInstallers(Path.GetTempPath(), DateTimeOffset.Now));
        });
    }

    public Task<long> DeleteUnusedFilesAsync(UnusedFiles unused) => Task.Run(() => StorageCleanup.Delete(_repository, unused));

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
            var (items, collections) = await Task.Run(() => (_repository.GetAll().Select(i => (i, ArtStamp.Of(i))).ToList(), _repository.GetCollections()));
            Show(items, collections);
        }
        finally
        {
            _reloadGate.Release();
        }
    }

    /// <summary>Leva a leitura do banco para a tela. Quem já estava continua com o mesmo objeto; só o que mudou é redesenhado.</summary>
    private void Show(IReadOnlyList<(LibraryItem Item, ArtStamp Art)> items, IReadOnlyList<Collection> collections)
    {
        var byKey = new Dictionary<string, AppItemViewModel>(StringComparer.Ordinal);
        var visible = new List<AppItemViewModel>();
        var hidden = new List<AppItemViewModel>();
        foreach (var (item, art) in items)
        {
            if (_byKey.TryGetValue(item.Entry.Key, out var vm))
            {
                vm.Update(item, art);
            }
            else
            {
                vm = new AppItemViewModel(item, art);
            }

            byKey[vm.Key] = vm;
            (item.Hidden ? hidden : visible).Add(vm);
        }

        _byKey = byKey;
        _inCollections = collections.SelectMany(c => c.AppKeys).ToHashSet(StringComparer.Ordinal);
        CollectionSync.Apply(Items, visible);
        CollectionSync.Apply(HiddenItems, hidden);

        var known = Collections.ToDictionary(c => c.Id);
        var now = DateTimeOffset.Now;
        CollectionSync.Apply(Collections, collections.Select(c =>
        {
            var vm = known.GetValueOrDefault(c.Id) ?? new CollectionViewModel(c.Id);
            var keys = c.IsAutomatic ? c.Rule?.Apply(visible.Select(i => i.Item), now).Select(i => i.Entry.Key) ?? [] : c.AppKeys;
            vm.Update(c, keys.Select(k => byKey.GetValueOrDefault(k)).OfType<AppItemViewModel>().Where(i => !i.Item.Hidden).ToList());
            return vm;
        }).ToList());
        for (var i = 0; i < Collections.Count; i++)
        {
            Collections[i].SetPlace(i, Collections.Count);
        }

        Reloaded?.Invoke(this, EventArgs.Empty);
        if (App.Settings.Current.LibraryView.IsGrid)
        {
            _ = WarmArtAsync();
        }
    }

    /// <summary>Lê aos poucos os ícones e os fundos borrados que ainda não apareceram, para a rolagem não esperar o disco.</summary>
    private async Task WarmArtAsync()
    {
        var turn = ++_warming; // uma recarga nova recomeça com a lista atual
        foreach (var item in Items.ToList())
        {
            if (turn != _warming)
            {
                return;
            }

            await item.WarmArtAsync(withCover: false);
        }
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
