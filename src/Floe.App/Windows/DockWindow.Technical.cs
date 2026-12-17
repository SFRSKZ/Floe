using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Floe.App.Services;

namespace Floe.App.Windows;

// The Technical plate: an anodised slab with a ruler scale along its top edge. The scale is a tiled drawing laid at
// the plate's resting top, so when the dock bulges under the cursor the plate rises past a fixed scale.
public partial class DockWindow
{
    private const double RulerHeight = 12;
    // a path in the layer's own coordinates, so the clip to the plate's outline lines up with the other layers
    private readonly Path _plateMarks = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly RectangleGeometry _plateRuler = new();

    private void InitPlateMarks()
    {
        var pen = new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 0x8A, 0x98, 0xA6)), 1);
        pen.Freeze();
        var dim = new Pen(new SolidColorBrush(Color.FromArgb(0x70, 0x5B, 0x68, 0x75)), 1);
        dim.Freeze();
        var group = new DrawingGroup();
        // one tile = five divisions: a long mark on the first, short marks on the rest
        group.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, 40, RulerHeight))));
        group.Children.Add(new GeometryDrawing(null, pen, new LineGeometry(new Point(.5, 0), new Point(.5, RulerHeight - 2))));
        for (var i = 1; i < 5; i++)
        {
            group.Children.Add(new GeometryDrawing(null, dim, new LineGeometry(new Point((i * 8) + .5, 0), new Point((i * 8) + .5, 5))));
        }
        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewbox = new Rect(0, 0, 40, RulerHeight),
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 40, RulerHeight),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        _plateMarks.Fill = brush;
        _plateMarks.Data = _plateRuler;
        _plateMarks.Clip = _shapeGeometry;
        ShapeLayer.Children.Add(_plateMarks);
    }

    private static readonly SolidColorBrush TechnicalOrange = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x5A, 0x1F)));
    private static readonly SolidColorBrush TechnicalTagBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x8A, 0x98, 0xA6)));

    private static SolidColorBrush Frozen(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }

    /// <summary>The Technical plate's per-icon marks: an index tag under each icon, the active one's tile orange.</summary>
    private void UpdatePlateTags()
    {
        var on = GlassSettings.Surface == DockSurface.Technical && !GlassSettings.Cyber;
        for (var i = 0; i < _slots.Count; i++)
        {
            var slot = _slots[i];
            var active = on && i == _activeIndex;
            if (slot.Plate is { } plate) plate.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            if (slot.Tag is { } tag)
            {
                tag.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
                tag.Foreground = active ? TechnicalOrange : TechnicalTagBrush;
            }
        }
    }

    private void UpdatePlateMarks()
    {
        var on = GlassSettings.Surface == DockSurface.Technical && !GlassSettings.Cyber;
        _plateMarks.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) return;
        const double inset = 16;
        // the taskbar bar has no bulge: its own top is the plate's top
        var bounds = _shapeGeometry.Bounds;
        var top = TaskbarOn && !bounds.IsEmpty ? bounds.Top : RestTop;
        _plateRuler.Rect = new Rect(_capsuleLeft + inset, top, Math.Max(0, _capsuleWidth - (2 * inset)), RulerHeight);
    }
}
