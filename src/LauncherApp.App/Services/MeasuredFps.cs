using System.IO;
using LauncherApp.Core.Library;

namespace LauncherApp.App.Services;

/// <summary>O FPS que o Otimizador mediu em cada jogo, se ele está instalado. O arquivo dele só é lido, nunca alterado.</summary>
public sealed class MeasuredFps
{
    private const long MaxBytes = 64 * 1024 * 1024;

    // Com outra pasta de dados (testes de tela), o Otimizador também é o de mentira.
    private static readonly string Folder = Path.Combine(
        LauncherApp.Core.AppPaths.IsCustom ? LauncherApp.Core.AppPaths.DataDir : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Otimizador");

    private readonly WatchedFile<MeasuredPlays> _file = new(Path.Combine(Folder, "partidas.json"), MaxBytes, MeasuredPlays.Empty, MeasuredPlays.Parse);

    private MeasuredFps() => _file.Changed += () =>
    {
        foreach (var item in LibraryStore.Instance.Items.Concat(LibraryStore.Instance.HiddenItems))
        {
            item.RefreshFps();
        }
    };

    public static MeasuredFps Instance { get; } = new();

    public MeasuredPlay? Latest(LibraryItem item) => _file.Value.Latest(item);

    /// <summary>Lê de novo se o arquivo mudou. Chamado ao abrir e quando o usuário volta para a janela.</summary>
    public Task RefreshAsync() => _file.RefreshAsync();
}
