namespace LauncherApp.Core.Text;

/// <summary>
/// A mensagem de erro inesperado. Fica aqui, e não nos dicionários da interface, porque precisa sair mesmo quando o erro
/// acontece antes de eles carregarem, ou fora da thread da janela.
/// </summary>
public static class CrashText
{
    /// <param name="language">Código de duas letras; fora "pt", sai em inglês.</param>
    public static string Message(string language, bool fatal, string detail, string logPath) =>
        language == "pt"
            ? "O LauncherAPP encontrou um erro" + (fatal ? " e vai fechar" : "") + ".\n\n" + detail + "\n\nDetalhes em:\n" + logPath
            : "LauncherAPP ran into an error" + (fatal ? " and will close" : "") + ".\n\n" + detail + "\n\nDetails in:\n" + logPath;
}
