using System.Buffers.Binary;
using System.Text.RegularExpressions;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Core.Text;

namespace LauncherApp.Detection.Usage;

/// <summary>Um programa aberto pelo Explorer ou pelo Menu Iniciar.</summary>
/// <param name="Program">O caminho do executável ou, num app da Microsoft Store, o id dele.</param>
public sealed record ProgramUse(string Program, DateTimeOffset At);

/// <summary>
/// Lê o UserAssist, a chave do registro em que o Windows anota quando cada programa foi aberto pela última vez. O formato não
/// é documentado pela Microsoft, mas é o mesmo desde o Windows 7; o que não tiver esse formato é ignorado.
/// </summary>
public static partial class UserAssist
{
    private const int LastRunOffset = 60;

    /// <param name="valueName">Nome do valor, embaralhado em ROT13.</param>
    /// <param name="knownFolder">O caminho de uma pasta do Windows pelo identificador dela.</param>
    public static ProgramUse? Read(string valueName, byte[]? data, Func<Guid, string?> knownFolder)
    {
        if (data is null || data.Length < LastRunOffset + 8)
        {
            return null;
        }

        var ticks = BinaryPrimitives.ReadInt64LittleEndian(data.AsSpan(LastRunOffset));
        if (ticks <= 0 || ticks > DateTime.MaxValue.ToFileTimeUtc())
        {
            return null; // nunca aberto: só apareceu no menu
        }

        var name = Rot13(valueName);
        if (name.StartsWith('{') && name.IndexOf('}') is var end and > 0 && Guid.TryParse(name.AsSpan(0, end + 1), out var id))
        {
            if (knownFolder(id) is not { } folder)
            {
                return null;
            }

            name = folder.TrimEnd('\\') + name[(end + 1)..];
        }

        return new ProgramUse(name, DateTimeOffset.FromFileTime(ticks).ToUniversalTime());
    }

    /// <summary>
    /// O último uso de cada item: pelo id na Microsoft Store, pelo executável ou por outro programa da pasta dele. Entre pastas
    /// uma dentro da outra vale a de dentro (um jogo na pasta da Steam não é uso da Steam).
    /// </summary>
    public static IReadOnlyDictionary<string, DateTimeOffset> Match(IReadOnlyList<LibraryItem> items, IEnumerable<ProgramUse> uses)
    {
        var entries = items.Select(i => i.Entry).ToList();
        var byApp = entries.Where(e => e.Source == AppSource.MicrosoftStore).ToLookup(e => e.SourceId, e => e.Key, StringComparer.OrdinalIgnoreCase);
        var byExe = entries.Where(e => PathText.Normalize(e.ExePath) is not null).ToLookup(e => PathText.Normalize(e.ExePath)!, e => e.Key, StringComparer.Ordinal);

        // Uma pasta de vários itens (a do Office) não diz qual deles foi aberto.
        var folders = entries.Select(e => (Path: PathText.Normalize(e.InstallPath), e.Key))
            .Where(f => f.Path is not null && PathText.Depth(f.Path) >= 2)
            .GroupBy(f => f.Path!, StringComparer.Ordinal)
            .Where(g => g.Count() == 1)
            .OrderByDescending(g => g.Key.Length)
            .Select(g => (Path: g.Key, g.First().Key))
            .ToList();

        var result = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        foreach (var use in uses)
        {
            foreach (var key in KeysOf(use.Program))
            {
                if (!result.TryGetValue(key, out var known) || known < use.At)
                {
                    result[key] = use.At;
                }
            }
        }

        return result;

        IEnumerable<string> KeysOf(string program)
        {
            if (byApp.Contains(program))
            {
                return byApp[program];
            }

            if (PathText.Normalize(program) is not { } path || !path.EndsWith(".exe", StringComparison.Ordinal))
            {
                return [];
            }

            if (byExe.Contains(path))
            {
                return byExe[path];
            }

            return MaintenanceName().IsMatch(PathText.FileName(path)) ? [] : folders.Where(f => PathText.IsSameOrInside(path, f.Path)).Take(1).Select(f => f.Key);
        }
    }

    private static string Rot13(string text) => string.Create(text.Length, text, (span, source) =>
    {
        for (var i = 0; i < span.Length; i++)
        {
            var c = source[i];
            span[i] = c switch
            {
                >= 'a' and <= 'z' => (char)('a' + ((c - 'a' + 13) % 26)),
                >= 'A' and <= 'Z' => (char)('A' + ((c - 'A' + 13) % 26)),
                _ => c,
            };
        }
    });

    /// <summary>Instalar, atualizar ou desinstalar não é usar.</summary>
    [GeneratedRegex("unins|setup|install|update|crash", RegexOptions.IgnoreCase)]
    private static partial Regex MaintenanceName();
}
