using LauncherApp.Core.Models;

namespace LauncherApp.Core.Sources;

/// <summary>
/// Um detector de aplicativos. Cada origem (registro, Steam, Epic...) implementa esta interface;
/// adicionar uma origem nova é criar uma classe nova, sem mexer no resto.
/// </summary>
public interface IAppSource
{
    AppSource Source { get; }

    /// <summary>Se a origem existe neste PC (ex.: a Steam está instalada).</summary>
    bool IsAvailable();

    Task<IReadOnlyList<AppEntry>> ScanAsync(CancellationToken cancellationToken = default);
}
