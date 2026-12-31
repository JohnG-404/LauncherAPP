using LauncherApp.Core.Updates;

namespace LauncherApp.Tests;

public class ReleaseNotesTests
{
    private const string Body = "# LauncherAPP 1.12.1\r\n\r\nResumo da versão.\r\n\r\n## Para instalar\r\n\r\nBaixe `x-setup.exe`.\r\n\r\n"
        + "## Novidades\r\n\r\n- **FPS medido:** com o Otimizador,\r\n  o app mostra o FPS.\r\n- Veja a [privacidade](https://exemplo.com/p).\r\n";

    [Fact]
    public void Keeps_the_news_as_plain_text_and_drops_the_install_steps()
    {
        Assert.Equal(
            "Resumo da versão.\n\nNovidades\n• FPS medido: com o Otimizador, o app mostra o FPS.\n• Veja a privacidade.",
            ReleaseNotes.ForDisplay(Body));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("# LauncherAPP 1.0.0\n\n## Para instalar\n\nBaixe e execute.")]
    public void Nothing_to_show(string? body) => Assert.Null(ReleaseNotes.ForDisplay(body));

    [Fact]
    public void A_huge_text_is_cut()
    {
        var text = ReleaseNotes.ForDisplay(new string('a', 10_000))!;
        Assert.Equal(4001, text.Length);
        Assert.EndsWith("…", text);
    }

    [Fact]
    public void The_update_carries_the_notes_of_the_release()
    {
        const string url = "https://github.com/JohnG-404/LauncherAPP/releases/download/v1.3.0/LauncherAPP-1.3.0-setup.exe";
        var json = "{\"tag_name\":\"v1.3.0\",\"body\":\"## Novidades\\n\\n- Uma coisa.\",\"assets\":["
            + "{\"name\":\"LauncherAPP-1.3.0-setup.exe\",\"browser_download_url\":\"" + url + "\"},"
            + "{\"name\":\"LauncherAPP-1.3.0-setup.exe.sha256\",\"browser_download_url\":\"" + url + ".sha256\"}]}";

        Assert.Equal("Novidades\n• Uma coisa.", UpdateCheck.Parse(json, new Version(1, 2, 0))!.Notes);
    }
}
