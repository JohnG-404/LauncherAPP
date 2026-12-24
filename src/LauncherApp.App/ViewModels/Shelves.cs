using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LauncherApp.App.Services;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.App.ViewModels;

/// <summary>
/// A estante é uma lista só de linhas (vitrine, títulos e fileiras de capas), para o WPF desenhar apenas as que estão
/// perto da parte visível. Esta é a linha da vitrine.
/// </summary>
public sealed record HeroRow(LibraryViewModel Library);

/// <summary>O título de uma estante.</summary>
public sealed class ShelfHeaderRow : ObservableObject
{
    private string _title = "";
    private int _count;

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public int Count
    {
        get => _count;
        set => SetProperty(ref _count, value);
    }
}

/// <summary>Uma fileira de capas de uma estante. Cada tipo tem o seu desenho na tela.</summary>
public abstract class CoverRow : ObservableObject
{
    public ObservableCollection<AppItemViewModel> Items { get; } = [];
}

/// <summary>Capas em pé sobre uma prateleira (tela Prateleira).</summary>
public sealed class ShelfRow : CoverRow;

/// <summary>Capas pequenas (tela Painel).</summary>
public sealed class CompactRow : CoverRow;

/// <summary>Aplicativos em linhas, com o ícone ao lado do nome (tela Painel e tema Terminal).</summary>
public sealed class AppListRow : CoverRow
{
    private int _columns = 1;

    /// <summary>Quantas colunas a fileira tem, mesmo que falte item para preencher todas.</summary>
    public int Columns
    {
        get => _columns;
        set => SetProperty(ref _columns, value);
    }
}

/// <summary>Uma coleção; o mesmo objeto enquanto ela existir.</summary>
public sealed class CollectionViewModel(long id) : ObservableObject
{
    private string _name = "";

    public long Id => id;

    public string Name
    {
        get => _name;
        private set => SetProperty(ref _name, value);
    }

    /// <summary>Quem entra é decidido pela regra: não dá para pôr nem tirar um item à mão.</summary>
    public bool IsAutomatic { get; private set; }

    /// <summary>Null numa coleção comum ou com uma regra de uma versão mais nova.</summary>
    public CollectionRule? Rule { get; private set; }

    /// <summary>O id, só numa coleção de onde dá para tirar um item.</summary>
    public long? ManualId => IsAutomatic ? null : Id;

    /// <summary>A regra escrita; null numa coleção comum.</summary>
    public string? RuleText => !IsAutomatic ? null
        : LocalizationService.Format("Rule_Caption", Rule is null ? LocalizationService.Get("Rule_Unknown") : RuleTexts.Describe(Rule));

    /// <summary>É o que o leitor de tela lê na lista.</summary>
    public override string ToString() => Name;

    public string EmptyText => LocalizationService.Get(IsAutomatic ? "Empty_AutoCollection" : "Empty_Collection");

    public string RenameLabel => LocalizationService.Get(IsAutomatic ? "Action_EditRule" : "Action_Rename");

    public ObservableCollection<AppItemViewModel> Items { get; } = [];

    public bool CanMoveUp { get; private set; }

    public bool CanMoveDown { get; private set; }

    public string MoveUpLabel => LocalizationService.Format("Collection_MoveUp", Name);

    public string MoveDownLabel => LocalizationService.Format("Collection_MoveDown", Name);

    /// <summary>Onde ela está na lista: a primeira não sobe e a última não desce.</summary>
    public void SetPlace(int index, int count)
    {
        (CanMoveUp, CanMoveDown) = (index > 0, index < count - 1);
        OnPropertyChanged(nameof(CanMoveUp));
        OnPropertyChanged(nameof(CanMoveDown));
    }

    public void Update(Collection collection, IReadOnlyList<AppItemViewModel> items)
    {
        Name = collection.Name;
        OnPropertyChanged(nameof(MoveUpLabel));
        OnPropertyChanged(nameof(MoveDownLabel));
        if ((IsAutomatic, Rule) != (collection.IsAutomatic, collection.Rule))
        {
            (IsAutomatic, Rule) = (collection.IsAutomatic, collection.Rule);
            OnPropertyChanged(string.Empty);
        }

        CollectionSync.Apply(Items, items);
    }

    /// <summary>Textos que dependem do idioma.</summary>
    public void RefreshTexts() => OnPropertyChanged(string.Empty);
}

/// <summary>Uma linha da tela de primeira execução: origem, estado e quantos itens achou.</summary>
public sealed class SourceProgressViewModel(AppSource source) : ObservableObject
{
    private SourceScanState? _state;
    private int _count;

    public AppSource Source => source;

    public string Label => LocalizationService.Get("Source_" + source);

    public System.Windows.Media.Brush Dot => SourceBrushes.For(source);

    public string StateText => _state switch
    {
        SourceScanState.Running => LocalizationService.Get("FirstRun_Scanning"),
        SourceScanState.Done => LocalizationService.Format("Status_Items", _count),
        SourceScanState.Skipped => LocalizationService.Get("FirstRun_NotInstalled"),
        SourceScanState.Failed => LocalizationService.Get("FirstRun_Failed"),
        _ => LocalizationService.Get("FirstRun_Waiting"),
    };

    public bool IsRunning => _state == SourceScanState.Running;

    public bool IsFinished => _state is SourceScanState.Done or SourceScanState.Skipped or SourceScanState.Failed;

    public void Update(SourceScanProgress progress)
    {
        _state = progress.State;
        _count = progress.Count;
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsFinished));
    }
}
