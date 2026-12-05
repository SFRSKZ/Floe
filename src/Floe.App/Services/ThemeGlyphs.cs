using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Floe.Core.Services;

namespace Floe.App.Services;

/// <summary>Which set of glyphs and fonts a theme draws its dock details in.</summary>
internal enum GlyphFamily
{
    /// <summary>The glass dock's dot matrix (Cam), also the fallback for a key a set does not draw.</summary>
    Dots,

    /// <summary>Tron Legacy and Ares: cut-cornered light lines at 0 / 45 / 90 degrees, a hot core and a dark edge.</summary>
    Tron,

    /// <summary>Rohan, Gondor, Mordor, the Dwarves: solid shapes struck in the theme's metal, lit from above.</summary>
    Earth,
}

/// <summary>
/// The dock's small pictures (weather, media buttons, start, settings, show desktop) and its text faces, per theme
/// family. Each glyph is drawn on a 24-unit square as vector shapes and rasterised at the screen's own pixels, so it
/// stays crisp at any size; the colours come from <see cref="ThemePalette"/>. Cyber themes keep their own set.
/// </summary>
internal static class ThemeGlyphs
{
    private static readonly ConcurrentDictionary<(string, int, int, DockTheme, byte), BitmapSource?> Cache = new();

    public static GlyphFamily Family(DockTheme theme) => theme switch
    {
        DockTheme.TronLegacy or DockTheme.TronAres => GlyphFamily.Tron,
        DockTheme.Rohan or DockTheme.Gondor or DockTheme.Mordor or DockTheme.Dwarves => GlyphFamily.Earth,
        _ => GlyphFamily.Dots,
    };

    public static GlyphFamily Current => GlassSettings.Cyber ? GlyphFamily.Dots : Family(GlassSettings.Theme);

    private static readonly Uri FontBase = new($"pack://application:,,,/{Product.Exe};component/");
    private static FontFamily? _tron, _earth;

    /// <summary>The family's own face (Floe Tron: Orbitron with the Turkish letters; Floe Cormorant: Cormorant
    /// Garamond with lining figures), or null for the dock's default faces.</summary>
    public static FontFamily? Font(GlyphFamily family) => family switch
    {
        GlyphFamily.Tron => _tron ??= new FontFamily(FontBase, "./Assets/Fonts/#Floe Tron"),
        GlyphFamily.Earth => _earth ??= new FontFamily(FontBase, "./Assets/Fonts/#Floe Cormorant"),
        _ => null,
    };

    /// <summary>The theme's glyph for <paramref name="key"/>, or the dot-matrix one where the theme has no set.</summary>
    public static ImageSource? Render(string key, double sizeDip, Color color, double dpiScale) =>
        Render(key, sizeDip, color, dpiScale, GlassSettings.Cyber ? DockTheme.CyberHud : GlassSettings.Theme);

    public static ImageSource? Render(string key, double sizeDip, Color color, double dpiScale, DockTheme theme)
    {
        var family = Family(theme);
        if (family == GlyphFamily.Dots || !(sizeDip > 0) || !(dpiScale > 0)) return DotMatrixIcons.Render(key, sizeDip, color, dpiScale);
        var cacheKey = (key, (int)Math.Round(sizeDip * 8), (int)Math.Round(dpiScale * 100), theme, color.A);
        var drawn = Cache.GetOrAdd(cacheKey, _ => Draw(key, sizeDip, dpiScale, theme, family, color.A / 255.0));
        return drawn ?? DotMatrixIcons.Render(key, sizeDip, color, dpiScale);
    }

    private static BitmapSource? Draw(string key, double sizeDip, double dpiScale, DockTheme theme, GlyphFamily family, double alpha)
    {
        var layers = family == GlyphFamily.Tron ? TronShapes(key) : EarthShapes(key);
        if (layers is null) return null;
        int px = Math.Max(1, (int)Math.Ceiling(sizeDip * dpiScale));
        double unit = px / 24.0;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushOpacity(alpha);
            // drawn in the bitmap's own pixels: the line widths below are counted in them
            dc.PushTransform(new ScaleTransform(1 / dpiScale, 1 / dpiScale));
            if (family == GlyphFamily.Tron) PaintTron(dc, layers, unit, px, ThemePalette.For(theme));
            else PaintEarth(dc, layers, unit, px, Metal(theme));
            dc.Pop();
            dc.Pop();
        }

        var target = new RenderTargetBitmap(px, px, 96 * dpiScale, 96 * dpiScale, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    // A glyph is drawn as layers, back to front. A layer's mask (if any) clears the layers behind it, so a cloud in
    // front hides the sun behind instead of showing its lines through; Dim draws the layer fainter (a cloud further
    // back).
    private sealed record Layer(Geometry Shape, Geometry? Mask = null, bool Dim = false);

    // ---------------------------------------------------------------------------------------------------------------
    // Tron: light lines

    private static void PaintTron(DrawingContext dc, List<Layer> layers, double unit, int px, ThemePalette palette)
    {
        var scale = new ScaleTransform(unit, unit);
        // the line's width in pixels: never under two, so it keeps its core at the media buttons' 20 DIP
        double line = Math.Max(1.55 * unit, 2.2);
        double core = Math.Max(line * 0.38, 1.0);
        double edge = line + 2.0;
        var full = new RectangleGeometry(new Rect(0, 0, px, px));
        for (int i = 0; i < layers.Count; i++)
        {
            var shape = layers[i].Shape.Clone();
            shape.Transform = scale;
            // the layers in front take their masks out of this one, with a pixel of dark gap round them
            Geometry? clip = null;
            for (int j = i + 1; j < layers.Count; j++)
            {
                if (layers[j].Mask is not { } mask) continue;
                var m = mask.Clone();
                m.Transform = scale;
                var gap = m.GetWidenedPathGeometry(new Pen(Brushes.Black, edge + 1.5) { LineJoin = PenLineJoin.Miter });
                var cut = Geometry.Combine(m, gap, GeometryCombineMode.Union, null);
                clip = Geometry.Combine(clip ?? full, cut, GeometryCombineMode.Exclude, null);
            }

            if (clip is not null) dc.PushClip(clip);
            if (layers[i].Dim) dc.PushOpacity(0.55);
            var lineColor = palette.Line;
            dc.DrawGeometry(null, TronPen(Color.FromArgb(0xD8, 0x02, 0x04, 0x07), edge), shape);
            dc.DrawGeometry(null, TronPen(lineColor, line), shape);
            dc.DrawGeometry(null, TronPen(palette.Hot, core), shape);
            if (layers[i].Dim) dc.Pop();
            if (clip is not null) dc.Pop();
        }
    }

    private static Pen TronPen(Color color, double width)
    {
        var pen = new Pen(new SolidColorBrush(color), width)
        {
            LineJoin = PenLineJoin.Miter,
            MiterLimit = 2,
            StartLineCap = PenLineCap.Square,
            EndLineCap = PenLineCap.Square,
        };
        pen.Freeze();
        return pen;
    }

    // a cut-cornered cloud: every edge level, upright or at 45 degrees
    private static readonly Point[] TronCloudPoints =
    {
        new(3, 18), new(21, 18), new(21, 14), new(19, 12), new(16, 12), new(13, 9), new(10, 9), new(7, 12), new(5, 12), new(3, 14),
    };

    private static Geometry TronCloud(double dx, double dy, double s) => Poly(true, TronCloudPoints.Select(p => new Point(dx + (p.X * s), dy + (p.Y * s))).ToArray());

    private static Geometry TronSun(double cx, double cy, double s)
    {
        var group = new GeometryGroup();
        // an octagon: its sides run level, upright and at 45 degrees
        var ring = new Point[8];
        for (int k = 0; k < 8; k++)
        {
            double a = (22.5 + (45 * k)) * Math.PI / 180;
            double r = 4.7 / Math.Cos(22.5 * Math.PI / 180) * s;
            ring[k] = new Point(cx + (r * Math.Cos(a)), cy + (r * Math.Sin(a)));
        }

        group.Children.Add(Poly(true, ring));
        for (int k = 0; k < 8; k++)
        {
            double a = 45 * k * Math.PI / 180;
            double r0 = 7.2 * s, r1 = (k % 2 == 0 ? 9.8 : 9.0) * s;
            group.Children.Add(Poly(false, new Point(cx + (r0 * Math.Cos(a)), cy + (r0 * Math.Sin(a))), new Point(cx + (r1 * Math.Cos(a)), cy + (r1 * Math.Sin(a)))));
        }

        return group;
    }

    // a raindrop as a short slash at 45 degrees
    private static Geometry TronDrops(double length, params Point[] at)
    {
        var group = new GeometryGroup();
        foreach (var p in at) group.Children.Add(Poly(false, p, new Point(p.X - length, p.Y + length)));
        return group;
    }

    private static Geometry TronFlakes(double r, params Point[] at)
    {
        var group = new GeometryGroup();
        // a plus, as the glass set draws its snow: an eight-armed star closes into a blot at the dock's size
        foreach (var p in at)
        {
            group.Children.Add(Poly(false, new Point(p.X - r, p.Y), new Point(p.X + r, p.Y)));
            group.Children.Add(Poly(false, new Point(p.X, p.Y - r), new Point(p.X, p.Y + r)));
        }

        return group;
    }

    private static Geometry TronDiamonds(double r, params Point[] at)
    {
        var group = new GeometryGroup();
        foreach (var p in at) group.Children.Add(Poly(true, new Point(p.X, p.Y - r), new Point(p.X + r, p.Y), new Point(p.X, p.Y + r), new Point(p.X - r, p.Y)));
        return group;
    }

    // a box with its corners cut at 45 degrees (the ones named), Tron's own frame
    private static Geometry TronBox(double x0, double y0, double x1, double y1, double cut, bool tl = false, bool tr = false, bool br = false, bool bl = false)
    {
        var points = new List<Point>();
        if (tl) { points.Add(new Point(x0, y0 + cut)); points.Add(new Point(x0 + cut, y0)); } else points.Add(new Point(x0, y0));
        if (tr) { points.Add(new Point(x1 - cut, y0)); points.Add(new Point(x1, y0 + cut)); } else points.Add(new Point(x1, y0));
        if (br) { points.Add(new Point(x1, y1 - cut)); points.Add(new Point(x1 - cut, y1)); } else points.Add(new Point(x1, y1));
        if (bl) { points.Add(new Point(x0 + cut, y1)); points.Add(new Point(x0, y1 - cut)); } else points.Add(new Point(x0, y1));
        return Poly(true, points.ToArray());
    }

    // the cloud the rain and snow fall from: smaller, and high in the square
    private const double PrecipScale = 0.85, PrecipDx = 1.8, PrecipDy = -4.6;

    private static List<Layer>? TronShapes(string key)
    {
        Geometry G(params Geometry[] parts)
        {
            var group = new GeometryGroup();
            foreach (var part in parts) group.Children.Add(part);
            return group;
        }

        var high = TronCloud(PrecipDx, PrecipDy, PrecipScale);
        switch (key)
        {
            case "sunny":
                return new() { new Layer(TronSun(12, 12, 1)) };
            case "mostly_sunny":
            {
                var cloud = TronCloud(9.4, 10.2, 0.55);
                return new() { new Layer(TronSun(10, 10, 0.86)), new Layer(cloud, cloud) };
            }
            case "partly_cloudy":
            {
                var cloud = TronCloud(4.1, 5.6, 0.8);
                return new() { new Layer(TronSun(8.6, 8.6, 0.74)), new Layer(cloud, cloud) };
            }
            case "overcast":
            {
                var back = TronCloud(7.6, -2.6, 0.72);
                var front = TronCloud(-0.6, 4.4, 0.86);
                return new() { new Layer(back, Dim: true), new Layer(front, front) };
            }
            case "cloudy":
                return new() { new Layer(TronCloud(0, -1.5, 1)) };
            case "fog":
                return new()
                {
                    new Layer(G(
                        Poly(false, new(5, 6.5), new(19, 6.5)),
                        Poly(false, new(3, 10.5), new(11, 10.5)), Poly(false, new(14, 10.5), new(21, 10.5)),
                        Poly(false, new(6, 14.5), new(20, 14.5)),
                        Poly(false, new(4, 18.5), new(10, 18.5)), Poly(false, new(13, 18.5), new(18, 18.5)))),
                };
            case "light_rain":
                return new() { new Layer(G(high, TronDrops(2.2, new(10, 14.2), new(15.8, 15.6)))) };
            case "rain":
                return new() { new Layer(G(high, TronDrops(2.2, new(8.5, 14), new(13, 14), new(17.5, 14), new(10.8, 18.4), new(15.3, 18.4)))) };
            case "heavy_rain":
                return new() { new Layer(G(high, TronDrops(3.4, new(8, 13.6), new(12, 13.6), new(16, 13.6), new(20, 13.6), new(10.2, 18.6), new(14.2, 18.6), new(18.2, 18.6)))) };
            case "sleet":
                return new() { new Layer(G(high, TronDrops(2.2, new(9, 14), new(15.5, 17.5)), TronDiamonds(1.6, new(14.6, 14.8), new(9.6, 19.2)))) };
            case "light_snow":
                return new() { new Layer(G(high, TronFlakes(2.1, new(9.5, 15.2), new(15.5, 18.4)))) };
            case "snow":
                return new() { new Layer(G(high, TronFlakes(2.0, new(7.6, 14.8), new(16.4, 14.8), new(12, 19.2)))) };
            case "heavy_snow":
                return new() { new Layer(G(high, TronFlakes(1.5, new(6.8, 14.4), new(12, 14.4), new(17.2, 14.4), new(9.4, 19.4), new(14.6, 19.4)))) };
            case "thunderstorm":
                return new() { new Layer(G(high, Poly(false, new(14.5, 12.2), new(11, 15.7), new(14.5, 15.7), new(10.5, 19.7)))) };

            case "play":
                return new() { new Layer(Poly(true, new(7, 4), new(15, 12), new(7, 20))) };
            case "pause":
                return new() { new Layer(G(TronBox(6, 5, 10, 19, 1.4, tl: true, br: true), TronBox(14, 5, 18, 19, 1.4, tl: true, br: true))) };
            case "next":
                return new() { new Layer(G(Poly(true, new(4, 6), new(10, 12), new(4, 18)), Poly(true, new(10.5, 6), new(16.5, 12), new(10.5, 18)), Poly(false, new(19.5, 6), new(19.5, 18)))) };
            case "previous":
                return new() { new Layer(G(Poly(true, new(20, 6), new(14, 12), new(20, 18)), Poly(true, new(13.5, 6), new(7.5, 12), new(13.5, 18)), Poly(false, new(4.5, 6), new(4.5, 18)))) };
            case "settings":
                return new()
                {
                    new Layer(G(
                        Poly(false, new(3, 6.5), new(13, 6.5)), TronBox(13, 4.5, 17, 8.5, 1.2, tl: true, br: true), Poly(false, new(17, 6.5), new(21, 6.5)),
                        Poly(false, new(3, 12.5), new(6, 12.5)), TronBox(6, 10.5, 10, 14.5, 1.2, tl: true, br: true), Poly(false, new(10, 12.5), new(21, 12.5)),
                        Poly(false, new(3, 18.5), new(11, 18.5)), TronBox(11, 16.5, 15, 20.5, 1.2, tl: true, br: true), Poly(false, new(15, 18.5), new(21, 18.5)))),
                };
            case "chevron":
                return new() { new Layer(Poly(false, new(4.5, 15.5), new(12, 8), new(19.5, 15.5))) };
            case "desktop":
                return new()
                {
                    new Layer(G(
                        TronBox(3, 3, 10.4, 10.4, 2.2, tl: true), TronBox(13.6, 3, 21, 10.4, 2.2, tr: true),
                        TronBox(3, 13.6, 10.4, 21, 2.2, bl: true), TronBox(13.6, 13.6, 21, 21, 2.2, br: true))),
                };
            case "show-desktop":
            {
                var front = TronBox(9.5, 6.5, 19.5, 13.5, 1.6, tr: true);
                return new()
                {
                    new Layer(TronBox(4.5, 2.5, 14.5, 9.5, 1.6, tl: true)),
                    new Layer(G(front, Poly(false, new(9.5, 16.5), new(12, 19), new(14.5, 16.5))), front),
                };
            }
            case "show-desktop-base":
                return new() { new Layer(Poly(false, new(4.5, 21.5), new(19.5, 21.5))) };
            default:
                return null;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Middle-earth: struck metal

    private readonly record struct MetalTone(Color Light, Color Face, Color Shade);

    private static MetalTone Metal(DockTheme theme) => theme switch
    {
        DockTheme.Gondor => new(Color.FromRgb(0xFF, 0xFF, 0xFF), Color.FromRgb(0xC6, 0xD1, 0xE2), Color.FromRgb(0x46, 0x50, 0x63)),
        DockTheme.Mordor => new(Color.FromRgb(0xFF, 0xD8, 0x84), Color.FromRgb(0xF0, 0x6A, 0x1E), Color.FromRgb(0x58, 0x14, 0x05)),
        DockTheme.Dwarves => new(Color.FromRgb(0xFA, 0xD9, 0xAE), Color.FromRgb(0xC9, 0x86, 0x48), Color.FromRgb(0x55, 0x2E, 0x12)),
        _ => new(Color.FromRgb(0xFF, 0xF0, 0xC0), Color.FromRgb(0xE0, 0xAE, 0x45), Color.FromRgb(0x66, 0x45, 0x10)),
    };

    private static void PaintEarth(DrawingContext dc, List<Layer> layers, double unit, int px, MetalTone metal)
    {
        var scale = new ScaleTransform(unit, unit);
        // the relief: a pixel at the dock's sizes, a little more on the big preview
        double off = Math.Max(1.0, px * 0.035);
        var full = new RectangleGeometry(new Rect(0, 0, px, px));
        var face = new LinearGradientBrush(new GradientStopCollection
        {
            new(metal.Light, 0.0),
            new(metal.Face, 0.42),
            new(Mix(metal.Face, metal.Shade, 0.45), 1.0),
        }, 90);
        face.Freeze();
        var light = Freeze(new SolidColorBrush(Color.FromArgb(0xF0, metal.Light.R, metal.Light.G, metal.Light.B)));
        var shade = Freeze(new SolidColorBrush(Color.FromArgb(0xA0, metal.Shade.R, metal.Shade.G, metal.Shade.B)));
        var cast = Freeze(new SolidColorBrush(Color.FromArgb(0xD0, 0x03, 0x02, 0x01)));

        for (int i = 0; i < layers.Count; i++)
        {
            var shape = layers[i].Shape.Clone();
            shape.Transform = scale;
            var g = shape.GetFlattenedPathGeometry(0.05, ToleranceType.Absolute);
            Geometry? clip = null;
            for (int j = i + 1; j < layers.Count; j++)
            {
                if (layers[j].Mask is not { } mask) continue;
                var m = mask.Clone();
                m.Transform = scale;
                var cut = Geometry.Combine(m, m.GetWidenedPathGeometry(new Pen(Brushes.Black, 2.2 * off)), GeometryCombineMode.Union, null);
                clip = Geometry.Combine(clip ?? full, cut, GeometryCombineMode.Exclude, null);
            }

            if (clip is not null) dc.PushClip(clip);
            if (layers[i].Dim) dc.PushOpacity(0.62);
            // the cast shadow below, the metal face, then the lit top edge and the shaded lower edge
            dc.PushTransform(new TranslateTransform(0, off));
            dc.DrawGeometry(cast, null, g);
            dc.Pop();
            dc.DrawGeometry(face, null, g);
            var down = g.Clone();
            down.Transform = new TranslateTransform(0, off * 0.9);
            dc.DrawGeometry(light, null, Geometry.Combine(g, down, GeometryCombineMode.Exclude, null));
            var up = g.Clone();
            up.Transform = new TranslateTransform(0, -off * 0.9);
            dc.DrawGeometry(shade, null, Geometry.Combine(g, up, GeometryCombineMode.Exclude, null));
            if (layers[i].Dim) dc.Pop();
            if (clip is not null) dc.Pop();
        }
    }

    // a billowing cloud with a curl struck into it
    private static Geometry EarthCloud(double dx, double dy, double s)
    {
        Geometry body = new EllipseGeometry(new Point(7.6, 14.6), 3.4, 3.4);
        body = Geometry.Combine(body, new EllipseGeometry(new Point(12.4, 11.4), 4.6, 4.6), GeometryCombineMode.Union, null);
        body = Geometry.Combine(body, new EllipseGeometry(new Point(17.2, 14.2), 3.6, 3.6), GeometryCombineMode.Union, null);
        body = Geometry.Combine(body, new RectangleGeometry(new Rect(4.2, 14.4, 16.6, 3.6), 1.8, 1.8), GeometryCombineMode.Union, null);
        body = Geometry.Combine(body, Groove("M 10.1,13.8 C 9.7,11.7 11.4,10.1 13.2,10.6 C 14.7,11.1 14.7,12.9 13.4,13.3 C 12.4,13.6 11.8,12.6 12.4,12.0", 0.8), GeometryCombineMode.Exclude, null);
        body = Geometry.Combine(body, Groove("M 15.7,15.8 C 15.5,14.3 16.7,13.3 18.1,13.7", 0.75), GeometryCombineMode.Exclude, null);
        body = Geometry.Combine(body, Groove("M 6.0,15.9 C 6.1,14.8 7.0,14.0 8.1,14.1", 0.7), GeometryCombineMode.Exclude, null);
        return Placed(body, dx, dy, s);
    }

    private static Geometry EarthSun(double cx, double cy, double s)
    {
        Geometry sun = new EllipseGeometry(new Point(0, 0), 4.3, 4.3);
        // a ring struck round the disc, like a sun on a coin
        sun = Geometry.Combine(sun, new EllipseGeometry(new Point(0, 0), 2.9, 2.9).GetWidenedPathGeometry(new Pen(Brushes.Black, 0.6)), GeometryCombineMode.Exclude, null);
        for (int k = 0; k < 8; k++)
        {
            // a flame-shaped ray that leans as it rises; the long and short ones take turns
            var ray = Geometry.Parse("M -1.0,-5.5 C -1.2,-7.2 0.9,-7.8 0.2,-10.3 C 1.7,-8.5 1.5,-7.0 1.0,-5.5 Z").Clone();
            var group = new TransformGroup();
            if (k % 2 == 1) group.Children.Add(new ScaleTransform(0.86, 0.84));
            group.Children.Add(new RotateTransform(45 * k));
            ray.Transform = group;
            sun = Geometry.Combine(sun, ray, GeometryCombineMode.Union, null);
        }

        return Placed(sun, cx, cy, s);
    }

    private static Geometry EarthDrops(double s, params Point[] at)
    {
        Geometry drops = Geometry.Empty;
        foreach (var p in at)
        {
            var drop = Geometry.Parse("M 0,-2.0 C 0.45,-0.9 1.25,0.0 1.25,0.85 A 1.25,1.25 0 1 1 -1.25,0.85 C -1.25,0.0 -0.45,-0.9 0,-2.0 Z");
            drops = Geometry.Combine(drops, Placed(drop, p.X, p.Y, s), GeometryCombineMode.Union, null);
        }

        return drops;
    }

    // six plain arms: forks on them fill in to a blot at the dock's size
    private static Geometry EarthFlakes(double r, params Point[] at)
    {
        Geometry flakes = Geometry.Empty;
        foreach (var p in at)
        {
            var arms = new GeometryGroup();
            for (int k = 0; k < 6; k++)
            {
                double a = (60 * k - 90) * Math.PI / 180;
                var tip = new Point(p.X + (r * Math.Cos(a)), p.Y + (r * Math.Sin(a)));
                arms.Children.Add(Poly(false, p, tip));
            }

            var pen = new Pen(Brushes.Black, 0.85) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            flakes = Geometry.Combine(flakes, arms.GetWidenedPathGeometry(pen), GeometryCombineMode.Union, null);
        }

        return flakes;
    }

    private static Geometry EarthBolt() => Geometry.Parse("M 13.8,11.6 L 10.0,16.4 L 12.6,16.4 L 10.4,21.4 L 15.6,15.0 L 13.0,15.0 L 15.0,11.6 Z");

    private static Geometry Wave(double x0, double x1, double y, double width)
    {
        double q = (x1 - x0) / 4;
        var path = Geometry.Parse(FormattableString.Invariant(
            $"M {x0},{y} C {x0 + q},{y - 1.3} {x0 + q},{y - 1.3} {x0 + (2 * q)},{y} S {x1 - q},{y + 1.3} {x1},{y}"));
        return path.GetWidenedPathGeometry(new Pen(Brushes.Black, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
    }

    private static Geometry Rounded(double x0, double y0, double x1, double y1, double r) => new RectangleGeometry(new Rect(x0, y0, x1 - x0, y1 - y0), r, r);

    // a frame: the shape less its own inset, like a window's edge
    private static Geometry Frame(double x0, double y0, double x1, double y1, double wall, double r)
    {
        var outer = Rounded(x0, y0, x1, y1, r);
        var inner = Rounded(x0 + wall, y0 + wall + 1.2, x1 - wall, y1 - wall, Math.Max(0.2, r - wall));
        return Geometry.Combine(outer, inner, GeometryCombineMode.Exclude, null);
    }

    private static List<Layer>? EarthShapes(string key)
    {
        Geometry U(params Geometry[] parts)
        {
            Geometry all = Geometry.Empty;
            foreach (var part in parts) all = Geometry.Combine(all, part, GeometryCombineMode.Union, null);
            return all;
        }

        var high = EarthCloud(PrecipDx, PrecipDy + 0.4, PrecipScale);
        switch (key)
        {
            case "sunny":
                return new() { new Layer(EarthSun(12, 12, 1.08)) };
            case "mostly_sunny":
            {
                var cloud = EarthCloud(10.4, 10.6, 0.52);
                return new() { new Layer(EarthSun(10, 10, 0.9)), new Layer(cloud, cloud) };
            }
            case "partly_cloudy":
            {
                var cloud = EarthCloud(3.6, 5.4, 0.84);
                return new() { new Layer(EarthSun(8.4, 8.4, 0.74)), new Layer(cloud, cloud) };
            }
            case "overcast":
            {
                var back = EarthCloud(7.2, -2.8, 0.74);
                var front = EarthCloud(-0.8, 4.0, 0.88);
                return new() { new Layer(back, Dim: true), new Layer(front, front) };
            }
            case "cloudy":
                return new() { new Layer(EarthCloud(0, -1.4, 1.0)) };
            case "fog":
                return new() { new Layer(U(Wave(4.5, 19.5, 7, 1.7), Wave(3, 21, 12, 1.7), Wave(5.5, 18.5, 17, 1.7))) };
            case "light_rain":
                return new() { new Layer(U(high, EarthDrops(0.9, new(9.6, 16.4), new(15.4, 18.0)))) };
            case "rain":
                return new() { new Layer(U(high, EarthDrops(0.85, new(8.0, 15.8), new(12.4, 15.8), new(16.8, 15.8), new(10.2, 20.0), new(14.6, 20.0)))) };
            case "heavy_rain":
                return new() { new Layer(U(high, EarthDrops(0.78, new(6.6, 15.4), new(10.4, 15.4), new(14.2, 15.4), new(18.0, 15.4), new(8.5, 19.9), new(12.3, 19.9), new(16.1, 19.9)))) };
            case "sleet":
                return new() { new Layer(U(high, EarthDrops(0.85, new(8.8, 16.0), new(15.6, 19.4)), EarthFlakes(2.2, new(15.4, 15.6), new(9.2, 20.2)))) };
            case "light_snow":
                return new() { new Layer(U(high, EarthFlakes(2.5, new(9.4, 16.4), new(15.6, 19.0)))) };
            case "snow":
                return new() { new Layer(U(high, EarthFlakes(2.4, new(7.6, 15.8), new(16.4, 15.8), new(12.0, 20.0)))) };
            case "heavy_snow":
                return new() { new Layer(U(high, EarthFlakes(2.0, new(7.4, 15.4), new(16.6, 15.4), new(9.8, 20.0), new(14.2, 20.0)), EarthFlakes(1.6, new Point(12.0, 15.0)))) };
            case "thunderstorm":
                return new() { new Layer(U(high, EarthBolt())) };

            case "play":
            {
                return new() { new Layer(Geometry.Parse("M 7,4.2 L 19,12 L 7,19.8 Z")) };
            }
            case "pause":
                return new() { new Layer(U(Rounded(5.6, 4.4, 10.2, 19.6, 1.3), Rounded(13.8, 4.4, 18.4, 19.6, 1.3))) };
            case "next":
                return new() { new Layer(U(Geometry.Parse("M 3.6,5.8 L 11,12 L 3.6,18.2 Z"), Geometry.Parse("M 10.6,5.8 L 18,12 L 10.6,18.2 Z"), Rounded(18.4, 5.8, 20.6, 18.2, 0.8))) };
            case "previous":
                return new() { new Layer(U(Geometry.Parse("M 20.4,5.8 L 13,12 L 20.4,18.2 Z"), Geometry.Parse("M 13.4,5.8 L 6,12 L 13.4,18.2 Z"), Rounded(3.4, 5.8, 5.6, 18.2, 0.8))) };
            case "settings":
                return new()
                {
                    new Layer(U(
                        Rounded(3, 5.7, 21, 7.3, 0.8), new EllipseGeometry(new Point(15, 6.5), 2.5, 2.5),
                        Rounded(3, 11.7, 21, 13.3, 0.8), new EllipseGeometry(new Point(8, 12.5), 2.5, 2.5),
                        Rounded(3, 17.7, 21, 19.3, 0.8), new EllipseGeometry(new Point(13, 18.5), 2.5, 2.5))),
                };
            case "chevron":
                return new() { new Layer(Geometry.Parse("M 4.5,15.5 L 12,8 L 19.5,15.5").GetWidenedPathGeometry(new Pen(Brushes.Black, 2.1) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round })) };
            case "desktop":
            {
                Geometry Tile(double x, double y)
                {
                    var tile = Rounded(x, y, x + 8.6, y + 8.6, 1.6);
                    var inset = Rounded(x + 1.9, y + 1.9, x + 6.7, y + 6.7, 0.6).GetWidenedPathGeometry(new Pen(Brushes.Black, 0.6));
                    return Geometry.Combine(tile, inset, GeometryCombineMode.Exclude, null);
                }

                return new() { new Layer(U(Tile(2.6, 2.6), Tile(12.8, 2.6), Tile(2.6, 12.8), Tile(12.8, 12.8))) };
            }
            case "show-desktop":
            {
                var front = Frame(9.5, 6.5, 19.5, 13.8, 1.5, 1.2);
                var frontSolid = Rounded(9.5, 6.5, 19.5, 13.8, 1.2);
                var arrow = Geometry.Parse("M 9.4,16.4 L 12,19 L 14.6,16.4").GetWidenedPathGeometry(new Pen(Brushes.Black, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round });
                return new() { new Layer(Frame(4.5, 2.4, 14.5, 9.7, 1.5, 1.2)), new Layer(U(front, arrow), frontSolid) };
            }
            case "show-desktop-base":
                return new() { new Layer(Rounded(4.5, 20.8, 19.5, 22.4, 0.8)) };
            default:
                return null;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------

    private static Geometry Groove(string path, double width) =>
        Geometry.Parse(path).GetWidenedPathGeometry(new Pen(Brushes.Black, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

    private static Geometry Placed(Geometry g, double dx, double dy, double s)
    {
        var group = new TransformGroup();
        if (g.Transform is { } own && !own.Value.IsIdentity) group.Children.Add(own);
        group.Children.Add(new ScaleTransform(s, s));
        group.Children.Add(new TranslateTransform(dx, dy));
        var placed = g.Clone();
        placed.Transform = group;
        return placed.GetFlattenedPathGeometry(0.01, ToleranceType.Absolute);
    }

    private static Geometry Poly(bool closed, params Point[] points)
    {
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(points[0], closed, closed);
            ctx.PolyLineTo(points.Skip(1).ToList(), true, false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + ((b.R - a.R) * t)), (byte)(a.G + ((b.G - a.G) * t)), (byte)(a.B + ((b.B - a.B) * t)));

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
