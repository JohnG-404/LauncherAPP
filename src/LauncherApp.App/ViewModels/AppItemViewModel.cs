using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using LauncherApp.App.Services;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;

namespace LauncherApp.App.ViewModels;

/// <summary>Um item da biblioteca pronto para a tela: textos, cores e ícone.</summary>
public sealed class AppItemViewModel(LibraryItem item)
{
    private static readonly Color[] InitialsPalette =
    [
        Color.FromRgb(0x9C, 0x2F, 0x3C), Color.FromRgb(0xB8, 0x5F, 0x17), Color.FromRgb(0x2E, 0x6B, 0x4F), Color.FromRgb(0x2C, 0x5D, 0x8F),
        Color.FromRgb(0x6B, 0x3F, 0x8F), Color.FromRgb(0x8A, 0x6D, 0x1F), Color.FromRgb(0x3F, 0x5F, 0x6B), Color.FromRgb(0x7A, 0x3B, 0x63),
    ];

    private ImageSource? _icon;
    private bool _iconLoaded;

    public LibraryItem Item { get; } = item;

    public string Key => Item.Entry.Key;

    public string Name => Item.DisplayName;

    public AppSource Source => Item.Entry.Source;

    public bool IsGame => Item.Kind == AppKind.Game;

    public bool Missing => Item.Missing;

    public string? Publisher => Item.Entry.Publisher;

    public string? InstallPath => Item.Entry.InstallPath;

    public string Initials { get; } = MakeInitials(item.DisplayName);

    public Brush InitialsBrush => Frozen(InitialsPalette[Math.Abs(StableHash(Name)) % InitialsPalette.Length]);

    public Brush SourceBrush => SourceBrushes.For(Source);

    public string SourceLabel => LocalizationService.Get("Source_" + Source);

    public string KindLabel => LocalizationService.Get(IsGame ? "Kind_Game" : "Kind_App");

    public string SizeText => Item.Entry.SizeBytes is { } bytes ? FormatSize(bytes) : "—";

    public string InstalledText => Item.Entry.InstalledAt?.LocalDateTime.ToShortDateString() ?? "—";

    public string Tooltip => string.Join(Environment.NewLine, new[] { Name, Publisher, InstallPath }.Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>Ícone do cache; null mostra as iniciais.</summary>
    public ImageSource? Icon
    {
        get
        {
            if (!_iconLoaded)
            {
                _iconLoaded = true;
                _icon = LoadIcon(Item.Entry.IconPath);
            }

            return _icon;
        }
    }

    public bool Matches(string query) =>
        Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)
        || Publisher?.Contains(query, StringComparison.CurrentCultureIgnoreCase) == true
        || SourceLabel.Contains(query, StringComparison.CurrentCultureIgnoreCase);

    internal static string MakeInitials(string name)
    {
        var words = name.Split([' ', '-', '_', ':', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(char.IsLetterOrDigit).ToArray()))
            .Where(w => w.Length > 0)
            .ToList();
        return words.Count switch
        {
            0 => "?",
            1 => words[0][..Math.Min(2, words[0].Length)].ToUpperInvariant(),
            _ => string.Concat(char.ToUpperInvariant(words[0][0]), char.ToUpperInvariant(words[1][0])),
        };
    }

    private static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return value.ToString(unit >= 3 ? "0.0" : "0", System.Globalization.CultureInfo.CurrentCulture) + " " + units[unit];
    }

    private static ImageSource? LoadIcon(string? path)
    {
        if (path is null || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelWidth = 64;
            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UriFormatException)
        {
            return null;
        }
    }

    private static int StableHash(string text)
    {
        unchecked
        {
            var hash = 17;
            foreach (var c in text)
            {
                hash = (hash * 31) + c;
            }

            return hash == int.MinValue ? 0 : hash;
        }
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

/// <summary>Um ponto colorido por origem, como no guia de estilo. Sem logos das lojas.</summary>
public static class SourceBrushes
{
    private static readonly Dictionary<AppSource, Brush> Brushes = new()
    {
        [AppSource.Steam] = Make(0x5C, 0x9D, 0xED),
        [AppSource.Epic] = Make(0xC8, 0xC8, 0xC8),
        [AppSource.Gog] = Make(0xB0, 0x7E, 0xE8),
        [AppSource.MicrosoftStore] = Make(0x3C, 0xC8, 0xB4),
        [AppSource.Adobe] = Make(0xF0, 0x7A, 0x6A),
        [AppSource.Registry] = Make(0xE0, 0xB0, 0x50),
        [AppSource.StartMenu] = Make(0x9A, 0x9A, 0x9A),
        [AppSource.Manual] = Make(0x60, 0xCD, 0xFF),
    };

    public static Brush For(AppSource source) => Brushes.TryGetValue(source, out var b) ? b : Brushes[AppSource.StartMenu];

    private static SolidColorBrush Make(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
