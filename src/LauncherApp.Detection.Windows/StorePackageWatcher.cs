using Windows.ApplicationModel;

namespace LauncherApp.Detection.Windows;

/// <summary>Avisa quando o Windows termina de instalar ou remover um app da Microsoft Store.</summary>
public sealed class StorePackageWatcher : IDisposable
{
    private readonly PackageCatalog _catalog;
    private readonly Action _changed;

    private StorePackageWatcher(PackageCatalog catalog, Action changed)
    {
        _catalog = catalog;
        _changed = changed;
        catalog.PackageInstalling += OnInstalling;
        catalog.PackageUninstalling += OnUninstalling;
    }

    /// <param name="changed">Chamado em outra thread.</param>
    /// <returns>Null se o Windows não deixar acompanhar.</returns>
    public static StorePackageWatcher? TryStart(Action changed)
    {
        try
        {
            return new StorePackageWatcher(PackageCatalog.OpenForCurrentUser(), changed);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            return null;
        }
    }

    public void Dispose()
    {
        _catalog.PackageInstalling -= OnInstalling;
        _catalog.PackageUninstalling -= OnUninstalling;
    }

    private void OnInstalling(PackageCatalog sender, PackageInstallingEventArgs args)
    {
        if (args.IsComplete)
        {
            _changed();
        }
    }

    private void OnUninstalling(PackageCatalog sender, PackageUninstallingEventArgs args)
    {
        if (args.IsComplete)
        {
            _changed();
        }
    }
}
