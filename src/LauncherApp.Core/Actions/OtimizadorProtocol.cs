using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using LauncherApp.Core.Library;

namespace LauncherApp.Core.Actions;

/// <summary>Como terminou um pedido para o Otimizador abrir um jogo.</summary>
public enum OtimizadorOutcome
{
    /// <summary>Entregue ao Windows ou à loja; o jogo ainda pode levar um tempo para aparecer.</summary>
    Opened,

    /// <summary>O Otimizador não abriu e disse por quê, em <see cref="OtimizadorResult.Code"/>.</summary>
    Refused,

    /// <summary>Não há ninguém no canal: o Otimizador está fechado.</summary>
    NotRunning,

    /// <summary>Quem está no canal não é o Otimizador instalado. Nada foi enviado.</summary>
    Untrusted,

    /// <summary>O pedido não chegou a ser aceito.</summary>
    NoAnswer,

    /// <summary>Aceitou e não disse mais nada. O jogo ainda pode abrir: não dá para pedir de novo.</summary>
    Lost,
}

/// <param name="Code">O código do Otimizador; null quando não há.</param>
public sealed record OtimizadorResult(OtimizadorOutcome Outcome, string? Code = null);

/// <summary>Os códigos do Otimizador que o app trata de um jeito próprio. Os outros caem no texto geral.</summary>
public static class OtimizadorCodes
{
    public const string SettingsIncomplete = "ajustes-incompletos";
    public const string UnknownGame = "jogo-desconhecido";
    public const string UnsupportedContract = "contrato-nao-suportado";
    public const string Busy = "ocupado";
    public const string GameOpen = "jogo-aberto";
    public const string TooMany = "muitos-pedidos";
    public const string Repeated = "repetido";
    public const string TookLong = "demorou";
}

/// <summary>As mensagens do canal: JSON em UTF-8, uma por linha. O pedido leva só o id do jogo, nunca caminho ou argumentos.</summary>
public static class OtimizadorProtocol
{
    /// <summary>O tamanho máximo de uma linha, com o \n.</summary>
    public const int MaxLine = 1024;

    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Um canal por sessão do Windows: outra conta aberta no mesmo computador tem o seu.</summary>
    public static string PipeName(int session) => FormattableString.Invariant($"Otimizador.Launcher.v{OtimizadorGames.Contract}.{session}");

    public static byte[] Request(Guid request, string id) =>
        Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { contrato = OtimizadorGames.Contract, pedido = request.ToString(), id }, Options) + "\n");

    /// <param name="line">A linha recebida, sem o \n.</param>
    /// <param name="received">True quando é só o aviso de que o pedido chegou, e ainda vem a resposta final.</param>
    /// <returns>A resposta final; null quando é só o aviso ou quando a linha não responde a este pedido.</returns>
    public static OtimizadorResult? Parse(ReadOnlySpan<byte> line, Guid request, out bool received)
    {
        received = false;
        try
        {
            var reader = new Utf8JsonReader(line);
            using var doc = JsonDocument.ParseValue(ref reader);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("contrato", out var contract) || contract.ValueKind != JsonValueKind.Number || !contract.TryGetInt32(out var number) || number != OtimizadorGames.Contract
                || !Guid.TryParse(Text(root, "pedido"), out var answered) || answered != request)
            {
                return null;
            }

            var code = Text(root, "codigo");
            switch (Text(root, "situacao"))
            {
                case "recebido":
                    received = true;
                    return null;
                case "aberto":
                    return new OtimizadorResult(OtimizadorOutcome.Opened, code);
                case "recusado" or "erro":
                    return new OtimizadorResult(OtimizadorOutcome.Refused, code);
                default:
                    return null;
            }
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
