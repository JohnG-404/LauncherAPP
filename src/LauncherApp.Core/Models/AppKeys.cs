namespace LauncherApp.Core.Models;

public static class AppKeys
{
    /// <summary>
    /// Id de um item adicionado à mão: o arquivo e, quando há, os argumentos. Dois atalhos para o mesmo programa
    /// (ex.: dois perfis do navegador) são itens diferentes.
    /// </summary>
    public static string ManualId(string file, string? arguments) =>
        string.IsNullOrWhiteSpace(arguments) ? file.ToLowerInvariant() : (file + " " + arguments.Trim()).ToLowerInvariant();

    public static string For(AppSource source, string sourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        return $"{source.ToString().ToLowerInvariant()}:{sourceId.Trim().ToLowerInvariant()}";
    }
}
