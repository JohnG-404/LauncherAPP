using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LauncherApp.Core.Models;

namespace LauncherApp.Core.Library;

/// <summary>
/// Os jogos que o Otimizador aceita abrir a pedido, do integracao.json dele. É um retrato que pode estar velho: serve só para
/// mostrar o botão, e quem decide é a resposta ao pedido.
/// </summary>
public sealed class OtimizadorGames
{
    /// <summary>A única versão do formato que o app entende, no arquivo e no canal.</summary>
    public const int Contract = 1;

    private const int MaxIdLength = 200;

    private readonly Dictionary<string, string> _ids = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Id pelo nome; null quando dois jogos têm o mesmo nome e não dá para saber qual é.</summary>
    private readonly Dictionary<string, string?> _byName = new(StringComparer.Ordinal);

    public static OtimizadorGames Empty { get; } = new();

    /// <summary>Vazio quando a opção está desligada ou o formato é outro.</summary>
    /// <exception cref="JsonException">O arquivo não é JSON.</exception>
    public static OtimizadorGames Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object
            || !root.TryGetProperty("contrato", out var contract) || contract.ValueKind != JsonValueKind.Number || !contract.TryGetInt32(out var number) || number != Contract
            || !root.TryGetProperty("ligado", out var on) || on.ValueKind != JsonValueKind.True
            || !root.TryGetProperty("jogos", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return Empty;
        }

        var games = new OtimizadorGames();
        foreach (var item in list.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object))
        {
            var id = Text(item, "id");
            if (id.Length is 0 or > MaxIdLength || !games._ids.TryAdd(id, id))
            {
                continue;
            }

            var name = OtimizadorIds.SameName(Text(item, "nome"));
            if (name.Length > 0 && !games._byName.TryAdd(name, id))
            {
                games._byName[name] = null;
            }
        }

        return games;
    }

    /// <summary>
    /// O id deste jogo no Otimizador; null se ele não o conhece. Um jogo de loja só vale pelo número: com o mesmo jogo em duas
    /// lojas, o nome abriria a outra cópia.
    /// </summary>
    public string? IdOf(LibraryItem item)
    {
        if (item.Kind != AppKind.Game || item.Missing)
        {
            return null;
        }

        if (OtimizadorIds.OfStore(item.Entry) is { } store)
        {
            return _ids.GetValueOrDefault(store);
        }

        return (item.Entry.ExePath is { Length: > 0 } exe ? _ids.GetValueOrDefault(ManualId(exe)) : null)
            ?? _byName.GetValueOrDefault(OtimizadorIds.SameName(item.Entry.Name))
            ?? _byName.GetValueOrDefault(OtimizadorIds.SameName(item.DisplayName));
    }

    /// <summary>O id que o Otimizador dá a um jogo adicionado à mão: vem do caminho do executável.</summary>
    public static string ManualId(string exePath) =>
        "manual." + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(exePath.Replace('/', '\\').ToLowerInvariant())))[..12];

    private static string Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";
}
