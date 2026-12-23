using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Shell;
using LauncherApp.App.ViewModels;
using LauncherApp.Core;
using LauncherApp.Core.Actions;
using LauncherApp.Core.Library;
using LauncherApp.Detection.Icons;

namespace LauncherApp.App.Services;

/// <summary>
/// Recentes e favoritos no clique direito do ícone da barra de tarefas. O Windows guarda a lista, que funciona também com
/// o app fechado: cada item abre o LauncherAPP com o pedido (<see cref="OpenRequests"/>).
/// </summary>
public static class TaskbarList
{
    /// <summary>O Windows mostra cerca de dez linhas ao todo.</summary>
    private const int PerCategory = 5;

    private sealed record Line(string Key, string Title, string Category, string? Icon);

    private static List<Line>? _shown;
    private static bool _busy;
    private static bool _again;

    public static void Start()
    {
        LibraryStore.Instance.Reloaded += (_, _) => _ = UpdateAsync();
        LocalizationService.LanguageChanged += (_, _) => _ = UpdateAsync();
        App.Settings.Changed += (_, _) => _ = UpdateAsync();
    }

    private static async Task UpdateAsync()
    {
        await LibraryStore.Instance.Loaded; // antes disso a biblioteca ainda parece vazia
        if (_busy)
        {
            _again = true;
            return;
        }

        _busy = true;
        try
        {
            do
            {
                _again = false;
                var wanted = Wanted();
                var lines = await Task.Run(() => wanted.Select(w => new Line(w.Item.Entry.Key, w.Item.DisplayName, w.Category, ShellIcons.For(w.Item))).ToList());
                if (_shown is null || !lines.SequenceEqual(_shown))
                {
                    _shown = lines;
                    Show(lines);
                }
            }
            while (_again);
        }
        finally
        {
            _busy = false;
        }
    }

    private static List<(LibraryItem Item, string Category)> Wanted()
    {
        var store = LibraryStore.Instance;
        var recent = store.Recent(PerCategory).Where(i => i.CanOpen).Select(i => (i.Item, LocalizationService.Get("Shelf_Recent")));
        var favorites = store.Items.Where(i => i.IsFavorite && i.CanOpen).OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).Take(PerCategory)
            .Select(i => (i.Item, LocalizationService.Get("Shelf_Favorites")));
        return [.. recent, .. favorites];
    }

    private static void Show(IReadOnlyList<Line> lines)
    {
        if (Environment.ProcessPath is not { } app)
        {
            return;
        }

        var list = new JumpList();
        foreach (var line in lines)
        {
            list.JumpItems.Add(new JumpTask
            {
                Title = line.Title,
                CustomCategory = line.Category,
                ApplicationPath = app,
                Arguments = OpenRequests.ArgumentFor(line.Key),
                IconResourcePath = line.Icon ?? app,
            });
        }

        // "Remover desta lista", no menu do Windows: vale também para a estante de recentes.
        list.JumpItemsRemovedByUser += (_, e) =>
        {
            foreach (var task in e.RemovedItems.OfType<JumpTask>().Where(t => t.CustomCategory == LocalizationService.Get("Shelf_Recent")))
            {
                if (OpenRequests.KeyFrom([task.Arguments]) is { } key)
                {
                    _ = LibraryStore.Instance.SetRemovedFromRecentsAsync(key, DateTimeOffset.Now);
                }
            }
        };

        try
        {
            list.Apply();
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            CrashLog.Write(ex, "Lista da barra de tarefas"); // é só um acesso a mais: o app segue sem ela
        }
    }
}

/// <summary>O ícone de um item para o Windows, que só aceita .exe e .ico: as imagens do app são convertidas.</summary>
public static class ShellIcons
{
    public static string? For(LibraryItem item)
    {
        var own = new[] { item.Entry.IconSource, item.Entry.ExePath }.FirstOrDefault(f => f is not null && IsIconFile(f) && File.Exists(f));
        return item.CustomIcon is not null || own is null ? FromImage(item.DisplayIcon) ?? own : own;
    }

    private static bool IsIconFile(string file) =>
        file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".ico", StringComparison.OrdinalIgnoreCase);

    private static string? FromImage(string? image)
    {
        try
        {
            if (string.IsNullOrEmpty(image) || !File.Exists(image))
            {
                return null;
            }

            var folder = Path.Combine(AppPaths.DataDir, "shortcuts");
            var target = Path.Combine(folder, Path.GetFileNameWithoutExtension(image) + ".ico");
            if (File.Exists(target) && File.GetLastWriteTimeUtc(target) >= File.GetLastWriteTimeUtc(image))
            {
                return target;
            }

            if (IcoFile.FromPng(File.ReadAllBytes(image)) is not { } icon)
            {
                return null;
            }

            Directory.CreateDirectory(folder);
            File.WriteAllBytes(target, icon);
            return target;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
