using System.Text.Json;
using LauncherApp.Core.Models;

namespace LauncherApp.Core.Library;

/// <summary>O desempenho de uma partida medida pelo Otimizador.</summary>
/// <param name="OnePercentLow">O FPS das travadinhas (o 1% mais lento); null se não foi medido.</param>
public sealed record MeasuredPlay(DateTimeOffset StartedAt, double AverageFps, double? OnePercentLow);

/// <summary>
/// A última partida medida de cada jogo, do partidas.json do Otimizador. O arquivo é de outro programa e não tem versão de
/// formato: o que não for entendido fica de fora, sem derrubar o resto.
/// </summary>
public sealed class MeasuredPlays
{
    private readonly Dictionary<string, MeasuredPlay> _byId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, MeasuredPlay> _byName = new(StringComparer.Ordinal);

    public static MeasuredPlays Empty { get; } = new();

    /// <exception cref="JsonException">O arquivo não é JSON.</exception>
    public static MeasuredPlays Parse(string json)
    {
        var plays = new MeasuredPlays();
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return plays;
        }

        foreach (var item in doc.RootElement.EnumerateArray().Where(i => i.ValueKind == JsonValueKind.Object))
        {
            if (Number(item, "fpsMedio") is not { } fps
                || !item.TryGetProperty("inicio", out var start) || start.ValueKind != JsonValueKind.String || !start.TryGetDateTimeOffset(out var startedAt))
            {
                continue;
            }

            var play = new MeasuredPlay(startedAt, fps, Number(item, "umPorCentoBaixo"));
            Keep(plays._byId, Text(item, "jogoId"), play);
            Keep(plays._byName, OtimizadorIds.SameName(Text(item, "jogoNome")), play);
        }

        return plays;
    }

    /// <summary>A partida mais nova deste jogo: pelo número dele na loja ou, sem isso, pelo nome igual.</summary>
    public MeasuredPlay? Latest(LibraryItem item)
    {
        if (item.Kind != AppKind.Game)
        {
            return null;
        }

        return (OtimizadorIds.OfStore(item.Entry) is { } id && _byId.TryGetValue(id, out var play))
            || _byName.TryGetValue(OtimizadorIds.SameName(item.Entry.Name), out play)
            || _byName.TryGetValue(OtimizadorIds.SameName(item.DisplayName), out play)
            ? play
            : null;
    }

    private static void Keep(Dictionary<string, MeasuredPlay> plays, string key, MeasuredPlay play)
    {
        if (key.Length > 0 && !(plays.TryGetValue(key, out var kept) && kept.StartedAt >= play.StartedAt))
        {
            plays[key] = play;
        }
    }

    private static string Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : "";

    private static double? Number(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && number > 0 ? number : null;
}
