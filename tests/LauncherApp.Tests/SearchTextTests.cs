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
}
