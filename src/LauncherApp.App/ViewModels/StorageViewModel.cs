using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using LauncherApp.App.Services;
using LauncherApp.Core.Library;

namespace LauncherApp.App.ViewModels;

/// <summary>Um item na lista de espaço.</summary>
/// <param name="Share">Tamanho dele em relação ao maior da lista, de 0 a 1.</param>
public sealed record StorageRow(AppItemViewModel App, double Share);

/// <summary>Um disco: quanto é da biblioteca, de outros arquivos e livre.</summary>
public sealed record DriveRow(DriveSpace Space)
{
    public string Title => LocalizationService.Format("Space_Drive", Space.Root.TrimEnd('\\'));

    public string FreeText => LocalizationService.Format("Space_Free", AppItemViewModel.FormatSize(Space.Free), AppItemViewModel.FormatSize(Space.Total));

    public string ItemsText => LocalizationService.Format("Space_Items", AppItemViewModel.FormatSize(Space.Items));

    public string OtherText => LocalizationService.Format("Space_Other", AppItemViewModel.FormatSize(Space.Other));

    public GridLength ItemsWidth => new(Space.Items, GridUnitType.Star);

    public GridLength OtherWidth => new(Space.Other, GridUnitType.Star);

    public GridLength FreeWidth => new(Space.Free, GridUnitType.Star);
}

/// <summary>A tela de espaço: o que mais ocupa os discos e está sem uso.</summary>
public sealed class StorageViewModel : ObservableObject
{
    private readonly LibraryStore _store = LibraryStore.Instance;
    private int _unusedMonths;

    /// <summary>Do maior para o menor, inclusive os escondidos: eles ocupam espaço do mesmo jeito.</summary>
    public ObservableCollection<StorageRow> Rows { get; } = [];

    public ObservableCollection<DriveRow> Drives { get; } = [];

    /// <summary>Mostra só o que está sem uso há tantos meses; 0 mostra tudo.</summary>
    public int UnusedMonths
    {
        get => _unusedMonths;
        set
        {
            if (SetProperty(ref _unusedMonths, value))
            {
                RefreshRows();
            }
        }
    }

    public string SummaryText { get; private set; } = "";

    /// <summary>Quantos itens ficaram de fora por não ter tamanho, ou que o cálculo ainda está andando; null se nada falta.</summary>
    public string? MissingText { get; private set; }

    public bool IsEmpty => Rows.Count == 0;

    public async Task RefreshAsync()
    {
        RefreshRows();
        var items = Everything().Select(i => i.Item).ToList();
        var drives = await Task.Run(() => DriveSpace.Of(items, FixedDrives()));
        CollectionSync.Apply(Drives, drives.Select(d => new DriveRow(d)).ToList());
    }

    private IEnumerable<AppItemViewModel> Everything() => _store.Items.Concat(_store.HiddenItems).Where(i => !i.Missing);

    private void RefreshRows()
    {
        var since = DateTimeOffset.Now.AddMonths(-UnusedMonths);
        var all = Everything().Where(i => UnusedMonths == 0 || i.Item.IsUnusedSince(since)).ToList();
        var known = all.Where(i => i.Item.SizeBytes > 0).OrderByDescending(i => i.Item.SizeBytes).ToList();
        var largest = known.FirstOrDefault()?.Item.SizeBytes ?? 1;
        CollectionSync.Apply(Rows, known.Select(i => new StorageRow(i, (double)i.Item.SizeBytes!.Value / largest)).ToList());

        SummaryText = LocalizationService.Format(known.Count == 1 ? "Space_SummaryOne" : "Space_Summary", known.Count, AppItemViewModel.FormatSize(known.Sum(i => i.Item.SizeBytes!.Value)));
        var unknown = all.Count - known.Count;
        MissingText = _store.IsMeasuring ? LocalizationService.Get("Space_Measuring")
            : unknown > 0 ? LocalizationService.Format("Space_Unknown", unknown)
            : null;
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(MissingText));
        OnPropertyChanged(nameof(IsEmpty));
    }

    private static List<(string Root, long Total, long Free)> FixedDrives()
    {
        var drives = new List<(string, long, long)>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType == DriveType.Fixed && drive.IsReady)
                {
                    drives.Add((drive.Name, drive.TotalSize, drive.TotalFreeSpace));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // desligado ou com problema: fica fora da tela
            }
        }

        return drives;
    }
}
