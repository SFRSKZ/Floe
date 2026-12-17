using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Floe.App.Effects.Glass;
using Floe.App.Services;

namespace Floe.App.Windows;

// The Hi-Fi and Foil surfaces: one lit plate (DockPlate.hlsl) drawn over the glass, under the icons. The shader gets the light
// (it follows the cursor) and where every icon stands, so the bezels, shadows and the active icon's glow sit exactly under them.
public partial class DockWindow
{
    private readonly Rectangle _plateFx = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Fill = Brushes.White };
    private DockPlateEffect? _plateEffect;
    private readonly TranslateTransform _plateClipShift = new();

    private static bool IsLitPlate(DockSurface surface) => surface is DockSurface.HiFi or DockSurface.Foil;

    private bool LitPlateOn => IsLitPlate(GlassSettings.Surface) && !GlassSettings.Cyber && DockPlateEffect.IsAvailable;

    private void InitLitPlate()
    {
        // the clip is in the element's own space, which sits at originX on the layer
        _plateFx.Clip = new GeometryGroup { Children = { _shapeGeometry }, Transform = _plateClipShift };
        // right over the glass, under the rim and the icons
        var at = ShapeLayer.Children.IndexOf(_glass);
        ShapeLayer.Children.Insert(at < 0 ? ShapeLayer.Children.Count : at + 1, _plateFx);
    }

    /// <summary>The ink the widgets are written in on the lit plates: dark on bright aluminium and pearl; null keeps the usual white.</summary>
    // the amber dial sits behind the clock in the horizontal dock only
    private static bool HiFiDialOn => !DockSettings.Vertical;

    /// <summary>The clock's own ink: amber digits in Hi-Fi's backlit window.</summary>
    private static Color? DialInk() => !GlassSettings.Cyber && GlassSettings.Surface == DockSurface.HiFi && HiFiDialOn && DockPlateEffect.IsAvailable ? Color.FromRgb(0xFF, 0xB1, 0x2E) : null;

    private static Color? LitPlateInk() => GlassSettings.Cyber ? null : GlassSettings.Surface switch
    {
        DockSurface.HiFi => Color.FromRgb(0x15, 0x17, 0x1B),
        DockSurface.Foil => Color.FromRgb(0x24, 0x1A, 0x48),
        _ => null,
    };

    private void UpdateLitPlate()
    {
        UpdateRain();
        if (!LitPlateOn)
        {
            if (_plateFx.Visibility != Visibility.Collapsed)
            {
                _plateFx.Visibility = Visibility.Collapsed;
                _plateFx.Effect = null;
            }

            return;
        }

        _plateEffect ??= new DockPlateEffect();
        if (!ReferenceEquals(_plateFx.Effect, _plateEffect)) _plateFx.Effect = _plateEffect;
        _plateFx.Visibility = Visibility.Visible;

        // only the window itself: a taskbar bar is far wider than it, and an effect surface past the GPU's texture size is cut
        // on the taskbar the bar is wider than the window (the layer is drawn scaled down), so the surface follows the bar
        var originX = Math.Min(0, _capsuleLeft - 8);
        var layerWidth = Math.Max(1, Math.Max(_windowWidth, _capsuleLeft + _capsuleWidth + 8) - originX);
        if (Canvas.GetLeft(_plateFx) != originX)
        {
            Canvas.SetLeft(_plateFx, originX);
            _plateClipShift.X = -originX;
        }

        if (_plateFx.Width != layerWidth) _plateFx.Width = layerWidth;
        if (_plateFx.Height != WindowHeight) _plateFx.Height = WindowHeight;

        var bounds = _shapeGeometry.Bounds;
        var top = TaskbarOn && !bounds.IsEmpty ? bounds.Top : RestTop;
        _plateEffect.SetPlate(_capsuleLeft, _capsuleLeft + _capsuleWidth, top, Bottom, layerWidth, WindowHeight, IconBottom, IconBox);
        // the light hangs above the plate and follows the cursor along it
        _plateEffect.SetLight(_currentHoverX, top - 36, 70);
        if (GlassSettings.Surface == DockSurface.HiFi && HiFiDialOn)
        {
            var cl = Canvas.GetLeft(_clock);
            var ct = Canvas.GetTop(_clock);
            var ch = _clock.ActualHeight > 0 ? _clock.ActualHeight : 28;
            if (!double.IsNaN(cl) && !double.IsNaN(ct)) _plateEffect.SetDial(cl - 5, ct - 3, cl + ClockWidth + 1, ct + ch + 3);
            else _plateEffect.SetDial(0, 0, 0, 0);
        }
        else
        {
            _plateEffect.SetDial(0, 0, 0, 0);
        }

        _plateEffect.SetMode(GlassSettings.Surface == DockSurface.Foil, _activeIndex < DockPlateEffect.MaxIcons ? _activeIndex : -1, originX);
        for (var i = 0; i < DockPlateEffect.MaxIcons; i++)
        {
            if (i < _slots.Count)
            {
                var slot = _slots[i];
                _plateEffect.SetIcon(i, slot.Center + slot.Shift, slot.Scale.ScaleX);
            }
            else
            {
                _plateEffect.SetIcon(i, 0, 0);
            }
        }
    }
}
