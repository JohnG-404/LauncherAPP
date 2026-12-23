using LauncherApp.Core.Actions;
using LauncherApp.Detection.Icons;

namespace LauncherApp.Tests;

public class OpenRequestTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 20, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("steam:570")]
    [InlineData("manual:c:\\jogos\\é meu\\jogo.exe -a \"b c\"")]
    public void Key_survives_the_command_line(string key)
    {
        var argument = OpenRequests.ArgumentFor(key);

        Assert.DoesNotContain(' ', argument);
        Assert.DoesNotContain('"', argument);
        Assert.Equal(key, OpenRequests.KeyFrom(["--tray", argument]));
    }

    [Fact]
    public void No_key_without_the_argument()
    {
        Assert.Null(OpenRequests.KeyFrom(["--tray"]));
        Assert.Null(OpenRequests.KeyFrom(["--abrir="]));
    }

    [Fact]
    public void Open_app_takes_each_request_once_and_in_order()
    {
        using var temp = new TempDir();
        var requests = new OpenRequests(temp.Path);
        Assert.Empty(requests.Take(Now));
        requests.Add("steam:2", Now);
        requests.Add("steam:1", Now.AddSeconds(1));

        Assert.Equal(["steam:2", "steam:1"], requests.Take(Now.AddSeconds(2)));
        Assert.Empty(requests.Take(Now.AddSeconds(2)));
    }

    [Fact]
    public void An_old_request_does_not_open_anything()
    {
        using var temp = new TempDir();
        var requests = new OpenRequests(temp.Path);
        requests.Add("steam:1", Now); // o app fechou antes de atender

        Assert.Empty(requests.Take(Now.AddMinutes(10)));
        Assert.Empty(requests.Take(Now.AddSeconds(1))); // e foi descartado
    }

    [Fact]
    public void Png_becomes_an_icon_file()
    {
        // Assinatura e IHDR de um PNG de 256 x 128.
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 1, 0, 0, 0, 0, 128, 8, 6, 0, 0, 0];

        var ico = IcoFile.FromPng(png)!;

        Assert.Equal([0, 0, 1, 0, 1, 0, 0, 128, 0, 0, 1, 0, 32, 0], ico[..14]); // 0 = 256
        Assert.Equal(png.Length, BitConverter.ToInt32(ico, 14));
        Assert.Equal(22, BitConverter.ToInt32(ico, 18));
        Assert.Equal(png, ico[22..]);
        Assert.Null(IcoFile.FromPng([1, 2, 3]));
        png[18] = 2; // 512 de largura não cabe num .ico
        Assert.Null(IcoFile.FromPng(png));
    }
}
