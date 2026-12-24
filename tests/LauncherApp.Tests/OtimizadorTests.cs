using System.Text;
using System.Text.Json;
using LauncherApp.Core.Actions;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.Tests;

public class OtimizadorTests
{
    private const string File = """
        { "contrato": 1, "versao": "6.20.0", "ligado": true, "quando": "2026-12-24T19:00:00-03:00", "novo": {}, "jogos": [
          { "id": "steam.730", "nome": "Counter-Strike 2" },
          { "id": "epic.Fortnite", "nome": "Fortnite" },
          { "id": "manual.8a5edab28263", "nome": "raiz" },
          { "id": "ea.1", "nome": "Pokémon™ Clone" },
          { "id": "ea.2", "nome": "Repetido" }, { "id": "rockstar.3", "nome": "repetido" },
          { "id": 7, "nome": null }, null, { "nome": "Sem id" }
        ] }
        """;

    [Fact]
    public void Knows_a_store_game_only_by_its_number()
    {
        var games = OtimizadorGames.Parse(File);

        Assert.Equal("steam.730", games.IdOf(Item(AppSource.Steam, "730", "Outro nome")));
        Assert.Equal("epic.Fortnite", games.IdOf(Item(AppSource.Epic, "fortnite", "Fortnite")));
        Assert.Null(games.IdOf(Item(AppSource.Steam, "1", "Fortnite"))); // a cópia de outra loja
    }

    [Fact]
    public void Knows_the_others_by_the_executable_or_by_a_name_that_is_not_repeated()
    {
        var games = OtimizadorGames.Parse(File.Replace("manual.8a5edab28263", OtimizadorGames.ManualId(@"C:\Jogos\Alfa\alfa.exe")));

        Assert.StartsWith("manual.", games.IdOf(Item(AppSource.Manual, "x", "Alfa") with { Entry = Entry(AppSource.Manual, "x", "Alfa") with { ExePath = @"c:/jogos/ALFA/Alfa.exe" } }));
        Assert.Equal("ea.1", games.IdOf(Item(AppSource.Registry, "x", "x") with { CustomName = "pokemon clone" }));
        Assert.Null(games.IdOf(Item(AppSource.Registry, "x", "Repetido")));
        Assert.Null(games.IdOf(Item(AppSource.Registry, "x", "Sem id")));
        Assert.Null(games.IdOf(Item(AppSource.Registry, "x", "Pokémon Clone") with { KindOverride = AppKind.App }));
        Assert.Null(games.IdOf(Item(AppSource.Steam, "730", "x") with { Missing = true }));
    }

    /// <summary>12 dígitos do SHA-256 do caminho em minúsculas: tem de dar o mesmo que o Otimizador calcula.</summary>
    [Fact]
    public void Manual_id_is_the_hash_of_the_lowercase_path() =>
        Assert.Equal("manual.0d9973f74a6f", OtimizadorGames.ManualId(@"C:\Jogos\Ação\Jogo.exe"));

    [Theory]
    [InlineData("\"ligado\": true", "\"ligado\": false")]
    [InlineData("\"contrato\": 1", "\"contrato\": 2")]
    [InlineData("\"contrato\": 1", "\"contrato\": \"1\"")]
    public void No_games_when_it_is_off_or_the_contract_is_another(string from, string to) =>
        Assert.Same(OtimizadorGames.Empty, OtimizadorGames.Parse(File.Replace(from, to)));

    [Fact]
    public void Not_json_is_an_error_and_another_shape_is_empty()
    {
        Assert.ThrowsAny<JsonException>(() => OtimizadorGames.Parse("{ \"contrato\""));
        Assert.Same(OtimizadorGames.Empty, OtimizadorGames.Parse("[]"));
    }

    [Fact]
    public void The_request_is_one_line_with_only_the_id()
    {
        var id = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

        Assert.Equal(
            """{"contrato":1,"pedido":"0f8fad5b-d9cb-469f-a165-70867728950e","id":"steam.730"}""" + "\n",
            Encoding.UTF8.GetString(OtimizadorProtocol.Request(id, "steam.730")));
        Assert.True(OtimizadorProtocol.Request(id, new string('ç', 200)).Length <= OtimizadorProtocol.MaxLine);
        Assert.Equal("Otimizador.Launcher.v1.2", OtimizadorProtocol.PipeName(2));
    }

    [Fact]
    public void Understands_the_answers()
    {
        Assert.Null(Parse("recebido", null, out var received));
        Assert.True(received);
        Assert.Equal(new OtimizadorResult(OtimizadorOutcome.Opened), Parse("aberto", null, out received));
        Assert.False(received);
        Assert.Equal(new OtimizadorResult(OtimizadorOutcome.Opened, OtimizadorCodes.SettingsIncomplete), Parse("aberto", "ajustes-incompletos", out _));
        Assert.Equal(new OtimizadorResult(OtimizadorOutcome.Refused, OtimizadorCodes.UnknownGame), Parse("recusado", "jogo-desconhecido", out _));
        Assert.Equal(new OtimizadorResult(OtimizadorOutcome.Refused, OtimizadorCodes.TookLong), Parse("erro", "demorou", out _));
        Assert.Null(Parse("outra", null, out received));
        Assert.False(received);
    }

    [Theory]
    [InlineData("")]
    [InlineData("oi")]
    [InlineData("[]")]
    [InlineData("""{"contrato":1,"pedido":"11111111-1111-1111-1111-111111111111","situacao":"aberto"}""")]
    [InlineData("""{"contrato":1,"pedido":null,"situacao":"recusado","codigo":"pedido-invalido"}""")]
    [InlineData("""{"contrato":2,"pedido":"0f8fad5b-d9cb-469f-a165-70867728950e","situacao":"aberto"}""")]
    public void Ignores_what_does_not_answer_this_request(string line)
    {
        Assert.Null(OtimizadorProtocol.Parse(Encoding.UTF8.GetBytes(line), Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e"), out var received));
        Assert.False(received);
    }

    private static OtimizadorResult? Parse(string status, string? code, out bool received)
    {
        var id = Guid.NewGuid();
        var line = JsonSerializer.Serialize(new { contrato = 1, pedido = id, situacao = status, codigo = code, mensagem = "texto", quando = "2026-12-24T19:00:00-03:00" });
        return OtimizadorProtocol.Parse(Encoding.UTF8.GetBytes(line), id, out received);
    }

    private static LibraryItem Item(AppSource source, string id, string name) => new() { Entry = Entry(source, id, name) };

    private static AppEntry Entry(AppSource source, string id, string name) => new() { Source = source, SourceId = id, Name = name, Kind = AppKind.Game };
}
