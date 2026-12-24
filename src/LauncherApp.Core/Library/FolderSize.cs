using System.IO.Enumeration;
using LauncherApp.Core.Text;

namespace LauncherApp.Core.Library;

/// <summary>Soma o tamanho dos arquivos de uma pasta.</summary>
public static class FolderSize
{
    /// <summary>Arquivo do OneDrive que está só na nuvem (FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS): não ocupa o disco.</summary>
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x400000;

    /// <param name="exclude">Pastas que não contam, normalizadas por <see cref="PathText.Normalize"/>.</param>
    /// <returns>Null se a pasta está vazia ou não pode ser lida.</returns>
    public static long? Measure(string folder, IReadOnlySet<string> exclude)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };
        try
        {
            var total = new FileSystemEnumerable<long>(folder, (ref FileSystemEntry e) => e.Length, options)
            {
                ShouldIncludePredicate = (ref FileSystemEntry e) => !e.IsDirectory && (e.Attributes & (FileAttributes.Offline | RecallOnDataAccess)) == 0,

                // Uma ligação para outra pasta contaria de novo o que está lá, ou andaria em círculos.
                ShouldRecursePredicate = (ref FileSystemEntry e) =>
                    (e.Attributes & FileAttributes.ReparsePoint) == 0 && (exclude.Count == 0 || !exclude.Contains(PathText.Normalize(e.ToFullPath())!)),
            }.Sum();
            return total > 0 ? total : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
