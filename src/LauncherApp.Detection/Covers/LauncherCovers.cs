using LauncherApp.Detection.Art;

namespace LauncherApp.Detection.Covers;

/// <summary>Arte oficial dos launchers que ficam em Jogos mas não têm capa em loja nenhuma. A lista vem embutida.</summary>
public static class LauncherCovers
{
    private static readonly Lazy<IReadOnlyDictionary<string, string>> Data = new(Load);

    public static string? Find(string name) => Data.Value.GetValueOrDefault(ArtNames.Key(name));

    private static Dictionary<string, string> Load()
    {
        using var stream = typeof(LauncherCovers).Assembly.GetManifestResourceStream("launcher-covers.txt")
            ?? throw new InvalidOperationException("Recurso ausente: launcher-covers.txt");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd()
            .Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(l => l[0] != '#')
            .Select(l => l.Split('=', 2, StringSplitOptions.TrimEntries))
            .ToDictionary(p => ArtNames.Key(p[0]), p => p[1], StringComparer.Ordinal);
    }
}
