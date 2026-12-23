using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LauncherApp.Core.Text;

/// <summary>
/// Um segredo guardado em arquivo de texto. A proteção em si (no app, a do Windows para o usuário atual) vem de fora;
/// aqui fica o formato: o prefixo diz que o valor está protegido, e um valor sem ele é de uma versão antiga.
/// </summary>
public sealed class SecretText(Func<byte[], byte[]> protect, Func<byte[], byte[]> unprotect)
{
    public const string Prefix = "dpapi:";

    public string Protect(string secret) => Prefix + Convert.ToBase64String(protect(Encoding.UTF8.GetBytes(secret)));

    /// <summary>Null quando não há segredo ou ele foi protegido por outro usuário ou computador.</summary>
    public string? Read(string? stored)
    {
        if (string.IsNullOrEmpty(stored) || !stored.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return string.IsNullOrEmpty(stored) ? null : stored;
        }

        try
        {
            return Encoding.UTF8.GetString(unprotect(Convert.FromBase64String(stored[Prefix.Length..])));
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException)
        {
            return null;
        }
    }

    /// <summary>O arquivo ainda guarda esta propriedade em texto comum, como as versões antigas faziam.</summary>
    public static bool IsPlainIn(string json, string property)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty(property, out var value)
                && value.ValueKind == JsonValueKind.String
                && value.GetString() is { Length: > 0 } text
                && !text.StartsWith(Prefix, StringComparison.Ordinal);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
