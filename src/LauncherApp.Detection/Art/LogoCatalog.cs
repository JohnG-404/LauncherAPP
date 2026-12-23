namespace LauncherApp.Detection.Art;

/// <summary>
/// Acha a logo de um app no catálogo aberto Dashboard Icons. A lista de nomes vem embutida, então só há acesso à
/// internet para baixar uma logo que existe, e o nome do app não precisa ser enviado a uma busca.
/// </summary>
public static class LogoCatalog
{
    private const string BaseUrl = "https://cdn.jsdelivr.net/gh/homarr-labs/dashboard-icons/png/";

    /// <summary>Palavras que o instalador acrescenta ao nome do produto: "Steam Client" é o Steam.</summary>
    private static readonly HashSet<string> Extras = new(StringComparer.OrdinalIgnoreCase)
    {
        "app", "launcher", "desktop", "client", "service", "services", "stable", "setup", "installer",
    };

    private static readonly Lazy<Names> Data = new(Load);

    private sealed record Names(
        IReadOnlyDictionary<string, string> Exact,
        IReadOnlyList<(string[] Words, bool AtStart, string Slug)> Families);

    public static string Url(string slug) => BaseUrl + Uri.EscapeDataString(slug) + ".png";

    /// <summary>A logo do próprio app, pelo nome já limpo (<see cref="ArtNames.Clean"/>); null se o catálogo não tem.</summary>
    public static string? FindProduct(string name, string? publisher)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 0)
        {
            if (Exact(string.Join(' ', words), publisher) is { } slug)
            {
                return slug;
            }

            // Tira uma palavra extra do fim e tenta de novo; o que sobra precisa ser o nome inteiro de uma logo.
            if (!Extras.Contains(words[^1]))
            {
                return null;
            }

            words.RemoveAt(words.Count - 1);
        }

        return null;
    }

    /// <summary>
    /// A logo da família de um componente sem logo própria: "NVIDIA FrameView SDK" usa a da NVIDIA e
    /// "Microsoft ODBC Driver 17 for SQL Server", a do SQL Server.
    /// </summary>
    public static string? FindFamily(string name, string? publisher)
    {
        var words = name.Split([' ', '(', ')', ',', ':'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var family in Data.Value.Families)
        {
            var last = family.AtStart ? 0 : words.Length - family.Words.Length;
            for (var at = 0; at <= last; at++)
            {
                if (words.Skip(at).Take(family.Words.Length).SequenceEqual(family.Words, StringComparer.OrdinalIgnoreCase))
                {
                    return family.Slug;
                }
            }
        }

        return ArtNames.Publisher(publisher) is { } maker ? Exact(maker, null) : null;
    }

    private static string? Exact(string name, string? publisher)
    {
        var key = ArtNames.Key(name);
        if (key.Length == 0)
        {
            return null;
        }

        if (Data.Value.Exact.TryGetValue(key, out var slug))
        {
            return slug;
        }

        // "OneDrive" da Microsoft está no catálogo como "microsoft-onedrive"; "Microsoft Visual Studio Code" também existe sem o prefixo.
        if (ArtNames.Publisher(publisher) is { } maker && ArtNames.Key(maker.Split(' ')[0]) is { Length: >= 2 } prefix)
        {
            if (Data.Value.Exact.TryGetValue(prefix + key, out slug))
            {
                return slug;
            }

            if (key.Length > prefix.Length && key.StartsWith(prefix, StringComparison.Ordinal)
                && Data.Value.Exact.TryGetValue(key[prefix.Length..], out slug))
            {
                return slug;
            }
        }

        return null;
    }

    private static Names Load()
    {
        var exact = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var slug in Lines("logos.txt"))
        {
            exact.TryAdd(ArtNames.Key(slug), slug);
        }

        var families = new List<(string[], bool, string)>();
        foreach (var line in Lines("aliases.txt").Where(l => l[0] != '#'))
        {
            var cut = line.LastIndexOf('=');
            var (name, slug) = (line[..cut].Trim(), line[(cut + 1)..].Trim());
            if (name[0] is '^' or '*')
            {
                families.Add((name[1..].Split(' '), name[0] == '^', slug));
            }
            else
            {
                exact[ArtNames.Key(name)] = slug;
            }
        }

        return new Names(exact, families);
    }

    private static List<string> Lines(string resource)
    {
        using var stream = typeof(LogoCatalog).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException("Recurso ausente: " + resource);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
    }
}
