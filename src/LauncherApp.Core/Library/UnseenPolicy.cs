using LauncherApp.Core.Models;

namespace LauncherApp.Core.Library;

/// <summary>
/// Quais itens que não apareceram num escaneamento devem ficar como estão, em vez de serem marcados como
/// ausentes e depois removidos: os de uma origem que falhou e os instalados num disco que não está conectado.
/// </summary>
public static class UnseenPolicy
{
    /// <param name="reports">O relatório de cada origem do escaneamento.</param>
    /// <param name="rootExists">Se a raiz de um disco (ex.: <c>D:\</c>) ou de uma pasta de rede existe agora.</param>
    public static Func<AppSource, string?, bool> Create(IEnumerable<SourceScanReport> reports, Func<string, bool> rootExists)
    {
        var failed = reports.Where(r => r.Error is not null).Select(r => r.Source).ToHashSet();
        var roots = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        return (source, installPath) =>
        {
            if (failed.Contains(source))
            {
                return true;
            }

            if (RootOf(installPath) is not { } root)
            {
                return false;
            }

            if (!roots.TryGetValue(root, out var exists))
            {
                exists = rootExists(root);
                roots[root] = exists;
            }

            return !exists;
        };
    }

    /// <summary>"D:\Jogos\X" → "D:\"; "\\servidor\pasta\X" → "\\servidor\pasta\"; o resto → null.</summary>
    public static string? RootOf(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        path = path.Trim().Replace('/', '\\');
        if (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':')
        {
            return char.ToUpperInvariant(path[0]) + ":\\";
        }

        if (path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith(@"\\?\", StringComparison.Ordinal))
        {
            var parts = path[2..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 ? $@"\\{parts[0]}\{parts[1]}\" : null;
        }

        return null;
    }
}
