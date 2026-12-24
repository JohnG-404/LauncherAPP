using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using LauncherApp.Core.Library;

namespace LauncherApp.App.Services;

/// <summary>O FPS que o Otimizador mediu em cada jogo, se ele está instalado. O arquivo dele só é lido, nunca alterado.</summary>
public sealed class MeasuredFps
{
    private const string FileName = "partidas.json";
    private const long MaxBytes = 64 * 1024 * 1024;

    // Com outra pasta de dados (testes de tela), o Otimizador também é o de mentira.
    private static readonly string Folder = Path.Combine(
        LauncherApp.Core.AppPaths.IsCustom ? LauncherApp.Core.AppPaths.DataDir : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Otimizador");

    private readonly DispatcherTimer _saved = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private MeasuredPlays _plays = MeasuredPlays.Empty;
    private DateTime? _readAt;
    private FileSystemWatcher? _watcher;
    private bool _reading;

    private MeasuredFps() => _saved.Tick += (_, _) =>
    {
        _saved.Stop();
        _ = RefreshAsync();
    };

    public static MeasuredFps Instance { get; } = new();

    public MeasuredPlay? Latest(LibraryItem item) => _plays.Latest(item);

    /// <summary>Lê de novo se o arquivo mudou. Chamado ao abrir e quando o usuário volta para a janela.</summary>
    public async Task RefreshAsync()
    {
        Watch();
        if (_reading)
        {
            return;
        }

        _reading = true;
        try
        {
            var (before, known) = (_plays, _readAt);
            var (plays, at) = await Task.Run(() => Read(before, known));
            _readAt = at;
            if (plays == before)
            {
                return;
            }

            _plays = plays;
            foreach (var item in LibraryStore.Instance.Items.Concat(LibraryStore.Instance.HiddenItems))
            {
                item.RefreshFps();
            }
        }
        finally
        {
            _reading = false;
        }
    }

    /// <summary>O arquivo é gravado alguns segundos depois de o jogo fechar, já com esta janela na frente.</summary>
    private void Watch()
    {
        if (_watcher is not null || !Directory.Exists(Folder))
        {
            return;
        }

        try
        {
            var watcher = new FileSystemWatcher(Folder, FileName) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            watcher.Created += OnSaved;
            watcher.Changed += OnSaved;
            watcher.Renamed += OnSaved;
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // sem aviso, fica a leitura ao voltar para a janela
        }
    }

    /// <summary>Chega de outra thread.</summary>
    private void OnSaved(object sender, FileSystemEventArgs e) => Application.Current?.Dispatcher.BeginInvoke(() =>
    {
        _saved.Stop();
        _saved.Start();
    });

    private static (MeasuredPlays Plays, DateTime? At) Read(MeasuredPlays before, DateTime? known)
    {
        try
        {
            var file = new FileInfo(Path.Combine(Folder, FileName));
            if (!file.Exists || file.Length > MaxBytes)
            {
                return (MeasuredPlays.Empty, null);
            }

            var at = file.LastWriteTimeUtc;
            if (at == known)
            {
                return (before, known);
            }

            // O Otimizador troca o arquivo inteiro ao gravar: ler sem impedir isso.
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return (MeasuredPlays.Parse(reader.ReadToEnd()), at);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return (before, known); // fica o que já se sabia, e a próxima vez tenta de novo
        }
    }
}
