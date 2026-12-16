namespace LauncherApp.Core.Library;

/// <summary>Uma coleção criada pelo usuário. Um item pode estar em várias.</summary>
public sealed record Collection(long Id, string Name, IReadOnlyList<string> AppKeys);
