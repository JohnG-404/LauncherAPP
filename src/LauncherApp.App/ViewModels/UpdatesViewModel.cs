using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using LauncherApp.App.Services;
using LauncherApp.Core.Library;
using LauncherApp.Core.Updates;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.ViewModels;

public enum UpdateState
{
    Available,
    Waiting,
    Updating,
    Done,
    Failed,
}

/// <summary>Um programa com versão nova.</summary>
/// <param name="app">O item da biblioteca, para mostrar o ícone; null quando não foi possível achar pelo nome.</param>
public sealed class UpdateRow(ProgramUpdate update, AppItemViewModel? app) : ObservableObject
{
    private UpdateState _state;
    private string? _error;

    public ProgramUpdate Update => update;

    public AppItemViewModel? App => app;

    public string Name => app?.Name ?? update.Name;

    /// <summary>No lugar do ícone, para um programa que não está na biblioteca.</summary>
    public string Initials => AppItemViewModel.MakeInitials(Name);

    public Brush InitialsBrush { get; } = new SolidColorBrush(AppItemViewModel.NameColor(update.Name));

    public string VersionsText => LocalizationService.Format("Updates_Versions", update.Version, update.Available);

    public UpdateState State
    {
        get => _state;
        private set
        {
            _state = value;
            OnPropertyChanged(string.Empty);
        }
    }

    public string? StateText => State switch
    {
        UpdateState.Waiting => LocalizationService.Get("Updates_Waiting"),
        UpdateState.Updating => LocalizationService.Get("Updates_Updating"),
        UpdateState.Done => LocalizationService.Get("Updates_Done"),
        UpdateState.Failed => LocalizationService.Format("Updates_Failed", _error ?? ""),
        _ => update.NeedsChoice ? LocalizationService.Get("Updates_NeedsChoice") : null,
    };

    public bool CanUpdate => State is UpdateState.Available or UpdateState.Failed;

    public bool IsUpdating => State == UpdateState.Updating;

    public string UpdateName => LocalizationService.Format("Updates_UpdateNamed", Name);

    public void Set(UpdateState state, string? error = null)
    {
        _error = error;
        State = state;
    }

    /// <summary>É o que o leitor de tela lê na lista.</summary>
    public override string ToString() => Name;

    /// <summary>Textos que dependem do idioma.</summary>
    public void RefreshTexts() => OnPropertyChanged(string.Empty);
}

/// <summary>
/// A tela de atualizações pelo WinGet. A procura usa a internet, então só acontece quando o usuário abre a tela ou pede; a
/// instalação, só quando ele manda.
/// </summary>
public sealed class UpdatesViewModel : ObservableObject
{
    private static readonly TimeSpan CheckTimeout = TimeSpan.FromMinutes(2);

    /// <summary>Voltar à tela logo depois mostra a mesma lista, sem procurar de novo.</summary>
    private static readonly TimeSpan CheckAge = TimeSpan.FromMinutes(30);

    /// <summary>O próprio LauncherAPP tem o seu atualizador, e o instalador não pode trocar o app no meio da fila.</summary>
    private const string OwnId = "JohnG-404.LauncherAPP";

    private readonly LibraryStore _store = LibraryStore.Instance;
    private readonly Queue<UpdateRow> _queue = new();
    private DateTimeOffset? _checkedAt;
    private bool _isChecking;
    private bool _isUpdating;
    private Func<string>? _message;

    public ObservableCollection<UpdateRow> Rows { get; } = [];

    public bool IsChecking
    {
        get => _isChecking;
        private set
        {
            _isChecking = value;
            OnStateChanged();
        }
    }

    public bool IsUpdating
    {
        get => _isUpdating;
        private set
        {
            _isUpdating = value;
            OnStateChanged();
        }
    }

    public bool CanCheck => !IsChecking && !IsUpdating;

    /// <summary>Os que entram no "Atualizar tudo".</summary>
    public IReadOnlyList<UpdateRow> Pending => [.. Rows.Where(r => r.CanUpdate && !r.Update.NeedsChoice)];

    public bool CanUpdateAll => !IsChecking && Pending.Count > 0;

    public bool CanStop => _queue.Count > 0;

    /// <summary>O que a lista tem ou por que está vazia.</summary>
    public string SummaryText =>
        IsChecking ? LocalizationService.Get("Updates_Checking")
        : _message is not null ? _message()
        : _checkedAt is null ? ""
        : Rows.Count == 0 ? LocalizationService.Get("Updates_None")
        : LocalizationService.Format("Updates_Count", Rows.Count(r => r.State != UpdateState.Done));

    /// <summary>A tela apareceu: procura se ainda não procurou há pouco.</summary>
    public Task ShowAsync()
    {
        foreach (var row in Rows)
        {
            row.RefreshTexts();
        }

        OnStateChanged();
        return DateTimeOffset.Now - _checkedAt < CheckAge ? Task.CompletedTask : CheckAsync();
    }

    public async Task CheckAsync()
    {
        if (!CanCheck)
        {
            return;
        }

        _message = null;
        IsChecking = true;
        try
        {
            if (Find() is not { } winGet)
            {
                Fail(() => LocalizationService.Get("Updates_NoWinGet"));
                return;
            }

            using var timeout = new CancellationTokenSource(CheckTimeout);
            var result = await winGet.RunAsync(WinGetUpdates.ListArguments, timeout.Token);
            var found = WinGetUpdates.Parse(result.Output).Where(u => !u.Id.Equals(OwnId, StringComparison.OrdinalIgnoreCase)).ToList();
            if (found.Count == 0 && !result.Succeeded && !result.IsEmpty)
            {
                Fail(() => LocalizationService.Format("Updates_CheckFailed", Reason(result)));
                return;
            }

            CollectionSync.Apply(Rows, [.. found.Select(u => new UpdateRow(u, FindApp(u.Name)))]);
            _checkedAt = DateTimeOffset.Now;
        }
        catch (OperationCanceledException)
        {
            Fail(() => LocalizationService.Format("Updates_CheckFailed", LocalizationService.Get("Updates_TimedOut")));
        }
        catch (Exception ex) when (ex is Win32Exception or IOException)
        {
            Fail(() => LocalizationService.Format("Updates_CheckFailed", ex.Message));
        }
        finally
        {
            IsChecking = false;
        }

        void Fail(Func<string> message)
        {
            Rows.Clear();
            _message = message;
            _checkedAt = null; // da próxima vez que a tela abrir, tenta de novo
        }
    }

    /// <summary>Põe na fila e instala um de cada vez: o Windows não deixa dois instaladores rodarem juntos.</summary>
    public async Task UpdateAsync(IReadOnlyList<UpdateRow> rows)
    {
        foreach (var row in rows.Where(r => r.CanUpdate))
        {
            row.Set(UpdateState.Waiting);
            _queue.Enqueue(row);
        }

        OnStateChanged();
        if (IsUpdating || _queue.Count == 0)
        {
            return;
        }

        IsUpdating = true;
        var updated = false;
        try
        {
            while (_queue.TryDequeue(out var row))
            {
                updated |= await UpdateOneAsync(row);
                OnStateChanged();
            }
        }
        finally
        {
            IsUpdating = false;
        }

        if (updated)
        {
            await _store.RescanAsync(); // as versões e os atalhos podem ter mudado
        }
    }

    /// <summary>Tira da fila os que ainda não começaram. O que está instalando termina: parar no meio poderia estragá-lo.</summary>
    public void Stop()
    {
        while (_queue.TryDequeue(out var row))
        {
            row.Set(UpdateState.Available);
        }

        OnStateChanged();
    }

    private static async Task<bool> UpdateOneAsync(UpdateRow row)
    {
        row.Set(UpdateState.Updating);
        try
        {
            if (Find() is not { } winGet)
            {
                row.Set(UpdateState.Failed, LocalizationService.Get("Updates_NoWinGet"));
                return false;
            }

            var result = await winGet.RunAsync(WinGetUpdates.UpgradeArguments(row.Update));
            row.Set(result.Succeeded ? UpdateState.Done : UpdateState.Failed, Reason(result));
            return result.Succeeded;
        }
        catch (Exception ex) when (ex is Win32Exception or IOException or ArgumentException)
        {
            row.Set(UpdateState.Failed, ex.Message);
            return false;
        }
    }

    /// <summary>O que o WinGet disse, já no idioma do Windows; sem nada escrito, o código.</summary>
    private static string Reason(WinGetResult result) => WinGetUpdates.LastMessage(result.Output) ?? $"0x{result.ExitCode:X8}";

    /// <summary>Com outra pasta de dados (testes de tela), só o WinGet de mentira que estiver nela: nada de internet.</summary>
    private static WinGet? Find()
    {
        if (!Core.AppPaths.IsCustom)
        {
            return WinGet.Find();
        }

        var fake = Path.Combine(Core.AppPaths.DataDir, "winget.cmd");
        return File.Exists(fake) ? new WinGet(fake) : null;
    }

    /// <summary>O WinGet usa o nome do desinstalador, que pode ter a versão ou "(x64)" no fim.</summary>
    private AppItemViewModel? FindApp(string name) => _store.Items.Concat(_store.HiddenItems)
        .Where(i => IsNameOf(name, i.Item.Entry.Name))
        .MaxBy(i => i.Item.Entry.Name.Length);

    private static bool IsNameOf(string full, string name) =>
        full.StartsWith(name, StringComparison.CurrentCultureIgnoreCase)
        && (full.Length == name.Length || full[name.Length] == ' ' && full[name.Length..].TrimStart() is [var next, ..] && (char.IsDigit(next) || next == '('));

    private void OnStateChanged()
    {
        foreach (var name in new[] { nameof(IsChecking), nameof(IsUpdating), nameof(CanCheck), nameof(CanUpdateAll), nameof(CanStop), nameof(SummaryText) })
        {
            OnPropertyChanged(name);
        }
    }
}
