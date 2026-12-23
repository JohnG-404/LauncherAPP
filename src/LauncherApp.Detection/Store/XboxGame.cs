using LauncherApp.Core.Models;

namespace LauncherApp.Detection.Store;

/// <summary>
/// Separa os jogos dos aplicativos entre os pacotes da Microsoft Store. Todo jogo feito com o kit atual da Microsoft
/// (Xbox e Game Pass no PC) traz um MicrosoftGame.config. Jogos UWP antigos podem não ter: esses o usuário marca à mão.
/// </summary>
public static class XboxGame
{
    public static AppKind KindOf(string? installPath) =>
        installPath is not null && File.Exists(Path.Combine(installPath, "MicrosoftGame.config")) ? AppKind.Game : AppKind.App;
}
