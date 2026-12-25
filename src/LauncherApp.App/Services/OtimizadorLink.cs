using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using LauncherApp.App.ViewModels;
using LauncherApp.Core;
using LauncherApp.Core.Actions;
using LauncherApp.Core.Library;
using LauncherApp.Detection.Windows;

namespace LauncherApp.App.Services;

/// <summary>
/// "Jogar com o Otimizador": ele aplica os ajustes do jogo e o abre. Só aparece com a opção ligada no Otimizador instalado e para
/// os jogos que ele conhece.
/// </summary>
public sealed class OtimizadorLink
{
    private const long MaxBytes = 4 * 1024 * 1024;
    private const int ErrorCancelled = 1223;

    /// <summary>Quanto o Otimizador pode levar para abrir, depois do sim no aviso do Windows.</summary>
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(30);

    /// <summary>O aviso de que ele está preparando fica até a resposta.</summary>
    private static readonly TimeSpan PreparingTime = TimeSpan.FromMinutes(3);

    // Com outra pasta de dados (testes de tela), o Otimizador também é o de mentira.
    private static readonly string Exe = AppPaths.IsCustom
        ? Path.Combine(AppPaths.DataDir, "Otimizador", "Otimizador.exe")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Otimizador", "Otimizador.exe");

    private static readonly string? ListFolder = AppPaths.IsCustom ? Path.GetDirectoryName(Exe) : OtimizadorClient.ProtectedFolder();

    private readonly OtimizadorClient _client = new(OtimizadorClient.SessionPipe, Exe);

    private readonly WatchedFile<OtimizadorGames> _games = new(
        ListFolder is null ? null : Path.Combine(ListFolder, "integracao.json"),
        MaxBytes,
        OtimizadorGames.Empty,
        OtimizadorGames.Parse,
        AppPaths.IsCustom ? null : OtimizadorClient.IsProtected);

    private bool _installed;
    private bool _asking;

    private OtimizadorLink() => _games.Changed += RefreshItems;

    public static OtimizadorLink Instance { get; } = new();

    /// <summary>Com ele fechado, abrir pede permissão de administrador.</summary>
    public bool IsOpen { get; private set; }

    public bool CanPlay(LibraryItem item) => _installed && _games.Value.IdOf(item) is not null;

    /// <summary>Chamado ao abrir e quando o usuário volta para a janela.</summary>
    public async Task RefreshAsync()
    {
        await _games.RefreshAsync();
        var (installed, open) = await Task.Run(() => (File.Exists(Exe), _client.IsListening()));
        if ((installed, open) != (_installed, IsOpen))
        {
            (_installed, IsOpen) = (installed, open);
            RefreshItems();
        }
    }

    public async Task PlayAsync(AppItemViewModel item)
    {
        var store = LibraryStore.Instance;
        if (_asking || _games.Value.IdOf(item.Item) is not { } id)
        {
            return;
        }

        if (PlayTracker.IsPlaying(item.Key))
        {
            store.ShowNotice(LocalizationService.Format("Otimizador_AlreadyOpen", item.Name));
            return;
        }

        _asking = true;
        store.DismissError();
        var preparing = LocalizationService.Format("Otimizador_Preparing", item.Name);
        OtimizadorResult result;
        try
        {
            store.ShowNotice(preparing, time: PreparingTime);
            var request = Guid.NewGuid();
            result = await _client.OpenAsync(request, id);
            if (result.Outcome == OtimizadorOutcome.NotRunning)
            {
                if (!Start())
                {
                    return; // o usuário recusou o aviso do Windows
                }

                result = await _client.OpenAsync(request, id, StartTimeout);
            }
        }
        catch (Win32Exception)
        {
            result = new OtimizadorResult(OtimizadorOutcome.NotRunning); // o Windows não conseguiu abri-lo
        }
        finally
        {
            store.CloseNotice(preparing);
            _asking = false;
        }

        Finish(item, result);
        await RefreshAsync(); // ele pode ter sido aberto agora, ou a lista era velha
    }

    /// <returns>False se o usuário recusou o aviso do Windows.</returns>
    private static bool Start()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Exe, "--atender-launcher") { UseShellExecute = true, Verb = "runas" });
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return false;
        }
    }

    private static void Finish(AppItemViewModel item, OtimizadorResult result)
    {
        var store = LibraryStore.Instance;
        if (result.Outcome == OtimizadorOutcome.Opened)
        {
            _ = store.MarkOpenedAsync(item.Key);
            MediaService.Instance.GameLaunched(null);
            PlayTracker.Track(item, null);
            if (result.Code == OtimizadorCodes.SettingsIncomplete)
            {
                store.ShowNotice(LocalizationService.Format("Otimizador_Incomplete", item.Name));
            }

            return;
        }

        var text = LocalizationService.Format(TextFor(result), item.Name);
        if (MayStillOpen(result))
        {
            store.ShowNotice(text, time: TimeSpan.FromSeconds(12)); // abrir por aqui poderia abrir o jogo duas vezes
        }
        else
        {
            store.ShowNotice(text, LocalizationService.Get("Otimizador_PlayNormally"), () => ActionRunner.Open(item), TimeSpan.FromSeconds(20));
        }
    }

    private static bool MayStillOpen(OtimizadorResult result) =>
        result is { Outcome: OtimizadorOutcome.Lost } or { Code: OtimizadorCodes.TookLong or OtimizadorCodes.Busy or OtimizadorCodes.Repeated or OtimizadorCodes.TooMany or OtimizadorCodes.GameOpen };

    /// <summary>O texto é do app, no idioma dele; o que o Otimizador manda é só em português.</summary>
    private static string TextFor(OtimizadorResult result) => result switch
    {
        { Outcome: OtimizadorOutcome.Lost } or { Code: OtimizadorCodes.TookLong } => "Otimizador_StillPreparing",
        { Outcome: OtimizadorOutcome.Untrusted } => "Otimizador_Untrusted",
        { Outcome: OtimizadorOutcome.NoAnswer or OtimizadorOutcome.NotRunning } => "Otimizador_NoAnswer",
        { Code: OtimizadorCodes.UnknownGame } => "Otimizador_UnknownGame",
        { Code: OtimizadorCodes.UnsupportedContract } => "Otimizador_Unsupported",
        { Code: OtimizadorCodes.Busy } => "Otimizador_Busy",
        { Code: OtimizadorCodes.GameOpen } => "Otimizador_GameOpen",
        { Code: OtimizadorCodes.TooMany or OtimizadorCodes.Repeated } => "Otimizador_TooMany",
        _ => "Otimizador_Failed",
    };

    private static void RefreshItems()
    {
        foreach (var item in LibraryStore.Instance.Items.Concat(LibraryStore.Instance.HiddenItems))
        {
            item.RefreshOtimizador();
        }
    }
}
