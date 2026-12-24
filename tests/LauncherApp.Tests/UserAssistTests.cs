using System.Buffers.Binary;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Detection.Usage;

namespace LauncherApp.Tests;

public class UserAssistTests
{
    private static readonly DateTimeOffset At = new(2026, 5, 3, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid ProgramFiles = new("6D809377-6AF0-444B-8957-A3773F02200E");

    private static byte[] Data(DateTimeOffset? at)
    {
        var data = new byte[72];
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(60), at?.ToFileTime() ?? 0);
        return data;
    }

    private static string? Folder(Guid id) => id == ProgramFiles ? @"C:\Program Files" : null;

    [Fact]
    public void Names_are_unscrambled_and_known_folders_resolved()
    {
        Assert.Equal(new ProgramUse(@"C:\Program Files\Editor\e.exe", At), UserAssist.Read(@"{6Q809377-6NS0-444O-8957-N3773S02200R}\Rqvgbe\r.rkr", Data(At), Folder));
        Assert.Equal(new ProgramUse("Notas_abc!App", At), UserAssist.Read("Abgnf_nop!Ncc", Data(At), Folder));
    }

    [Fact]
    public void Anything_else_is_ignored()
    {
        Assert.Null(UserAssist.Read("Abgnf", Data(null), Folder)); // nunca aberto
        Assert.Null(UserAssist.Read("Abgnf", new byte[16], Folder));
        Assert.Null(UserAssist.Read("Abgnf", null, Folder));
        Assert.Null(UserAssist.Read("{00000000-0000-0000-0000-000000000001}\\n.rkr", Data(At), Folder));
        Assert.Null(UserAssist.Read("Abgnf", [.. Enumerable.Repeat((byte)0xFF, 72)], Folder));
        Assert.Null(UserAssist.Read("Abgnf", [.. Enumerable.Repeat((byte)0x7F, 72)], Folder));
    }

    [Fact]
    public void Uses_go_to_the_item_that_was_opened()
    {
        var steam = Item(AppSource.Registry, "steam", @"C:\Steam\App", @"C:\Steam\App\steam.exe");
        var game = Item(AppSource.Steam, "730", @"C:\Steam\App\common\Jogo", null);
        var notes = Item(AppSource.MicrosoftStore, "Notas_abc!App", @"C:\Program Files\WindowsApps\Notas", null);
        var word = Item(AppSource.StartMenu, "word", @"C:\Office", @"C:\Office\word.exe");
        var excel = Item(AppSource.StartMenu, "excel", @"C:\Office", @"C:\Office\excel.exe");

        var uses = UserAssist.Match(
            [steam, game, notes, word, excel],
            [
                new(@"c:\steam\app\STEAM.EXE", At), new(@"C:\Steam\App\steam.exe", At.AddDays(-3)), new(@"C:\Steam\App\common\Jogo\bin\j.exe", At.AddDays(1)),
                new("notas_abc!app", At.AddDays(2)), new(@"C:\Office\word.exe", At.AddDays(4)), new(@"C:\Office\outro.exe", At.AddDays(5)),
                new(@"C:\Steam\App\common\Jogo\unins000.exe", At.AddDays(9)), new(@"D:\nada.exe", At),
            ]);

        Assert.Equal(
            new Dictionary<string, DateTimeOffset>
            {
                [steam.Entry.Key] = At, [game.Entry.Key] = At.AddDays(1), [notes.Entry.Key] = At.AddDays(2), [word.Entry.Key] = At.AddDays(4),
            },
            uses);
    }

    private static LibraryItem Item(AppSource source, string id, string? folder, string? exe) =>
        new() { Entry = new AppEntry { Source = source, SourceId = id, Name = id, InstallPath = folder, ExePath = exe } };
}
