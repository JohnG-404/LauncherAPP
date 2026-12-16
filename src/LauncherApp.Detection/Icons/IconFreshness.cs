namespace LauncherApp.Detection.Icons;

/// <summary>Diz se o PNG do cache ficou para trás: o programa foi atualizado e pode ter outro ícone.</summary>
public static class IconFreshness
{
    /// <summary>
    /// Compara com a data de alteração e a de criação do arquivo de origem: instaladores costumam manter a
    /// data de alteração original, mas o arquivo novo ganha outra data de criação.
    /// </summary>
    public static bool IsStale(string source, string cached)
    {
        try
        {
            if (!File.Exists(source) || !File.Exists(cached))
            {
                return false;
            }

            var made = File.GetLastWriteTimeUtc(cached);
            return File.GetLastWriteTimeUtc(source) > made || File.GetCreationTimeUtc(source) > made;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
