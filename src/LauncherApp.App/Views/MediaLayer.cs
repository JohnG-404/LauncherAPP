using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using LauncherApp.App.Services;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using WpfAnimatedGif;

namespace LauncherApp.App.Views;

/// <summary>
/// Camada de mídia de um espaço (fundo ou vitrine): imagem, GIF, vídeo ou página do Wallpaper Engine,
/// com o escurecimento por cima. Pausada mostra a imagem parada. Fica atrás do conteúdo e não recebe cliques.
/// </summary>
public sealed class MediaLayer : Grid
{
    public static readonly DependencyProperty SlotProperty = DependencyProperty.Register(
        nameof(Slot), typeof(MediaSlot), typeof(MediaLayer), new PropertyMetadata(MediaSlot.Background, (d, _) => ((MediaLayer)d).Refresh()));

    public static readonly DependencyProperty StaticOnlyProperty = DependencyProperty.Register(
        nameof(StaticOnly), typeof(bool), typeof(MediaLayer), new PropertyMetadata(false, (d, _) => ((MediaLayer)d).Refresh()));

    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(
        nameof(Radius), typeof(CornerRadius), typeof(MediaLayer), new PropertyMetadata(default(CornerRadius), (d, _) => ((MediaLayer)d).UpdateClip()));

    private readonly Rectangle _dim = new() { Fill = Brushes.Black, IsHitTestVisible = false };
    private UIElement? _content;
    private Image? _leaving;
    private string? _key;

    public MediaLayer()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
        Children.Add(_dim);
        Loaded += (_, _) =>
        {
            MediaService.Instance.Changed += OnChanged;
            Refresh();
        };
        Unloaded += (_, _) =>
        {
            MediaService.Instance.Changed -= OnChanged;
            Clear();
        };
        SizeChanged += (_, _) => UpdateClip();
    }

    public MediaSlot Slot
    {
        get => (MediaSlot)GetValue(SlotProperty);
        set => SetValue(SlotProperty, value);
    }

    /// <summary>Só a imagem parada (prévias da tela Personalizar).</summary>
    public bool StaticOnly
    {
        get => (bool)GetValue(StaticOnlyProperty);
        set => SetValue(StaticOnlyProperty, value);
    }

    /// <summary>Raio dos cantos, para acompanhar a vitrine do tema.</summary>
    public CornerRadius Radius
    {
        get => (CornerRadius)GetValue(RadiusProperty);
        set => SetValue(RadiusProperty, value);
    }

    /// <summary>Há alguma mídia aparecendo (o fundo do tema pode ser escondido).</summary>
    public bool HasMedia => _content is not null;

    private void OnChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Refresh);

    private void Refresh()
    {
        if (!IsLoaded)
        {
            return;
        }

        var source = MediaService.Instance.For(Slot);
        if (source is null && StaticOnly && Slot == MediaSlot.Background)
        {
            source = MediaService.Instance.For(MediaSlot.Window); // prévia do Personalizar com o tema do Wallpaper Engine
        }

        if (source is null)
        {
            Clear();
            Visibility = Visibility.Collapsed;
            return;
        }

        Visibility = Visibility.Visible;
        _dim.Fill = source.LightVeil ? Brushes.White : Brushes.Black;
        _dim.Opacity = Math.Clamp(source.Dim, 0, 0.95);

        var paused = StaticOnly || MediaService.Instance.IsPaused;
        var kind = source.Kind;
        var path = source.Path;
        if (source.Bitmap is not null)
        {
            kind = MediaKind.Image;
        }
        else if (paused && kind is MediaKind.Video or MediaKind.Web)
        {
            if (source.StillPath is null)
            {
                Clear();
                return;
            }

            kind = MediaService.KindOfImage(source.StillPath);
            path = source.StillPath;
        }

        var key = $"{kind}|{path}|{paused}|{source.Mute}";
        if (key == _key)
        {
            return;
        }

        // De uma imagem para outra: a antiga fica embaixo até a nova aparecer.
        var old = !paused && kind is MediaKind.Image or MediaKind.Gif ? _content as Image : null;
        if (old is not null)
        {
            DropLeaving();
            _leaving = old;
            _content = null;
        }

        ClearContent();
        _key = key;
        try
        {
            _content = kind switch
            {
                MediaKind.Image when source.Bitmap is { } bitmap => MakeImage(bitmap),
                MediaKind.Image => MakeImage(path, animate: false),
                MediaKind.Gif => MakeImage(path, animate: !paused),
                MediaKind.Video => MakeVideo(path, source.Mute),
                MediaKind.Web => MakeWeb(path, source.Mute),
                _ => null,
            };
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            _content = null; // arquivo sumiu ou formato que o Windows não abre: fica o tema
        }

        if (_content is not null)
        {
            Children.Insert(_leaving is null ? 0 : 1, _content);
        }

        if (_leaving is { } leaving)
        {
            if (_content is null)
            {
                DropLeaving();
                return;
            }

            var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(400)) { FillBehavior = FillBehavior.Stop };
            fade.Completed += (_, _) =>
            {
                if (ReferenceEquals(_leaving, leaving))
                {
                    DropLeaving();
                }
            };
            _content.BeginAnimation(OpacityProperty, fade);
        }
    }

    private static Image MakeImage(string path, bool animate)
    {
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.UriSource = new Uri(path);
        bitmap.CacheOption = BitmapCacheOption.OnLoad; // não prende o arquivo
        bitmap.EndInit();
        bitmap.Freeze();

        var image = new Image { Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        if (animate)
        {
            ImageBehavior.SetAnimatedSource(image, bitmap);
        }
        else
        {
            image.Source = bitmap;
        }

        return image;
    }

    private static Image MakeImage(BitmapSource bitmap)
    {
        var image = new Image { Source = bitmap, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    private static MediaElement MakeVideo(string path, bool mute)
    {
        var video = new MediaElement
        {
            LoadedBehavior = MediaState.Manual,
            UnloadedBehavior = MediaState.Close,
            Stretch = Stretch.UniformToFill,
            IsMuted = mute,
            Volume = mute ? 0 : 0.5,
            Source = new Uri(path),
        };
        video.MediaEnded += (_, _) =>
        {
            video.Position = TimeSpan.Zero;
            video.Play();
        };
        video.Play();
        return video;
    }

    private static WebView2CompositionControl MakeWeb(string path, bool mute)
    {
        // Controle por composição: desenha dentro do WPF, então o conteúdo da vitrine fica por cima.
        var web = new WebView2CompositionControl
        {
            IsHitTestVisible = false,
            Focusable = false,
            DefaultBackgroundColor = System.Drawing.Color.Black,
            CreationProperties = new CoreWebView2CreationProperties
            {
                UserDataFolder = System.IO.Path.Combine(
                    LauncherApp.Core.AppPaths.DataDir, "webview"),
            },
        };
        web.CoreWebView2InitializationCompleted += (_, e) =>
        {
            if (e.IsSuccess)
            {
                web.CoreWebView2.IsMuted = mute;
                web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                web.CoreWebView2.Settings.AreDevToolsEnabled = false;
            }
        };
        web.Source = new Uri(path);
        return web;
    }

    private void Clear()
    {
        DropLeaving();
        ClearContent();
    }

    private void DropLeaving()
    {
        if (_leaving is not null)
        {
            Release(_leaving);
            _leaving = null;
        }
    }

    private void ClearContent()
    {
        _key = null;
        if (_content is null)
        {
            return;
        }

        Release(_content);
        _content = null;
    }

    private void Release(UIElement content)
    {
        switch (content)
        {
            case MediaElement video:
                video.Stop();
                video.Close();
                break;
            case Image image:
                ImageBehavior.SetAnimatedSource(image, null);
                image.Source = null;
                break;
            case IDisposable disposable:
                disposable.Dispose();
                break;
        }

        Children.Remove(content);
    }

    private void UpdateClip()
    {
        var r = Radius.TopLeft;
        Clip = r > 0 && ActualWidth > 0
            ? new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), r, r)
            : null;
    }
}
