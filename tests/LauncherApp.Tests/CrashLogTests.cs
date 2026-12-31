using LauncherApp.Core.Text;

namespace LauncherApp.Tests;

public class CrashLogTests
{
    [Fact]
    public void The_message_follows_the_language()
    {
        var pt = CrashText.Message("pt", fatal: true, "falhou", "x.log");
        Assert.Contains("e vai fechar", pt);
        Assert.Contains("x.log", pt);

        var other = CrashText.Message("es", fatal: false, "boom", "x.log");
        Assert.StartsWith("LauncherAPP ran into an error.", other);
        Assert.Contains("boom", other);
    }

    [Fact]
    public void The_log_starts_over_when_it_gets_too_big_and_keeps_the_previous_one()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "logs", "crash.log");

        LogFile.Append(path, "primeiro", maxBytes: 10);
        LogFile.Append(path, "segundo", maxBytes: 10);
        Assert.Equal("primeirosegundo", File.ReadAllText(path));

        LogFile.Append(path, "terceiro", maxBytes: 10);
        Assert.Equal("terceiro", File.ReadAllText(path));
        Assert.Equal("primeirosegundo", File.ReadAllText(path + ".old"));
    }
}
