using System.Diagnostics;
using LauncherApp.Core.Models;
using LauncherApp.Core.Sources;

namespace LauncherApp.Core.Library;

public sealed record SourceScanReport(AppSource Source, int Count, TimeSpan Elapsed, string? Error);

public enum SourceScanState
{
    Running,
    Done,
    Skipped,
    Failed,
}

/// <summary>Andamento de uma origem, para a tela de primeira execução.</summary>
public sealed record SourceScanProgress(AppSource Source, SourceScanState State, int Count = 0);

public sealed record ScanResult(IReadOnlyList<AppEntry> Entries, IReadOnlyList<SourceScanReport> Sources);

/// <summary>Roda todos os detectores disponíveis em paralelo e junta o resultado.</summary>
public sealed class ScanService(IEnumerable<IAppSource> sources)
{
    private readonly IReadOnlyList<IAppSource> _sources = sources.ToList();

    public IReadOnlyList<AppSource> Sources => _sources.Select(s => s.Source).ToList();

    public async Task<ScanResult> ScanAsync(CancellationToken cancellationToken = default) => await ScanAsync(null, cancellationToken).ConfigureAwait(false);

    public async Task<ScanResult> ScanAsync(IProgress<SourceScanProgress>? progress, CancellationToken cancellationToken = default)
    {
        var tasks = _sources.Select(source => Task.Run(() => RunOne(source, progress, cancellationToken), cancellationToken));
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        var merged = LibraryMerger.Merge(results.SelectMany(r => r.Entries)).Select(MarkComponent).ToList();
        return new ScanResult(merged, results.Select(r => r.Report).ToList());
    }

    /// <summary>
    /// O que o registro lista e não tem o que abrir, nem pelos atalhos do Menu Iniciar: drivers, bibliotecas, serviços.
    /// Só depois da junção dá para saber.
    /// </summary>
    private static AppEntry MarkComponent(AppEntry entry) =>
        entry is { Source: AppSource.Registry, Kind: AppKind.App } && string.IsNullOrWhiteSpace(entry.ExePath) && string.IsNullOrWhiteSpace(entry.LaunchUri)
            ? entry with { Kind = AppKind.Component }
            : entry;

    private static async Task<(IReadOnlyList<AppEntry> Entries, SourceScanReport Report)> RunOne(
        IAppSource source, IProgress<SourceScanProgress>? progress, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            if (!source.IsAvailable())
            {
                progress?.Report(new SourceScanProgress(source.Source, SourceScanState.Skipped));
                return ([], new SourceScanReport(source.Source, 0, watch.Elapsed, null));
            }

            progress?.Report(new SourceScanProgress(source.Source, SourceScanState.Running));
            var entries = await source.ScanAsync(ct).ConfigureAwait(false);
            progress?.Report(new SourceScanProgress(source.Source, SourceScanState.Done, entries.Count));
            return (entries, new SourceScanReport(source.Source, entries.Count, watch.Elapsed, null));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Uma origem quebrada não pode derrubar as outras.
            progress?.Report(new SourceScanProgress(source.Source, SourceScanState.Failed));
            return ([], new SourceScanReport(source.Source, 0, watch.Elapsed, ex.Message));
        }
    }
}
