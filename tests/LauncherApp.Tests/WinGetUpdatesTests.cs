using LauncherApp.Core.Updates;

namespace LauncherApp.Tests;

public class WinGetUpdatesTests
{
    /// <summary>Monta a tabela como o WinGet: cada coluna tem a largura do maior texto e mais um espaço.</summary>
    private static string Table(params string[][] rows)
    {
        var widths = Enumerable.Range(0, rows[0].Length).Select(c => rows.Max(r => Width(r[c]))).ToList();
        var lines = rows.Select(r => string.Join(' ', r.Select((cell, c) => cell + new string(' ', widths[c] - Width(cell)))).TrimEnd()).ToList();
        lines.Insert(1, new string('-', widths.Sum() + widths.Count - 1));
        return string.Join("\r\n", lines) + "\r\n";

        static int Width(string text) => text.Sum(c => c >= 0x2E80 && c != '…' ? 2 : 1);
    }

    [Fact]
    public void Reads_the_table_in_portuguese_after_the_progress_bar()
    {
        var output = "\r   - \r   \\ \r                    \r" + Table(
            ["Nome", "ID", "Versão", "Disponível", "Origem"],
            ["7-Zip 24.08 (x64)", "7zip.7zip", "24.08", "25.01", "winget"],
            ["Notepad++ (64-bit x64)", "Notepad++.Notepad++", "< 8.7", "8.8.5", "winget"]) + "2 atualizações disponíveis.\r\n";

        Assert.Equal(
            [
                new ProgramUpdate("7-Zip 24.08 (x64)", "7zip.7zip", "24.08", "25.01"),
                new ProgramUpdate("Notepad++ (64-bit x64)", "Notepad++.Notepad++", "< 8.7", "8.8.5"),
            ],
            WinGetUpdates.Parse(output));
    }

    [Fact]
    public void Wide_letters_do_not_move_the_columns()
    {
        var output = Table(
            ["名称", "ID", "版本", "可用"],
            ["微信", "Tencent.WeChat", "3.9", "4.0"],
            ["Git", "Git.Git", "2.40", "2.51"]);
        Assert.Equal(["Tencent.WeChat", "Git.Git"], WinGetUpdates.Parse(output).Select(u => u.Id));
        Assert.Equal("微信", WinGetUpdates.Parse(output)[0].Name);
    }

    [Fact]
    public void Programs_that_need_a_choice_come_in_their_own_table()
    {
        string[] header = ["Name", "Id", "Version", "Available", "Source"];
        var chosen = "The following packages have an upgrade available, but require explicit targeting for upgrade:\r\n"
            + Table(header, ["Discord", "Discord.Discord", "1.0", "1.1", "winget"]);
        var both = Table(header, ["Git", "Git.Git", "2.40", "2.51", "winget"]) + "1 upgrades available.\r\n\r\n" + chosen;

        Assert.Equal([("Git.Git", false), ("Discord.Discord", true)], WinGetUpdates.Parse(both).Select(u => (u.Id, u.NeedsChoice)));
        Assert.Equal([("Discord.Discord", true)], WinGetUpdates.Parse(chosen).Select(u => (u.Id, u.NeedsChoice)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("No installed package found matching input criteria.\r\n")]
    [InlineData("Nenhum pacote.\r\n--------------------\r\nAlgum texto qualquer daqui para a frente.")]
    public void Anything_else_is_an_empty_list(string output) => Assert.Empty(WinGetUpdates.Parse(output));

    [Fact]
    public void A_cut_id_is_searched_and_a_whole_one_must_match()
    {
        Assert.Contains("--exact", WinGetUpdates.UpgradeArguments(new ProgramUpdate("A", "Git.Git", "1", "2")));

        var cut = WinGetUpdates.UpgradeArguments(new ProgramUpdate("A", "Microsoft.VisualStudio.2022.Comm…", "1", "2"));
        Assert.DoesNotContain("--exact", cut);
        Assert.Contains("Microsoft.VisualStudio.2022.Comm", cut);

        Assert.Throws<ArgumentException>(() => WinGetUpdates.UpgradeArguments(new ProgramUpdate("A", "--all", "1", "2")));
        Assert.Throws<ArgumentException>(() => WinGetUpdates.UpgradeArguments(new ProgramUpdate("A", "a.b --override x", "1", "2")));
    }

    [Fact]
    public void The_last_message_says_why_it_failed() =>
        Assert.Equal("Installer failed with exit code: 1603", WinGetUpdates.LastMessage("Starting...\r\n██████  50%\rInstaller failed with exit code: 1603\r\nInstaller log is available at: C:\\Temp\\a.log\r\n\r\n  \r\n"));
}
