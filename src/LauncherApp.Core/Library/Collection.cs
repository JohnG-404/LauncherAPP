namespace LauncherApp.Core.Library;

/// <summary>Uma coleção criada pelo usuário. Um item pode estar em várias.</summary>
/// <param name="AppKeys">Os itens postos à mão; vazio numa coleção automática.</param>
/// <param name="IsAutomatic">Quem entra nela é decidido por <paramref name="Rule"/>.</param>
/// <param name="Rule">Null numa coleção comum, ou numa automática com uma regra que esta versão não conhece.</param>
public sealed record Collection(long Id, string Name, IReadOnlyList<string> AppKeys, bool IsAutomatic = false, CollectionRule? Rule = null);
