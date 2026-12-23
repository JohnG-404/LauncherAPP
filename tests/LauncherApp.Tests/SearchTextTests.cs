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
    [InlineData("Red Dead Redemption 2", "dem", 2)]
    [InlineData("Forza Horizon 6", "microsoft", 3)] // achado pela editora
    public void Ranks_how_well_a_name_answers(string name, string query, int expected) =>
        Assert.Equal(expected, SearchText.Rank(name, query));
}
