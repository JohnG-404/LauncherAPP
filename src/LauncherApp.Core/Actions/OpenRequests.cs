namespace LauncherApp.Core.Actions;

/// <summary>
/// "Abra este item": o pedido de um atalho da área de trabalho ou da barra de tarefas. Ele abre outra cópia do app, que
/// deixa o pedido num arquivo para a que já está aberta e fecha.
/// </summary>
public sealed class OpenRequests(string dataDir)
{
    private const string Argument = "--abrir=";

    /// <summary>Um pedido que ninguém atendeu não pode abrir um jogo muito depois do clique.</summary>
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(2);

    private readonly string _folder = Path.Combine(dataDir, "abrir");

    /// <summary>O argumento de linha de comando que abre o item. Sem espaços nem aspas.</summary>
    public static string ArgumentFor(string key) => Argument + Uri.EscapeDataString(key);

    public static string? KeyFrom(IEnumerable<string> args) =>
        args.FirstOrDefault(a => a.StartsWith(Argument, StringComparison.Ordinal)) is { } arg && arg.Length > Argument.Length
            ? Uri.UnescapeDataString(arg[Argument.Length..])
            : null;

    public void Add(string key, DateTimeOffset now)
    {
        Directory.CreateDirectory(_folder);
        var file = Path.Combine(_folder, $"{now.UtcTicks:D19}-{Guid.NewGuid():N}");
        File.WriteAllText(file + ".tmp", key);
        File.Move(file + ".tmp", file + ".txt"); // só aparece completo
    }

    /// <summary>Os itens pedidos, na ordem. Cada pedido sai uma vez só.</summary>
    public IReadOnlyList<string> Take(DateTimeOffset now)
    {
        var keys = new List<string>();
        if (!Directory.Exists(_folder))
        {
            return keys;
        }

        foreach (var file in Directory.GetFiles(_folder, "*.txt").Order(StringComparer.Ordinal))
        {
            try
            {
                var key = File.ReadAllText(file);
                File.Delete(file);
                if (long.TryParse(Path.GetFileName(file).Split('-')[0], out var ticks) && now.UtcTicks - ticks < MaxAge.Ticks)
                {
                    keys.Add(key);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // outro programa está com o arquivo: fica velho e é descartado depois
            }
        }

        return keys;
    }
}
