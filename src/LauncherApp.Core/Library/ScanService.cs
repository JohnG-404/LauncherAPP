using System.Diagnostics;
using LauncherApp.Core.Models;
using LauncherApp.Core.Sources;

namespace LauncherApp.Core.Library;

public sealed record SourceScanReport(AppSource Source, int Count, TimeSpan Elapsed, string? Error);

public sealed record ScanResult(IReadOnlyList<AppEntry> Entries, IReadOnlyList<SourceScanReport> Sources);

/// <summary>Roda todos os detectores disponíveis em paralelo e junta o resultado.</summary>
public sealed class ScanService(IEnumerable<IAppSource> sources)
{
    private readonly IReadOnlyList<IAppSource> _sources = sources.ToList();

    public async Task<ScanResult> ScanAsync(CancellationToken cancellationToken = default)
    {
        var tasks = _sources.Select(source => Task.Run(() => RunOne(source, cancellationToken), cancellationToken));
        var results = await Task.WhenAll(tasks).ConfigureAwait(false);

        var merged = LibraryMerger.Merge(results.SelectMany(r => r.Entries));
        return new ScanResult(merged, results.Select(r => r.Report).ToList());
    }

    private static async Task<(IReadOnlyList<AppEntry> Entries, SourceScanReport Report)> RunOne(IAppSource source, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            if (!source.IsAvailable())
            {
                return ([], new SourceScanReport(source.Source, 0, watch.Elapsed, null));
            }

            var entries = await source.ScanAsync(ct).ConfigureAwait(false);
            return (entries, new SourceScanReport(source.Source, entries.Count, watch.Elapsed, null));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Uma origem quebrada não pode derrubar as outras.
            return ([], new SourceScanReport(source.Source, 0, watch.Elapsed, ex.Message));
        }
    }
}
