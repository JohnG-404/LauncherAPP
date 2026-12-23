namespace LauncherApp.Core;

/// <summary>Onde o app guarda a biblioteca, as configurações e as imagens.</summary>
public static class AppPaths
{
    /// <summary>Troca a pasta de dados. É o que deixa os testes de tela rodarem sem tocar na biblioteca de verdade.</summary>
    public const string DataDirVariable = "LAUNCHERAPP_DATA_DIR";

    /// <summary>True quando a pasta foi trocada pela variável de ambiente.</summary>
    public static bool IsCustom => Custom is not null;

    /// <summary>%LocalAppData%\LauncherAPP, ou a pasta da variável de ambiente.</summary>
    public static string DataDir { get; } = Custom
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LauncherAPP");

    private static string? Custom => Environment.GetEnvironmentVariable(DataDirVariable) is { } dir && !string.IsNullOrWhiteSpace(dir) ? dir : null;
}
