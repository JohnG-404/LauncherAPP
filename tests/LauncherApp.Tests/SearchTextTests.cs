using LauncherApp.Core.Text;

namespace LauncherApp.Tests;

public class SearchTextTests
{
    [Theory]
    [InlineData("Aplicação de Teste", "aplicacao", true)]
    [InlineData("Pokemon", "pokémon", true)]
    [InlineData("Baldur's Gate 3", "GATE", true)]
    [InlineData("Baldur's Gate 3", "gta", false)]
    [InlineData(null, "a", false)]
    public void Ignores_case_and_accents(string? text, string query, bool expected) =>
        Assert.Equal(expected, SearchText.Contains(text, query));

    [Theory]
    [InlineData("Steam", "ste", 0)]
    [InlineData("Águas", "aguas", 0)]
    [InlineData("Red Dead Redemption 2", "dead", 1)]
    [InlineData("Red Dead Redemption 2", "dem", 3)]
    [InlineData("Red Dead Redemption 2", "rdr2", 2)]
    [InlineData("Forza Horizon 6", "microsoft", 4)] // achado pela editora
    public void Ranks_how_well_a_name_answers(string name, string query, int expected) =>
        Assert.Equal(expected, SearchText.Rank(name, query));

    [Theory]
    [InlineData("Red Dead Redemption 2", "rdr2", true)]
    [InlineData("Red Dead Redemption 2", "RDR", true)] // só o começo
    [InlineData("Grand Theft Auto V", "gtav", true)]
    [InlineData("Grand Theft Auto V", "gta5", true)]
    [InlineData("Grand Theft Auto V", "gta 5", true)]
    [InlineData("Baldur's Gate 3", "bg3", true)]
    [InlineData("Counter-Strike 2", "cs2", true)]
    [InlineData("The Witcher 3: Wild Hunt", "tw3", true)]
    [InlineData("The Witcher 3: Wild Hunt", "w3", true)]
    [InlineData("Call of Duty", "cod", true)]
    [InlineData("God of War", "gw", true)] // sem a preposição
    [InlineData("Age of Empires II", "aoe2", true)]
    [InlineData("Águas de Março", "am", true)]
    [InlineData("Cyberpunk 2077", "c2077", true)]
    [InlineData("Red Dead Redemption 2", "r", false)] // uma letra não é abreviação
    [InlineData("Red Dead Redemption 2", "rd2", false)]
    [InlineData("Steam", "st", false)]
    [InlineData("Red Dead Redemption 2", "dead", false)]
    [InlineData(null, "rdr", false)]
    [InlineData("Red Dead Redemption 2", "-- ", false)]
    public void Recognizes_abbreviations(string? name, string query, bool expected) =>
        Assert.Equal(expected, SearchText.IsAbbreviation(name, query));
}
