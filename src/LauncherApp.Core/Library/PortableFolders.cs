using LauncherApp.Core.Models;
using LauncherApp.Core.Text;

namespace LauncherApp.Core.Library;

/// <summary>Regras das pastas extras, escolhidas pelo usuário para achar jogos portáteis.</summary>
public static class PortableFolders
{
    /// <summary>Um disco inteiro ou o próprio Windows encheriam a biblioteca de coisas que não são jogos.</summary>
    public static bool CanUse(string folder, string windowsDir) =>
        PathText.Normalize(folder) is { } path && PathText.Depth(path) >= 2
        && !(PathText.Normalize(windowsDir) is { } windows && PathText.IsSameOrInside(path, windows));

    /// <summary>
    /// Itens de uma pasta que o usuário tirou da lista não são protegidos, nem com o disco desconectado: ele pediu para
    /// saírem.
    /// </summary>
    public static Func<AppSource, string?, bool> KeepOnlyChosen(Func<AppSource, string?, bool> keep, IReadOnlyCollection<string> folders) =>
        (source, path) => (source != AppSource.Folder || IsInside(path, folders)) && keep(source, path);

    public static bool IsInside(string? path, IEnumerable<string> folders) =>
        PathText.Normalize(path) is { } p && folders.Select(PathText.Normalize).OfType<string>().Any(f => PathText.IsSameOrInside(p, f));
}
