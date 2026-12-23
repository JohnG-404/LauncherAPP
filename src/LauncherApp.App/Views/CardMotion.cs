using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using LauncherApp.App.ViewModels;

namespace LauncherApp.App.Views;

/// <summary>
/// O objeto do card (a capa, a caixa de fita, o adesivo) sobe quando é o escolhido e um pouco com o mouse em cima.
/// Só ele se move: a área clicável e a etiqueta ficam paradas. Sem animação quando o Windows pede menos movimento.
/// </summary>
public static class CardMotion
{
    /// <summary>Quantos pixels o objeto sobe quando é o item escolhido.</summary>
    public static readonly DependencyProperty LiftProperty = DependencyProperty.RegisterAttached(
        "Lift", typeof(double), typeof(CardMotion), new PropertyMetadata(0d, OnLiftChanged));

    private static readonly DependencyProperty MoverProperty = DependencyProperty.RegisterAttached(
        "Mover", typeof(Mover), typeof(CardMotion), new PropertyMetadata(null));

    public static double GetLift(DependencyObject element) => (double)element.GetValue(LiftProperty);

    public static void SetLift(DependencyObject element, double value) => element.SetValue(LiftProperty, value);

    private static void OnLiftChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element && element.GetValue(MoverProperty) is null)
        {
            element.SetValue(MoverProperty, new Mover(element));
        }
    }

    private sealed class Mover
    {
        private readonly FrameworkElement _element;
        private readonly TranslateTransform _offset = new();
        private AppItemViewModel? _item;
        private Button? _button;

        public Mover(FrameworkElement element)
        {
            _element = element;
            element.RenderTransform = _offset;
            element.Loaded += (_, _) => Attach();
            element.Unloaded += (_, _) => Detach();
            element.DataContextChanged += (_, _) =>
            {
                if (element.IsLoaded)
                {
                    Attach();
                }
            };
        }

        private void Attach()
        {
            Detach();
            _item = _element.DataContext as AppItemViewModel;
            if (_item is not null)
            {
                PropertyChangedEventManager.AddHandler(_item, OnSelectedChanged, nameof(AppItemViewModel.IsSelected));
            }

            for (DependencyObject? parent = _element; parent is not null; parent = VisualTreeHelper.GetParent(parent))
            {
                if (parent is Button button)
                {
                    _button = button;
                    button.MouseEnter += OnMouse;
                    button.MouseLeave += OnMouse;
                    break;
                }
            }

            Move(animate: false);
        }

        private void Detach()
        {
            if (_item is not null)
            {
                PropertyChangedEventManager.RemoveHandler(_item, OnSelectedChanged, nameof(AppItemViewModel.IsSelected));
            }

            if (_button is not null)
            {
                _button.MouseEnter -= OnMouse;
                _button.MouseLeave -= OnMouse;
            }

            (_item, _button) = (null, null);
        }

        private void OnMouse(object sender, MouseEventArgs e) => Move(animate: true);

        private void OnSelectedChanged(object? sender, PropertyChangedEventArgs e) => Move(animate: true);

        private void Move(bool animate)
        {
            var lift = GetLift(_element);
            var target = _item?.IsSelected == true ? -lift : _button?.IsMouseOver == true ? -lift * 0.5 : 0;
            if (animate && SystemParameters.ClientAreaAnimation)
            {
                var animation = new DoubleAnimation(target, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                _offset.BeginAnimation(TranslateTransform.YProperty, animation);
            }
            else
            {
                _offset.BeginAnimation(TranslateTransform.YProperty, null);
                _offset.Y = target;
            }
        }
    }
}
