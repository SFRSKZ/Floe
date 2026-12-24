using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Floe.App.Services;

namespace Floe.App.Windows;

/// <summary>
/// The clock, the weather's icon and the buttons carry a soft glow or shadow each, a blur WPF works out again every time
/// the window is drawn, and rain or a moving desktop under the glass draws it 30 times a second. They are kept as
/// finished pictures instead, drawn at the size they stand on the screen; WPF redraws one only when something in it
/// changes. Only while the dock itself grows or shrinks are they live, so nothing is stretched.
/// </summary>
public partial class DockWindow
{
    // how far round a part its picture reaches, for the glow and the shadow
    private const double HeldReach = 20;

    private sealed record HeldPart(Panel Part, BitmapCache Cache, System.Windows.Shapes.Rectangle Frame);

    private readonly List<HeldPart> _heldParts = new();
    private readonly Grid _weatherIconHost = new();
    private double _heldScale;
    private bool _holdQueued;

    /// <summary>Called on every frame the dock draws; does something only when the dock's scale starts or stops moving.</summary>
    private void HoldParts()
    {
        bool still = Math.Abs(_dockScale - _targetDockScale) < .0001 && Math.Abs(_dockScaleVel) < .001;
        // the cyber themes play over these parts, and a side dock stands turned
        bool hold = still && !_glassPreview && !GlassSettings.Cyber && !DockSettings.Vertical && !NoFx.Contains("held");
        double scale = hold ? _dpi * _rootScale.ScaleX : 0;
        if (scale == _heldScale) return;
        _heldScale = scale;
        if (_heldParts.Count == 0)
        {
            foreach (var part in new Panel[] { _clock, _weatherIconHost, _quickSettings, _showDesktop, _start, _tray }) AddHeld(part);
            foreach (Panel button in _mediaButtons.Children) AddHeld(button);
        }

        foreach (var held in _heldParts)
        {
            if (hold)
            {
                double at = _mediaButtons.Children.Contains(held.Part) ? scale * _mediaButtonsScale.ScaleX : scale;
                held.Cache.RenderAtScale = at;
                Frame(held, at);
            }

            held.Part.CacheMode = hold ? held.Cache : null;
        }
    }

    // placed without the dock moving (start-up, another theme or monitor): the pictures follow once the layout is done
    private void HoldPartsSoon()
    {
        if (_renderingHooked || _holdQueued) return;
        _holdQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _holdQueued = false;
            if (IsLoaded) HoldParts();
        });
    }

    private void AddHeld(Panel part)
    {
        var frame = new System.Windows.Shapes.Rectangle { Fill = Brushes.Transparent, IsHitTestVisible = false };
        part.Children.Insert(0, frame);
        _heldParts.Add(new HeldPart(part, new BitmapCache { SnapsToDevicePixels = true }, frame));
    }

    // A picture starts where the furthest thing in it does, a glow's edge at any fraction of a pixel, and everything in it
    // is off by that. An unseen frame round it, a whole number of pixels out, puts it right. It takes no room in the layout.
    private static void Frame(HeldPart held, double scale)
    {
        double reach = Math.Ceiling(HeldReach * scale) / scale;
        if (held.Part is StackPanel)
        {
            // the clock: a row of no height that reaches out over the ones below
            double height = held.Part.ActualHeight + (2 * reach);
            held.Frame.Height = height;
            held.Frame.Margin = new Thickness(-reach, -reach, -reach, reach - height);
        }
        else
        {
            held.Frame.Margin = new Thickness(-reach);
        }
    }
}
