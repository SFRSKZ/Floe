using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Floe.App.Effects.ActiveIcon;

/// <summary>
/// The White Tree's falling leaves for the F12 study (Gondor's active icon), drawn as vectors and baked into an atlas:
/// a long narrow leaf seen from above (dark green-silver), the same leaf from below (silver-white), and a small white
/// five-petalled blossom. Each is drawn again at half, a quarter and an eighth of the size, so the shader can pick the
/// level that fits the pixel and the veins never shimmer: the sizes are hand-made mip levels, filtered by WPF's own
/// anti-aliasing at each one.
/// Layout (768 x 256): level L has cells of 256/2^L x 128/2^L at y = 256 (1 - 2^-L); cell s (0 leaf top, 1 leaf
/// underside, 2 blossom) at x = s * cell width. The leaf runs along x, stalk on the left.
/// </summary>
internal static class LeafAtlas
{
    public const int Width = 768;
    public const int Height = 256;
    private const int Levels = 4;

    private static readonly Lazy<BitmapSource> Baked = new(Bake);
    private static ImageBrush? _brush;

    public static BitmapSource Atlas => Baked.Value;

    /// <summary>The atlas as a frozen brush for the effect's third sampler.</summary>
    public static ImageBrush Brush
    {
        get
        {
            if (_brush is null)
            {
                _brush = new ImageBrush(Atlas) { Stretch = Stretch.Fill };
                _brush.Freeze();
            }

            return _brush;
        }
    }

    private static BitmapSource Bake()
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            for (int level = 0; level < Levels; level++)
            {
                double w = 256.0 / (1 << level);
                double y = Height * (1.0 - Math.Pow(2, -level));
                DrawLeaf(dc, new Rect(0, y, w, w / 2), underside: false, level);
                DrawLeaf(dc, new Rect(w, y, w, w / 2), underside: true, level);
                DrawBlossom(dc, new Rect(2 * w, y, w, w / 2));
            }
        }

        var target = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    private static Color C(long argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    private static Pen PenOf(long argb, double width)
    {
        var pen = new Pen(new SolidColorBrush(C(argb)), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
    }

    // ---- the leaf ----------------------------------------------------------------------------------------------

    // s runs along the blade from its base (0) to the tip (1)
    private static double BladeX(Rect r, double s) => r.X + r.Width * (0.105 + 0.865 * s);

    // the midrib arches a little, so the leaf is not ruler-straight
    private static double MidY(Rect r, double s) => r.Y + r.Height * 0.5 - r.Width * 0.022 * 4 * s * (1 - s);

    // lanceolate: widest about two fifths along, a long drawn-out point, fine forward-leaning teeth past the base
    private static double HalfWidth(Rect r, double s, bool upper)
    {
        double body = Math.Pow(Math.Max(0, Math.Sin(Math.PI * Math.Pow(s, 0.78))), 0.82);
        double teeth = s > 0.14 && s < 0.96 ? 1 - 0.045 * (1 - (s * 27 % 1.0)) : 1;
        return r.Width * 0.128 * body * teeth * (upper ? 1.0 : 0.93);
    }

    private static Point Edge(Rect r, double s, bool upper, double share = 1.0)
    {
        double hw = HalfWidth(r, s, upper) * share;
        return new Point(BladeX(r, s), MidY(r, s) + (upper ? -hw : hw));
    }

    private static Geometry Blade(Rect r)
    {
        const int n = 150;
        var figure = new PathFigure { StartPoint = new Point(BladeX(r, 0), MidY(r, 0)), IsClosed = true, IsFilled = true };
        var points = new PointCollection();
        for (int i = 1; i <= n; i++) points.Add(Edge(r, i / (double)n, true));
        for (int i = n - 1; i >= 1; i--) points.Add(Edge(r, i / (double)n, false));
        figure.Segments.Add(new PolyLineSegment(points, true));
        var geometry = new PathGeometry(new[] { figure });
        geometry.Freeze();
        return geometry;
    }

    // a tapering band along the midrib, from the stalk's end to the tip
    private static Geometry Midrib(Rect r, double baseWidth, double offset)
    {
        const int n = 60;
        var figure = new PathFigure { IsClosed = true, IsFilled = true };
        var points = new PointCollection();
        for (int i = 0; i <= n; i++)
        {
            double s = i / (double)n * 0.97;
            double hw = r.Width * baseWidth * (1 - 0.85 * s) * 0.5;
            points.Add(new Point(BladeX(r, s), MidY(r, s) + offset - hw));
        }

        for (int i = n; i >= 0; i--)
        {
            double s = i / (double)n * 0.97;
            double hw = r.Width * baseWidth * (1 - 0.85 * s) * 0.5;
            points.Add(new Point(BladeX(r, s), MidY(r, s) + offset + hw));
        }

        figure.StartPoint = points[0];
        points.RemoveAt(0);
        figure.Segments.Add(new PolyLineSegment(points, true));
        var geometry = new PathGeometry(new[] { figure });
        geometry.Freeze();
        return geometry;
    }

    // the side veins leave the midrib leaning toward the tip and bend round to run along the edge
    private static Geometry SideVeins(Rect r, double offset, int count)
    {
        var group = new PathGeometry();
        for (int k = 0; k < count; k++)
        {
            double s0 = 0.05 + (k * 0.88 / count);
            foreach (bool upper in new[] { true, false })
            {
                double s1 = Math.Min(s0 + 0.13, 0.97);
                double s2 = Math.Min(s1 + 0.07, 0.985);
                var start = new Point(BladeX(r, s0), MidY(r, s0) + offset);
                var bend = Edge(r, s0 + 0.035, upper, 0.55);
                var reach = Edge(r, s1, upper, 0.82);
                var along = Edge(r, s2, upper, 0.86);
                var figure = new PathFigure { StartPoint = start, IsClosed = false, IsFilled = false };
                figure.Segments.Add(new QuadraticBezierSegment(new Point(bend.X, bend.Y + offset), new Point(reach.X, reach.Y + offset), true));
                figure.Segments.Add(new QuadraticBezierSegment(
                    new Point((reach.X + along.X) / 2, Edge(r, (s1 + s2) / 2, upper, 0.9).Y + offset), new Point(along.X, along.Y + offset), true));
                group.Figures.Add(figure);
            }
        }

        group.Freeze();
        return group;
    }

    // the fine net between the side veins: short crooked strokes, the same at every level
    private static Geometry Reticulum(Rect r)
    {
        var random = new Random(41);
        var group = new PathGeometry();
        for (int i = 0; i < 90; i++)
        {
            double s = 0.08 + random.NextDouble() * 0.82;
            bool upper = random.NextDouble() < 0.5;
            double share = 0.15 + random.NextDouble() * 0.7;
            var a = Edge(r, s, upper, share);
            double len = r.Width * (0.018 + random.NextDouble() * 0.02);
            double angle = (random.NextDouble() - 0.5) * 2.4;
            var mid = new Point(a.X + Math.Cos(angle) * len * 0.5 + (random.NextDouble() - 0.5) * len * 0.3, a.Y + Math.Sin(angle) * len * 0.5);
            var b = new Point(a.X + Math.Cos(angle + 0.6) * len, a.Y + Math.Sin(angle + 0.6) * len);
            var figure = new PathFigure { StartPoint = a, IsClosed = false, IsFilled = false };
            figure.Segments.Add(new PolyLineSegment(new[] { mid, b }, true));
            group.Figures.Add(figure);
        }

        group.Freeze();
        return group;
    }

    private static void DrawLeaf(DrawingContext dc, Rect r, bool underside, int level)
    {
        double w = r.Width;
        // the small levels are what the dock shows: fewer veins, and none thinner than most of a pixel, so the
        // leaf keeps its drawing when it is twenty pixels long instead of washing out to a flat shape
        double Px(double share, double least) => Math.Max(w * share, least);
        int veins = level >= 2 ? 7 : 12;
        var blade = Blade(r);

        // the stalk: a short curved twig into the blade
        var stalk = new StreamGeometry();
        using (var g = stalk.Open())
        {
            g.BeginFigure(new Point(r.X + w * 0.02, MidY(r, 0) + w * 0.018), false, false);
            g.QuadraticBezierTo(new Point(r.X + w * 0.06, MidY(r, 0) + w * 0.012), new Point(BladeX(r, 0.02), MidY(r, 0.02)), true, true);
        }

        stalk.Freeze();
        dc.DrawGeometry(null, PenOf(underside ? 0xFF8E9A86 : 0xFF3F4F3A, w * 0.016), stalk);
        dc.DrawGeometry(null, PenOf(underside ? 0x90DCE4D8 : 0x6080967C, w * 0.005), stalk);

        // the face: deep green-silver above, pale silver beneath, darker into the base
        var fill = underside
            ? new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(C(0xFFA9BCB3), 0.0), new GradientStop(C(0xFFD4E0DA), 0.22),
                new GradientStop(C(0xFFE6EEEA), 0.6), new GradientStop(C(0xFFD9E3DE), 1.0),
            }, new Point(0, 0.5), new Point(1, 0.5))
            : new LinearGradientBrush(new GradientStopCollection
            {
                new GradientStop(C(0xFF1C3830), 0.0), new GradientStop(C(0xFF27493D), 0.25),
                new GradientStop(C(0xFF325747), 0.65), new GradientStop(C(0xFF2C4F42), 1.0),
            }, new Point(0, 0.5), new Point(1, 0.5));
        dc.DrawGeometry(Frozen(fill), null, blade);

        dc.PushClip(blade);
        // folded a little along the midrib: one half catches the light, the other falls into shade
        var top = new Rect(r.X, r.Y, w, MidY(r, 0.45) - r.Y);
        var bottom = new Rect(r.X, MidY(r, 0.45), w, r.Bottom - MidY(r, 0.45));
        dc.DrawRectangle(Frozen(new LinearGradientBrush(C(underside ? 0x00FFFFFFu : 0x00FFFFFFu), C(underside ? 0x50FFFFFFu : 0x2EBFE6D8u), 90)), null, top);
        dc.DrawRectangle(Frozen(new LinearGradientBrush(C(underside ? 0x26405048u : 0x40000000u), C(0x00000000), 90)), null, bottom);

        // the fine vein net, then the side veins: raised, so each is a lit line over a thin shadow
        if (level <= 1) dc.DrawGeometry(null, PenOf(underside ? 0x40809088 : 0x30A0C8B4, w * 0.0026), Reticulum(r));
        dc.DrawGeometry(null, PenOf(underside ? 0x70788A82 : 0x60101E18, Px(0.0058, 0.9)), SideVeins(r, Px(0.0028, 0.45), veins));
        dc.DrawGeometry(null, PenOf(underside ? 0xC0F8FCFA : 0x7894BCA8, Px(0.0036, 0.7)), SideVeins(r, 0, veins));

        // a silvery bloom of fine hairs underneath: tiny pale flecks
        if (underside && level <= 1)
        {
            var random = new Random(7);
            var fleck = Frozen(new SolidColorBrush(C(0x55FFFFFF)));
            for (int i = 0; i < 220; i++)
            {
                double s = random.NextDouble();
                var at = Edge(r, s, random.NextDouble() < 0.5, random.NextDouble());
                dc.DrawEllipse(fleck, null, at, w * 0.0035, w * 0.0035);
            }
        }

        // the midrib, raised and lit along its top
        dc.DrawGeometry(Frozen(new SolidColorBrush(C(underside ? 0x80708079u : 0x900C1A14u))), null, Midrib(r, Px(0.017, 1.6) / w, Px(0.004, 0.6)));
        dc.DrawGeometry(Frozen(new LinearGradientBrush(C(underside ? 0xFFF6FAF8u : 0xFFA6C8B6u), C(underside ? 0xFFD2DDD8u : 0xFF6E9483u), 0)), null, Midrib(r, Px(0.013, 1.2) / w, 0));
        dc.Pop();

        // a crisp edge: dark above, a pale rim below
        dc.DrawGeometry(null, PenOf(underside ? 0xC08FA39A : 0xE0122620, Px(0.0065, 0.8)), blade);
        if (!underside) dc.DrawGeometry(null, PenOf(0x4098C4B0, w * 0.0025), blade);
    }

    // ---- the blossom -------------------------------------------------------------------------------------------

    private static void DrawBlossom(DrawingContext dc, Rect cell)
    {
        // a square in the middle of the 2:1 cell
        double h = cell.Height;
        var centre = new Point(cell.X + cell.Width / 2, cell.Y + h / 2);
        double radius = 0.46 * h;

        var petal = new StreamGeometry();
        using (var g = petal.Open())
        {
            // obovate, narrow at the heart, broad and softly notched at the tip; drawn along +x
            double R = radius;
            g.BeginFigure(new Point(0.07 * R, 0), true, true);
            g.BezierTo(new Point(0.3 * R, -0.2 * R), new Point(0.82 * R, -0.5 * R), new Point(0.98 * R, -0.13 * R), true, true);
            g.QuadraticBezierTo(new Point(1.01 * R, -0.03 * R), new Point(0.93 * R, 0), true, true);
            g.QuadraticBezierTo(new Point(1.01 * R, 0.03 * R), new Point(0.98 * R, 0.13 * R), true, true);
            g.BezierTo(new Point(0.82 * R, 0.5 * R), new Point(0.3 * R, 0.2 * R), new Point(0.07 * R, 0), true, true);
        }

        petal.Freeze();
        var petalFill = Frozen(new LinearGradientBrush(new GradientStopCollection
        {
            new GradientStop(C(0xFFC2D2C2), 0.0), new GradientStop(C(0xFFEDF3EF), 0.3),
            new GradientStop(C(0xFFFBFDFC), 0.75), new GradientStop(C(0xFFF2F6F4), 1.0),
        }, new Point(0, 0.5), new Point(1, 0.5)) { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(radius, 0) });
        var shadow = Frozen(new SolidColorBrush(C(0x50607068)));
        var edge = PenOf(0xB0A9B8B1, h * 0.008);
        var vein = PenOf(0x60AEBDB6, h * 0.006);

        var veins = new StreamGeometry();
        using (var g = veins.Open())
        {
            foreach (double side in new[] { -0.16, -0.07, 0.0, 0.07, 0.16 })
            {
                g.BeginFigure(new Point(0.12 * radius, 0), false, false);
                g.QuadraticBezierTo(new Point(0.5 * radius, side * radius), new Point(0.86 * radius, side * 2.1 * radius), true, true);
            }
        }

        veins.Freeze();

        for (int k = 0; k < 5; k++)
        {
            double angle = -90 + (72 * k) + 8;
            // a thin shadow first, where this petal lies over the one before it
            dc.PushTransform(new TranslateTransform(centre.X, centre.Y));
            dc.PushTransform(new RotateTransform(angle - 4));
            dc.DrawGeometry(shadow, null, petal);
            dc.Pop();
            dc.PushTransform(new RotateTransform(angle));
            dc.DrawGeometry(petalFill, edge, petal);
            dc.DrawGeometry(null, vein, veins);
            dc.Pop();
            dc.Pop();
        }

        // the heart: a green-gold disc and a ring of stamens with golden anthers
        dc.DrawEllipse(Frozen(new RadialGradientBrush(C(0xFFC4CF6A), C(0xFF7C8E36))), PenOf(0x80506020, h * 0.006), centre, radius * 0.13, radius * 0.13);
        var filament = PenOf(0xFFEEF2E2, h * 0.007);
        var anther = Frozen(new RadialGradientBrush(C(0xFFF2D35A), C(0xFFC9981F)));
        var antherEdge = PenOf(0xC0876414, h * 0.004);
        for (int k = 0; k < 16; k++)
        {
            double a = (k * 22.5 + 5) * Math.PI / 180;
            double reach = radius * (k % 2 == 0 ? 0.36 : 0.29);
            var from = new Point(centre.X + Math.Cos(a) * radius * 0.1, centre.Y + Math.Sin(a) * radius * 0.1);
            var to = new Point(centre.X + Math.Cos(a) * reach, centre.Y + Math.Sin(a) * reach);
            dc.DrawLine(filament, from, to);
            dc.DrawEllipse(anther, antherEdge, to, h * 0.026, h * 0.026);
        }
    }
}
