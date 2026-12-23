using System.Text.RegularExpressions;

namespace LauncherApp.Data;

/// <summary>Arquivos que o app criou e não usa mais, e quanto eles ocupam.</summary>
public sealed record UnusedFiles(IReadOnlyList<string> Files, long Bytes)
{
    public UnusedFiles With(UnusedFiles other) => new([.. Files, .. other.Files], Bytes + other.Bytes);
}

/// <summary>
/// A limpeza que o usuário pede em Configurações. Só considera imagens baixadas ou geradas pelo próprio app e
/// instaladores de atualizações antigas; nunca pastas, nem nada dos jogos e programas.
/// </summary>
public static partial class StorageCleanup
{
    /// <summary>As pastas de imagens do app. A de mídia (fundo e vitrine) já se limpa a cada troca.</summary>
    private static readonly string[] ImageFolders = ["icons", "covers", "webart"];

    /// <summary>Um arquivo recente pode ter acabado de baixar e ainda não estar na biblioteca.</summary>
    private static readonly TimeSpan MinimumAge = TimeSpan.FromHours(1);

    /// <param name="used">As imagens em uso (<see cref="LibraryRepository.GetImagePaths"/>).</param>
    public static UnusedFiles FindUnused(string dataDir, IEnumerable<string> used, DateTimeOffset now)
    {
        var keep = Paths(used);
        return Collect(
            ImageFolders.Select(f => Path.Combine(dataDir, f)).Where(Directory.Exists).SelectMany(Directory.EnumerateFiles)
                .Where(f => !keep.Contains(Path.GetFullPath(f))),
            now);
    }

    /// <summary>Instaladores que a atualização automática baixou para a pasta temporária e já rodaram.</summary>
    public static UnusedFiles FindOldInstallers(string tempDir, DateTimeOffset now) =>
        Collect(Directory.EnumerateFiles(tempDir, "LauncherAPP-*-setup.exe").Where(f => Installer().IsMatch(Path.GetFileName(f))), now);

    /// <summary>Apaga os arquivos, conferindo antes se algum passou a ser usado. Um arquivo preso por outro programa fica.</summary>
    /// <returns>Quantos bytes foram liberados.</returns>
    public static long Delete(LibraryRepository repository, UnusedFiles unused)
    {
        var keep = Paths(repository.GetImagePaths());
        var deleted = new List<string>();
        long freed = 0;
        foreach (var file in unused.Files.Where(f => !keep.Contains(Path.GetFullPath(f))))
        {
            try
            {
                var size = new FileInfo(file).Length;
                File.Delete(file);
                freed += size;
                deleted.Add(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // em uso: fica para a próxima limpeza
            }
        }

        repository.ForgetWebArt(deleted);
        return freed;
    }

    private static HashSet<string> Paths(IEnumerable<string> paths) => paths.Select(Path.GetFullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static UnusedFiles Collect(IEnumerable<string> files, DateTimeOffset now)
    {
        var old = files.Select(f => new FileInfo(f)).Where(f => now.UtcDateTime - f.LastWriteTimeUtc >= MinimumAge).ToList();
        return new UnusedFiles(old.Select(f => f.FullName).ToList(), old.Sum(f => f.Length));
    }

    [GeneratedRegex(@"^LauncherAPP-\d+(\.\d+){1,3}-setup\.exe$", RegexOptions.IgnoreCase)]
    private static partial Regex Installer();
}
