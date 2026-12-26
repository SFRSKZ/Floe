using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Floe.App.Windows;

/// <summary>
/// An upright line on the dock. Snapped to pixels on both sides, as the window does it, lines of one width come out one
/// pixel thick here and two there; only the left side is snapped, so they all look the same.
/// </summary>
public sealed class DockLine : Shape
{
    private static readonly GuidelineSet LeftSide = Side();

    public DockLine() => SnapsToDevicePixels = false;

    /// <summary>How round the ends are; 0 is square.</summary>
    public double Radius { get; set; }

    protected override Geometry DefiningGeometry => new RectangleGeometry(new Rect(0, 0, Width, Height), Radius, Radius);

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushGuidelineSet(LeftSide);
        dc.DrawRoundedRectangle(Fill, null, new Rect(0, 0, Width, Height), Radius, Radius);
        dc.Pop();
    }

    private static GuidelineSet Side()
    {
        var side = new GuidelineSet(new[] { 0.0 }, Array.Empty<double>());
        side.Freeze();
        return side;
    }
}
