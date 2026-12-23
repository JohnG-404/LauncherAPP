using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace LauncherApp.App.Views;

/// <summary>
/// O contorno do que está com o foco enquanto o controle está em uso. O do Windows só aparece com o teclado e é fino
/// demais para ver do sofá.
/// </summary>
public sealed class FocusRing : Adorner
{
    private const double Gap = 4;
    private const double Radius = 12;

    private static FocusRing? _current;
    private readonly AdornerLayer _layer;
    private readonly Pen _line;
    private readonly Pen _edge;

    private FocusRing(FrameworkElement element, AdornerLayer layer)
        : base(element)
    {
        _layer = layer;
        IsHitTestVisible = false;
        _line = new Pen(element.TryFindResource("Theme.Accent") as Brush ?? Brushes.White, 3);

        // Uma borda escura em volta: a cor de destaque sozinha some em cima de uma arte da mesma cor.
        _edge = new Pen(new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), 6);
    }

    /// <summary>Passa o contorno para este elemento; null tira da tela.</summary>
    public static void Show(FrameworkElement? element)
    {
        if (ReferenceEquals(_current?.AdornedElement, element))
        {
            return;
        }

        _current?._layer.Remove(_current);
        _current = null;
        if (element is not null && AdornerLayer.GetAdornerLayer(element) is { } layer)
        {
            _current = new FocusRing(element, layer);
            layer.Add(_current);

            // Rola um pouco além do elemento, para o contorno não sair cortado. A biblioteca já cuida dos cards dela.
            if (element.DataContext is not ViewModels.AppItemViewModel)
            {
                var area = new Rect(element.RenderSize);
                area.Inflate(Gap * 3, Gap * 3);
                element.BringIntoView(area);
            }
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var area = new Rect(AdornedElement.RenderSize);
        area.Inflate(Gap, Gap);
        drawingContext.DrawRoundedRectangle(null, _edge, area, Radius, Radius);
        drawingContext.DrawRoundedRectangle(null, _line, area, Radius, Radius);
    }
}
