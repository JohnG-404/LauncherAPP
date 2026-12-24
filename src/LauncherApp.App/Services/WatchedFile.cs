using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;

namespace LauncherApp.App.Services;

/// <summary>Um arquivo JSON de outro programa, lido de novo quando ele muda e nunca alterado.</summary>
/// <param name="path">Onde ele fica; null se não dá para saber.</param>
/// <param name="empty">O que vale quando ele não existe ou não é aceito.</param>
/// <param name="accept">Se dá para confiar no arquivo; null aceita qualquer um.</param>
public sealed class WatchedFile<T>(string? path, long maxBytes, T empty, Func<string, T> parse, Func<FileInfo, bool>? accept = null)
    where T : class
{
    private readonly DispatcherTimer _saved = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private DateTime? _readAt;
    private FileSystemWatcher? _watcher;
    private bool _reading;
    private T? _value;

    /// <summary>O conteúdo mudou.</summary>
    public event Action? Changed;

    public T Value => _value ?? empty;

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
            var (before, known) = (Value, _readAt);
            var (value, at) = await Task.Run(() => Read(before, known));
            _readAt = at;
            if (value != before)
            {
                _value = value;
                Changed?.Invoke();
            }
        }
        finally
        {
            _reading = false;
        }
    }

    /// <summary>O outro programa pode gravar com esta janela já na frente.</summary>
    private void Watch()
    {
        if (_watcher is not null || Path.GetDirectoryName(path) is not { } folder || !Directory.Exists(folder))
        {
            return;
        }

        try
        {
            var watcher = new FileSystemWatcher(folder, Path.GetFileName(path)!) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            watcher.Created += OnSaved;
            watcher.Changed += OnSaved;
            watcher.Deleted += OnSaved;
            watcher.Renamed += OnSaved;
            watcher.EnableRaisingEvents = true;
            _watcher = watcher;
            _saved.Tick += (_, _) =>
            {
                _saved.Stop();
                _ = RefreshAsync();
            };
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

    private (T Value, DateTime? At) Read(T before, DateTime? known)
    {
        try
        {
            if (path is null || new FileInfo(path) is not { Exists: true } file || file.Length > maxBytes || accept?.Invoke(file) == false)
            {
                return (empty, null);
            }

            var at = file.LastWriteTimeUtc;
            if (at == known)
            {
                return (before, known);
            }

            // O outro programa troca o arquivo inteiro ao gravar: ler sem impedir isso.
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return (parse(reader.ReadToEnd()), at);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return (before, known); // fica o que já se sabia, e a próxima vez tenta de novo
        }
    }
}
