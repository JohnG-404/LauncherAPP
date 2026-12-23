namespace LauncherApp.UiTests;

/// <summary>
/// Teste que abre janelas. Roda no GitHub Actions; no computador só com LAUNCHERAPP_UI_TESTS=1, para um
/// "dotnet test" comum não tomar a tela de ninguém.
/// </summary>
public sealed class UiFactAttribute : FactAttribute
{
    public UiFactAttribute()
    {
        var wanted = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true"
            || Environment.GetEnvironmentVariable("LAUNCHERAPP_UI_TESTS") == "1";
        if (!OperatingSystem.IsWindows() || !wanted)
        {
            Skip = "Teste de tela: defina LAUNCHERAPP_UI_TESTS=1 no Windows para rodar.";
        }
    }
}
