using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Floe.App.Effects.Glass;
using Floe.App.Services;

namespace Floe.App.Windows;

/// <summary>Rain on the dock's glass: a layer over the glass, clipped to the dock's shape, under the rim and the icons.</summary>
public partial class DockWindow
{
    private readonly Rectangle _rainFx = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Fill = new SolidColorBrush(Color.FromArgb(2, 0, 0, 0)) };
    private RainEffect? _rain;
    private readonly TranslateTransform _rainClipShift = new();
    private double _rainAmount = double.NaN, _rainTop = double.NaN, _rainBottom = double.NaN, _rainLeft = double.NaN, _rainRight = double.NaN;

    private bool RainOn => GlassSettings.Rain > 0 && !GlassSettings.Cyber && RainEffect.IsAvailable;

    private void InitRain()
    {
        _rainFx.Clip = new GeometryGroup { Children = { _shapeGeometry }, Transform = _rainClipShift };
        var at = ShapeLayer.Children.IndexOf(_glass);
        ShapeLayer.Children.Insert(at < 0 ? ShapeLayer.Children.Count : at + 1, _rainFx);
        GlassSettings.Changed += OnRainSettingsChanged;
    }

    private void OnRainSettingsChanged() => Dispatcher.BeginInvoke(UpdateRain);

    private void UpdateRain()
    {
        if (!RainOn)
        {
            if (_rainFx.Visibility != Visibility.Collapsed)
            {
                _rain?.Run(false);
                _rainFx.Visibility = Visibility.Collapsed;
                _rainFx.Effect = null;
            }

            return;
        }

        _rain ??= new RainEffect();
        if (!ReferenceEquals(_rainFx.Effect, _rain)) _rainFx.Effect = _rain;
        if (_rainFx.Visibility != Visibility.Visible) _rainFx.Visibility = Visibility.Visible;
        if (GlassSettings.RainHold is { } held)
        {
            _rain.Run(false);
            _rain.Time = held;
        }
        else
        {
            _rain.Run(true);
        }

        // the same surface as the lit plate: only the window, or the bar when the taskbar is wider than it
        var originX = Math.Min(0, _capsuleLeft - 8);
        var layerWidth = Math.Max(1, Math.Max(_windowWidth, _capsuleLeft + _capsuleWidth + 8) - originX);
        if (Canvas.GetLeft(_rainFx) != originX)
        {
            Canvas.SetLeft(_rainFx, originX);
            _rainClipShift.X = -originX;
        }

        if (_rainFx.Width != layerWidth) _rainFx.Width = layerWidth;
        if (_rainFx.Height != WindowHeight) _rainFx.Height = WindowHeight;

        var bounds = _shapeGeometry.Bounds;
        var top = TaskbarOn && !bounds.IsEmpty ? bounds.Top : RestTop;
        if (Changed(ref _rainAmount, GlassSettings.Rain)) _rain.Amount = _rainAmount;
        if (Changed(ref _rainTop, top) | Changed(ref _rainBottom, Bottom) | Changed(ref _rainLeft, _capsuleLeft - originX) | Changed(ref _rainRight, _capsuleLeft + _capsuleWidth - originX))
            _rain.Rect = new System.Windows.Media.Media3D.Point4D(_rainLeft, _rainRight, _rainTop, _rainBottom);
        _rain.Box = new Point(layerWidth, WindowHeight);
    }
}
