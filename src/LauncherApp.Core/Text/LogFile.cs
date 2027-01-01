namespace LauncherApp.Core.Text;

/// <summary>Arquivo de registro que não cresce para sempre: ao passar do limite, o atual vira ".old" e começa outro.</summary>
public static class LogFile
{
    public const long MaxBytes = 512 * 1024;

    public static void Append(string path, string text, long maxBytes = MaxBytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var file = new FileInfo(path);
        if (file.Exists && file.Length >= maxBytes)
        {
            try
            {
                File.Move(path, path + ".old", overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // alguém está com o arquivo aberto: segue no mesmo, o que não pode é perder o registro
            }
        }

        File.AppendAllText(path, text);
    }
}
