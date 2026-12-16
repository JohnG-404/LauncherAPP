namespace LauncherApp.Detection.Registry;

/// <summary>
/// Uma subchave do registro já lida para a memória. Separar a leitura (só Windows)
/// das regras (este projeto) deixa as regras testáveis em qualquer sistema.
/// </summary>
public sealed record RegistryRecord(string KeyName, IReadOnlyDictionary<string, object?> Values)
{
    public string? String(string name) =>
        Values.TryGetValue(name, out var v) && v is not null ? (v.ToString() is { Length: > 0 } s ? s.Trim() : null) : null;

    public long? Number(string name) => Values.TryGetValue(name, out var v) ? v switch
    {
        int i => i,
        long l => l,
        string s when long.TryParse(s, out var n) => n,
        _ => null,
    } : null;

    /// <summary>Monta um registro à mão (testes, ferramentas). Se um nome se repetir, vale o último.</summary>
    public static RegistryRecord Of(string keyName, params (string Name, object? Value)[] values)
    {
        var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in values)
        {
            dict[name] = value;
        }

        return new RegistryRecord(keyName, dict);
    }
}
