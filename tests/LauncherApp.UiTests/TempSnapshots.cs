using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.Core.Definitions;
using LauncherApp.Core.Models;

namespace LauncherApp.UiTests;

public class TempSnapshots
{
    [Fact]
    public async Task Take()
    {
        var output = Environment.GetEnvironmentVariable("SNAP_DIR");
        if (output is null)
        {
            return;
        }

        Directory.CreateDirectory(output);
        (string Name, int Id)[] games =
        [
            ("Arena Breakout: Infinite", 2073620), ("Deadlock", 1422450), ("Destiny 2", 1085660), ("Godot Engine", 404790), ("Overwatch", 2357570),
            ("Red Dead Redemption 2", 1174180), ("Stardew Valley", 413150), ("Subnautica 2", 1962700),
        ];
        using var http = new HttpClient();
        var covers = new Dictionary<string, byte[]>();
        foreach (var (name, id) in games)
        {
            foreach (var file in new[] { "library_600x900_2x.jpg", "library_600x900.jpg" })
            {
                var response = await http.GetAsync($"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{id}/{file}");
                Console.WriteLine($"SNAP {name} {file} {response.StatusCode}");
                if (response.IsSuccessStatusCode)
                {
                    covers[name] = await response.Content.ReadAsByteArrayAsync();
                    break;
                }
            }
        }

        foreach (var theme in new[] { "neutro", "locadora", "fliperama", "terminal", "nave", "caderno" })
        {
            using var app = new AppSession { Theme = theme };
            app.Seed([.. covers.Keys, "Sem capa"]);
            foreach (var (name, bytes) in covers)
            {
                var file = Path.Combine(app.DataDir, Guid.NewGuid().ToString("N") + ".jpg");
                File.WriteAllBytes(file, bytes);
                app.Library.SetCover(AppKeys.For(AppSource.Manual, name), file);
            }

            app.Start();
            app.Main.Patterns.Window.Pattern.SetWindowVisualState(WindowVisualState.Maximized);
            app.FindByName("Stardew Valley");
            await Task.Delay(2500);
            Capture.Element(app.Main).ToFile(Path.Combine(output, theme + ".png"));
        }
    }
}
