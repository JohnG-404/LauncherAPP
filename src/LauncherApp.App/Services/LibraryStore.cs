using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using LauncherApp.App.ViewModels;
using LauncherApp.Core.Library;
using LauncherApp.Data;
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
    private bool _isScanning;
    private DateTimeOffset? _lastScan;
    private string? _lastError;

    public static LibraryStore Instance { get; } = new();

    public ObservableCollection<AppItemViewModel> Items { get; } = [];

    public bool IsScanning
    {
        get => _isScanning;
        private set => SetProperty(ref _isScanning, value);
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

    public IReadOnlyList<SourceScanReport> LastReports { get; private set; } = [];

    /// <summary>Chamado uma vez quando a janela abre.</summary>
    public async Task StartAsync()
    {
        try
        {
            await Task.Run(_repository.Initialize);
            await ReloadAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            LastError = ex.Message;
        }

        await RescanAsync();
    }

    public async Task RescanAsync()
    {
        if (IsScanning)
        {
            return;
        }

        IsScanning = true;
        LastError = null;
        try
        {
            var result = await new ScanService(DefaultSources.Create()).ScanAsync();
            LastReports = result.Sources;
            await Task.Run(() => _repository.ApplyScan(result.Entries, DateTimeOffset.Now));
            LastScan = DateTimeOffset.Now;
            await ReloadAsync();

            if (await Task.Run(ExtractMissingIcons) > 0)
            {
                await ReloadAsync();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            LastError = ex.Message;
        }
        finally
        {
            IsScanning = false;
        }
    }

    private async Task ReloadAsync()
    {
        var items = await Task.Run(_repository.GetAll);
        Items.Clear();
        foreach (var item in items.Where(i => !i.Hidden))
        {
            Items.Add(new AppItemViewModel(item));
        }
    }

    private int ExtractMissingIcons()
    {
        var count = 0;
        foreach (var item in _repository.GetAll())
        {
            var entry = item.Entry;
            if (entry.IconSource is null || (entry.IconPath is not null && File.Exists(entry.IconPath)))
            {
                continue;
            }

            if (_icons.GetOrCreate(entry.IconSource) is { } png)
            {
                _repository.SetIconPath(entry.Key, png);
                count++;
            }
        }

        return count;
    }
}
