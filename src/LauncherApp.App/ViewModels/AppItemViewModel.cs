using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using LauncherApp.App.Services;
using LauncherApp.Core.Actions;
using LauncherApp.Core.Library;
using LauncherApp.Core.Models;
using LauncherApp.Core.Text;

namespace LauncherApp.App.ViewModels;

/// <summary>Quando os arquivos do ícone e da capa mudaram: um arquivo refeito com o mesmo nome precisa ser lido de novo.</summary>
public readonly record struct ArtStamp(long Icon, long Cover)
{
    public static ArtStamp Of(LibraryItem item) => new(Ticks(item.DisplayIcon), Ticks(item.CoverPath));

    private static long Ticks(string? path)
    {
        try
        {
            return string.IsNullOrEmpty(path) ? 0 : File.GetLastWriteTimeUtc(path).Ticks;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return 0;
        }
    }
}

/// <summary>
/// Um item da biblioteca pronto para a tela: textos, cores, capa e ícone. É o mesmo objeto enquanto o item existir;
/// uma recarga só avisa a tela quando algo dele mudou.
/// </summary>
public sealed class AppItemViewModel(LibraryItem item, ArtStamp art = default) : ObservableObject
{
    private static readonly Color[] CoverPalette =
    [
        Color.FromRgb(0x9C, 0x2F, 0x3C), Color.FromRgb(0xB0, 0x6A, 0x1C), Color.FromRgb(0x2E, 0x6B, 0x4F), Color.FromRgb(0x24, 0x5C, 0x9C),
        Color.FromRgb(0x6B, 0x3F, 0x8F), Color.FromRgb(0x8A, 0x7A, 0x10), Color.FromRgb(0x3F, 0x7F, 0x31), Color.FromRgb(0x46, 0x56, 0xC2),
        Color.FromRgb(0x7A, 0x3B, 0x63), Color.FromRgb(0x2C, 0x6E, 0x7A),
    ];

    private static readonly Color NeutralCover = Color.FromRgb(0x34, 0x37, 0x41);

    private ImageSource? _icon;
    private bool _iconLoaded;
    private bool _isSelected;
    private ArtStamp _art = art;

    public LibraryItem Item { get; private set; } = item;

    public string Key => Item.Entry.Key;

    public string Name => Item.DisplayName;

    public AppSource Source => Item.Entry.Source;

    public bool IsGame => Item.Kind == AppKind.Game;

    public bool IsFavorite => Item.Favorite;

    public bool IsManual => Source == AppSource.Manual;

    public bool Missing => Item.Missing;

    public string? Publisher => Item.Entry.Publisher;

    public string? Version => Item.Entry.Version;

    public string? InstallPath => Item.Entry.InstallPath;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string Initials => MakeInitials(Name);

    private Color? _coverColor;

    /// <summary>
    /// Cor da capa: tirada do próprio ícone (a cor mais forte dele, escurecida), para o ícone combinar com o fundo.
    /// Ícone cinza vira um fundo neutro; sem ícone, uma cor fixa pelo nome.
    /// </summary>
    public Color CoverColor => _coverColor ??= Icon is BitmapSource bitmap
        ? IconColors.Background(bitmap) ?? NeutralCover
        : CoverPalette[Math.Abs(StableHash(Name)) % CoverPalette.Length];

    private Color? _iconBackColor;

    /// <summary>A cor da capa ajustada para o ícone não sumir nela (logos de uma cor só).</summary>
    private Color IconBackColor => _iconBackColor ??= Icon is BitmapSource bitmap ? IconColors.Readable(bitmap, CoverColor) : CoverColor;

    /// <summary>
    /// Fundo da capa: a cor do item com um brilho no canto, como no protótipo. O brilho é mais fraco quando a cor
    /// foi ajustada, para não tirar o contraste de volta.
    /// </summary>
    public Brush CoverBrush => Frozen(new RadialGradientBrush
    {
        GradientOrigin = new Point(0.8, 0.1),
        Center = new Point(0.8, 0.1),
        RadiusX = 1.2,
        RadiusY = 0.9,
        GradientStops = { new GradientStop(Mix(IconBackColor, Colors.White, IconBackColor == CoverColor ? 0.22 : 0.06), 0), new GradientStop(IconBackColor, 0.55), new GradientStop(IconBackColor, 1) },
    });

    /// <summary>Fundo da vitrine: a cor do item escurecendo para a direita e para baixo.</summary>
    public Brush HeroBrush => Frozen(new RadialGradientBrush
    {
        GradientOrigin = new Point(0.85, 0.2),
        Center = new Point(0.85, 0.2),
        RadiusX = 1.2,
        RadiusY = 1.4,
        GradientStops =
        {
            new GradientStop(Mix(CoverColor, Colors.White, 0.12), 0),
            new GradientStop(Mix(CoverColor, Colors.Black, 0.35), 0.45),
            new GradientStop(Mix(CoverColor, Colors.Black, 0.8), 1),
        },
    });

    public Brush InitialsBrush => Frozen(new SolidColorBrush(CoverColor));

    public Brush SourceBrush => SourceBrushes.For(Source);

    public string SourceLabel => LocalizationService.Get("Source_" + Source);

    public string KindLabel => LocalizationService.Get(IsGame ? "Kind_Game" : "Kind_App");

    /// <summary>"Jogar" para jogos, "Abrir" para o resto.</summary>
    public string LaunchLabel => LocalizationService.Get(IsGame ? "Action_Play" : "Action_Open");

    public bool CanOpenOrigin => LaunchPlan.OpenInOrigin(Item.Entry) is not null;

    public string OriginName => Source == AppSource.Adobe ? "Creative Cloud" : SourceLabel;

    public string OriginLabel => CanOpenOrigin
        ? LocalizationService.Format("Action_OpenIn", OriginName)
        : LocalizationService.Get("Action_NoLauncher");

    public bool CanOpenFolder => LaunchPlan.OpenFolder(Item.Entry) is not null;

    public string FavoriteLabel => LocalizationService.Get(IsFavorite ? "Action_Unfavorite" : "Action_Favorite");

    public string SizeText => Item.Entry.SizeBytes is { } bytes ? FormatSize(bytes) : "—";

    public string InstalledText => Item.Entry.InstalledAt?.LocalDateTime.ToShortDateString() ?? "—";

    /// <summary>Linha embaixo do título da vitrine: "Valve, Steam. Tamanho 33,4 GB".</summary>
    public string HeroSubtitle => string.Join(", ", new[] { Publisher, SourceLabel }.Where(s => !string.IsNullOrWhiteSpace(s)))
        + (Item.Entry.SizeBytes is null ? "" : ". " + LocalizationService.Get("Col_Size") + " " + SizeText)
        + (PlayTimeText is null ? "" : ". " + PlayTimeText);

    public string Tooltip => string.Join(Environment.NewLine, new[] { Name, Publisher, InstallPath }.Where(s => !string.IsNullOrWhiteSpace(s)));

    /// <summary>Ícone do cache; null mostra as iniciais.</summary>
    public ImageSource? Icon
    {
        get
        {
            if (!_iconLoaded)
            {
                _iconLoaded = true;
                _icon = LoadIcon(Item.DisplayIcon);
            }

            return _icon;
        }
    }

    private const int CoverWidth = 400;
    private ImageSource? _cover;
    private bool _coverLoaded;

    /// <summary>Capa vertical (arte do jogo); null usa a capa do tema com o ícone.</summary>
    public ImageSource? Cover
    {
        get
        {
            if (!_coverLoaded)
            {
                _coverLoaded = true;
                _cover = LoadIcon(Item.CoverPath, CoverWidth);
            }

            return _cover;
        }
    }

    private const int BackdropWidth = 16;
    private ImageSource? _coverBackdrop;

    /// <summary>A capa reduzida a poucos pixels: ampliada de volta, vira o fundo borrado do card sem o custo de um efeito.</summary>
    public ImageSource? CoverBackdrop => _coverBackdrop ??= Cover is null ? null : LoadIcon(Item.CoverPath, BackdropWidth);

    /// <summary>Troca os dados pelos da recarga. Sem mudança, nada acontece: o card nem é redesenhado.</summary>
    public void Update(LibraryItem item, ArtStamp art)
    {
        if (item == Item && art == _art)
        {
            return;
        }

        var (old, oldArt) = (Item, _art);
        Item = item;
        _art = art;
        if (old.DisplayIcon != item.DisplayIcon || oldArt.Icon != art.Icon)
        {
            _icon = null;
            _iconLoaded = false;
        }

        if (old.CoverPath != item.CoverPath || oldArt.Cover != art.Cover)
        {
            _cover = null;
            _coverBackdrop = null;
            _coverLoaded = false;
        }

        // Vêm do ícone ou, sem ele, do nome.
        _coverColor = null;
        _iconBackColor = null;
        OnPropertyChanged(string.Empty); // todas as propriedades
    }

    /// <summary>
    /// Lê do disco, fora da thread da interface, as imagens que a tela ainda não pediu: ao rolar, elas já estão prontas.
    /// </summary>
    public async Task WarmArtAsync()
    {
        var (current, stamp, icon, cover) = (Item, _art, !_iconLoaded, !_coverLoaded);
        if (!icon && !cover)
        {
            return;
        }

        var (newIcon, newCover, newBackdrop) = await Task.Run(() => (
            icon ? LoadIcon(current.DisplayIcon) : null,
            cover ? LoadIcon(current.CoverPath, CoverWidth) : null,
            cover ? LoadIcon(current.CoverPath, BackdropWidth) : null));
        if (current != Item || stamp != _art)
        {
            return; // mudou enquanto lia
        }

        if (!_iconLoaded)
        {
            _icon = newIcon;
            _iconLoaded = true;
        }

        if (!_coverLoaded)
        {
            _cover = newCover;
            _coverBackdrop = newBackdrop;
            _coverLoaded = true;
        }
    }

    public bool CanElevate => LaunchPlan.CanElevate(Item.Entry);

    /// <summary>"12 h 30 min jogados" ou null se nunca foi aberto pelo app.</summary>
    public string? PlayTimeText => Item.PlayTime <= TimeSpan.Zero ? null : LocalizationService.Format("Play_Time", FormatDuration(Item.PlayTime));

    public string? LastPlayedText => Item.LastPlayed is { } last ? LocalizationService.Format("Play_Last", last.LocalDateTime.ToShortDateString()) : null;

    public static string FormatDuration(TimeSpan time) => time.TotalHours >= 1
        ? $"{(int)time.TotalHours} h {time.Minutes:D2} min"
        : $"{Math.Max(1, (int)time.TotalMinutes)} min";

    public bool Matches(string query) =>
        SearchText.Contains(Name, query) || SearchText.Contains(Publisher, query) || SearchText.Contains(SourceLabel, query);

    /// <summary>Textos que dependem do idioma.</summary>
    public void RefreshTexts()
    {
        foreach (var name in new[] { nameof(SourceLabel), nameof(KindLabel), nameof(LaunchLabel), nameof(OriginLabel), nameof(FavoriteLabel), nameof(HeroSubtitle), nameof(OriginName), nameof(PlayTimeText), nameof(LastPlayedText) })
        {
            OnPropertyChanged(name);
        }
    }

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

    private static ImageSource? LoadIcon(string? path, int width = 192)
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
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache; // o arquivo pode ter sido refeito com o mesmo nome
            image.DecodePixelWidth = width;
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

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + ((b.R - a.R) * t)), (byte)(a.G + ((b.G - a.G) * t)), (byte)(a.B + ((b.B - a.B) * t)));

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

    private static Brush Frozen(Brush brush)
    {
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
        [AppSource.Manual] = Make(0x8A, 0xB4, 0xF8),
        [AppSource.Ubisoft] = Make(0x4D, 0x8D, 0xF7),
        [AppSource.EA] = Make(0xFF, 0x5A, 0x5F),
        [AppSource.BattleNet] = Make(0x14, 0xB8, 0xF0),
        [AppSource.Riot] = Make(0xEB, 0x3C, 0x4B),
        [AppSource.Folder] = Make(0x7F, 0xC9, 0x6B),
    };

    public static Brush For(AppSource source) => Brushes.TryGetValue(source, out var b) ? b : Brushes[AppSource.StartMenu];

    private static SolidColorBrush Make(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>Acha a cor predominante de um ícone para usar de fundo.</summary>
public static class IconColors
{
    private const int Buckets = 24;

    public static Color? Background(BitmapSource icon) => Pixels(icon) is { } pixels ? Pick(pixels) : null;

    /// <summary>O fundo dado, escurecido ou clareado se o ícone quase não aparece nele.</summary>
    public static Color Readable(BitmapSource icon, Color background)
    {
        if (Pixels(icon) is not { } pixels)
        {
            return background;
        }

        var (r, g, b) = LauncherApp.Detection.Icons.IconBackdrop.Adjust(pixels, (background.R, background.G, background.B));
        return Color.FromRgb(r, g, b);
    }

    private static byte[]? Pixels(BitmapSource icon)
    {
        try
        {
            var source = icon.PixelWidth > 64 ? new TransformedBitmap(icon, new ScaleTransform(64.0 / icon.PixelWidth, 64.0 / icon.PixelWidth)) : (BitmapSource)icon;
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[bgra.PixelWidth * bgra.PixelHeight * 4];
            bgra.CopyPixels(pixels, bgra.PixelWidth * 4, 0);
            return pixels;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Agrupa os pixels saturados por matiz; o grupo mais forte dá a cor, ajustada para um fundo escuro.</summary>
    internal static Color? Pick(byte[] bgra)
    {
        var weight = new double[Buckets];
        var r = new double[Buckets];
        var g = new double[Buckets];
        var b = new double[Buckets];
        var opaque = 0;

        for (var i = 0; i < bgra.Length; i += 4)
        {
            if (bgra[i + 3] < 200)
            {
                continue;
            }

            opaque++;
            var (h, sat, val) = ToHsv(bgra[i + 2], bgra[i + 1], bgra[i]);
            if (sat < 0.3 || val < 0.25)
            {
                continue;
            }

            var k = Math.Min(Buckets - 1, (int)(h / 360 * Buckets));
            var w = sat * val;
            weight[k] += w;
            r[k] += bgra[i + 2] * w;
            g[k] += bgra[i + 1] * w;
            b[k] += bgra[i] * w;
        }

        var best = Array.IndexOf(weight, weight.Max());
        if (opaque == 0 || weight[best] < opaque * 0.04)
        {
            return null; // ícone praticamente cinza
        }

        var (hue, s, _) = ToHsv(r[best] / weight[best], g[best] / weight[best], b[best] / weight[best]);
        return FromHsv(hue, Math.Clamp(s, 0.35, 0.7), 0.46);
    }

    private static (double H, double S, double V) ToHsv(double r, double g, double b)
    {
        r /= 255;
        g /= 255;
        b /= 255;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var d = max - min;
        var h = d == 0 ? 0
            : max == r ? 60 * (((g - b) / d) % 6)
            : max == g ? 60 * (((b - r) / d) + 2)
            : 60 * (((r - g) / d) + 4);
        if (h < 0)
        {
            h += 360;
        }

        return (h, max == 0 ? 0 : d / max, max);
    }

    private static Color FromHsv(double h, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs((h / 60 % 2) - 1));
        var m = v - c;
        var (r, g, b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }
}
