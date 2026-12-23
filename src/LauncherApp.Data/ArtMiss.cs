namespace LauncherApp.Data;

/// <summary>Quando vale repetir uma busca de arte que terminou sem achar nada.</summary>
public static class ArtMiss
{
    /// <summary>Fonte gravada quando a busca já incluiu o SteamGridDB.</summary>
    public const string WithSteamGridDb = "steamgriddb";

    private static readonly TimeSpan RetryAfter = TimeSpan.FromDays(30);

    /// <summary>
    /// O "não achei" guardado ainda vale. Deixa de valer depois de 30 dias ou quando o usuário informou uma chave
    /// do SteamGridDB depois da busca.
    /// </summary>
    public static bool StillValid(WebArtRecord miss, bool hasSteamGridKey, DateTimeOffset now) =>
        now - miss.FetchedAt < RetryAfter && (!hasSteamGridKey || miss.Source == WithSteamGridDb);
}
