using LauncherApp.Detection.Windows;

namespace LauncherApp.WindowsTests;

public sealed class IconCacheTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "LauncherAPP-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    /// <summary>Riot grava caminhos com "/", e Ubisoft e Overwolf com a barra repetida.</summary>
    [Theory]
    [InlineData(@"C:\Windows\explorer.exe")]
    [InlineData("C:/Windows/explorer.exe")]
    [InlineData(@"C:\Windows\\explorer.exe")]
    public void Icon_is_read_whatever_the_slashes(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var png = new IconCache(_dir).GetOrCreate(path);
        Assert.NotNull(png);
        Assert.True(File.Exists(png));
    }
}
