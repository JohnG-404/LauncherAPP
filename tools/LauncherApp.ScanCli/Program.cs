using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using LauncherApp.Core.Library;
using LauncherApp.Detection.Windows;

// Uso: dotnet run --project tools/LauncherApp.ScanCli [-- --json relatorio.json]
Console.OutputEncoding = Encoding.UTF8;

var result = await new ScanService(DefaultSources.Create()).ScanAsync();

Console.WriteLine("Origem            Itens   Tempo    Erro");
Console.WriteLine("----------------  -----  -------  ----");
foreach (var r in result.Sources)
{
    Console.WriteLine($"{r.Source,-16}  {r.Count,5}  {r.Elapsed.TotalMilliseconds,5:0} ms  {r.Error}");
}

Console.WriteLine();
Console.WriteLine($"Depois de juntar duplicatas: {result.Entries.Count} itens");
Console.WriteLine();

foreach (var group in result.Entries.GroupBy(e => e.Source).OrderBy(g => g.Key))
{
    Console.WriteLine($"== {group.Key} ({group.Count()})");
    foreach (var e in group.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase))
    {
        Console.WriteLine($"  [{e.Kind switch { LauncherApp.Core.Models.AppKind.Game => "jogo", LauncherApp.Core.Models.AppKind.Component => "comp", _ => "app " }}] {e.Name}  ·  {e.InstallPath ?? e.LaunchUri ?? "-"}");
    }

    Console.WriteLine();
}

var jsonIndex = Array.IndexOf(args, "--json");
if (jsonIndex >= 0 && jsonIndex + 1 < args.Length)
{
    var options = new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    await File.WriteAllTextAsync(args[jsonIndex + 1], JsonSerializer.Serialize(result, options));
    Console.WriteLine($"Relatório salvo em {Path.GetFullPath(args[jsonIndex + 1])}");
}
