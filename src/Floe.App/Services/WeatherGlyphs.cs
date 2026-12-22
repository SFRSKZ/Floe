using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Floe.App.Services;

/// <summary>
/// The glass dock's weather pictures: full shapes instead of one-dot outlines, so they hold up on clear glass over
/// any wallpaper: white clouds, a yellow sun and bolt, a cream moon, blue drops. Drawn on a 24 unit square, with a soft dark edge under them. Cached per picture, size, colour and DPI.
/// </summary>
internal static class WeatherGlyphs
{
    private enum Part { Moon, Cloud, Back, Sun, Drop, Snow, Bolt, Mist }

    /// <summary>Added to a condition after sunset; only the skies that show the sun have a night picture of their own.</summary>
    public const string Night = "_night";

    private const double Gap = 1.5;
    private static readonly Dictionary<(string, double, Color, double), BitmapSource> Cache = new();

    public static BitmapSource? Render(string condition, double sizeDip, Color color, double dpi)
    {
        var key = (condition, sizeDip, color, dpi);
        if (Cache.TryGetValue(key, out var cached)) return cached;
        var parts = Build(condition);
        if (parts is null) return null;

        int pixels = Math.Max(1, (int)Math.Round(sizeDip * dpi));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(pixels / 24.0, pixels / 24.0));
            dc.PushTransform(new ScaleTransform(.94, .94, 12, 12)); // room for the dark edge

            // the dark edge: wide and faint first, so white still reads over a bright wallpaper
            var all = new GeometryGroup { FillRule = FillRule.Nonzero };
            foreach (var (_, shape) in parts) all.Children.Add(shape);
            dc.PushTransform(new TranslateTransform(0, .35));
            foreach (var width in new[] { 3.2, 2.1, 1.1 })
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(0x18, 0, 0, 0)), width) { LineJoin = PenLineJoin.Round }, all);
            dc.Pop();

            foreach (var (part, shape) in parts) dc.DrawGeometry(new SolidColorBrush(Tone(part, color)), null, shape);
        }

        var target = new RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return Cache[key] = target;
    }

    private static Color Tone(Part part, Color color) => part switch
    {
        Part.Sun or Part.Bolt => Color.FromRgb(0xFF, 0xC8, 0x3D),
        Part.Moon => Color.FromRgb(0xFF, 0xE2, 0x9A),
        Part.Drop => Color.FromRgb(0x6E, 0xC6, 0xFF),
        Part.Back => Color.FromArgb((byte)(color.A * .62), color.R, color.G, color.B),
        _ => color,
    };

    private static List<(Part Part, Geometry Shape)>? Build(string condition)
    {
        var list = new List<(Part, Geometry)>();
        void Cloud(double x, double y, double s, Part part = Part.Cloud) =>
            list.Add((part, CloudShape(x, y, s, 0)));
        void Behind(Geometry front)
        {
            for (int i = 0; i < list.Count; i++) list[i] = (list[i].Item1, Cut(list[i].Item2, front));
        }

        switch (condition.ToLowerInvariant())
        {
            case "sunny":
                list.Add((Part.Sun, Sun(12, 12, 4.7, 7.3, 10.6, 2.2)));
                break;
            case "sunny_night":
                list.Add((Part.Moon, Moon(11.6, 12.4, 9.0)));
                break;
            case "mostly_sunny_night":
                list.Add((Part.Moon, Moon(9.6, 10, 7.8)));
                Behind(CloudShape(8.6, 9.6, .68, -Gap));
                Cloud(8.6, 9.6, .68);
                break;
            case "partly_cloudy_night":
                list.Add((Part.Moon, Moon(8.4, 8.6, 7.2)));
                Behind(CloudShape(2.4, 6.0, .88, -Gap));
                Cloud(2.4, 6.0, .88);
                break;
            case "mostly_sunny":
                list.Add((Part.Sun, Sun(10.2, 10.2, 4.3, 6.6, 9.4, 2.1)));
                Behind(CloudShape(8.6, 9.6, .68, -Gap));
                Cloud(8.6, 9.6, .68);
                break;
            case "partly_cloudy":
                list.Add((Part.Sun, Sun(15.6, 8.4, 3.9, 6.0, 8.2, 2.0)));
                Behind(CloudShape(-2.2, 5.6, .92, -Gap));
                Cloud(-2.2, 5.6, .92);
                break;
            case "overcast":
                Cloud(7.6, 1.2, .72, Part.Back);
                Behind(CloudShape(-2.2, 5.4, .92, -Gap));
                Cloud(-2.2, 5.4, .92);
                break;
            case "cloudy":
                Cloud(-1.3, .8, 1.05);
                break;
            case "fog":
                Cloud(.1, -2.8, .94);
                list.Add((Part.Mist, Bar(4.2, 16.6, 19.8, 16.6, 2.0)));
                list.Add((Part.Mist, Bar(7.2, 20.6, 16.8, 20.6, 2.0)));
                break;
            case "light_rain": Rain((9.6, 0, 3), (15.2, 0, 3)); break;
            case "rain": Rain((7.6, 0, 3.6), (12.4, 1.2, 3.6), (17.2, 0, 3.6)); break;
            case "heavy_rain": Rain((6.6, 0, 5.2), (10.5, 0, 5.2), (14.4, 0, 5.2), (18.3, 0, 5.2)); break;
            case "sleet":
                Rain((7.6, 0, 3.8), (17.6, 0, 3.8));
                list.Add((Part.Snow, Flake(12.2, 19.2)));
                break;
            case "light_snow": Snow((8.8, 18.6), (15.6, 18.6)); break;
            case "snow": Snow((6.4, 18.2), (12.2, 20.2), (18, 18.2)); break;
            case "heavy_snow":
                Snow((6.2, 17.9), (12.2, 20.4), (18.2, 17.9));
                foreach (var x in new[] { 7.4, 17.0 }) list.Add((Part.Snow, new EllipseGeometry(new Point(x, 22.2), 1.1, 1.1)));
                list.Add((Part.Snow, new EllipseGeometry(new Point(12.2, 16.2), 1.1, 1.1)));
                break;
            case "thunderstorm":
                var bolt = Geometry.Parse("M14.2,10.6 L8.2,17.6 L11.8,17.6 L10.0,23.2 L16.6,15.6 L12.8,15.6 Z");
                Cloud(.1, -3.2, .96);
                Behind(bolt.GetWidenedPathGeometry(new Pen(Brushes.Black, Gap * 2) { LineJoin = PenLineJoin.Round }));
                Behind(bolt);
                list.Add((Part.Bolt, bolt));
                break;
            default:
                return condition.EndsWith(Night, StringComparison.OrdinalIgnoreCase) ? Build(condition[..^Night.Length]) : null;
        }

        return list;

        void Rain(params (double X, double Y, double Length)[] drops)
        {
            Cloud(.1, -3.2, .96);
            foreach (var (x, y, length) in drops) list.Add((Part.Drop, Bar(x + .5, 16.2 + y, x + .5 - (length * .36), 16.2 + y + length, 2.0)));
        }

        void Snow(params (double X, double Y)[] flakes)
        {
            Cloud(.1, -3.2, .96);
            foreach (var (x, y) in flakes) list.Add((Part.Snow, Flake(x, y)));
        }
    }

    /// <summary>A cloud of three circles on a flat foot; inset draws it smaller (or, below zero, larger) all round.</summary>
    private static Geometry CloudShape(double x, double y, double s, double inset)
    {
        Geometry Circle(double cx, double cy, double r) => new EllipseGeometry(new Point(x + (cx * s), y + (cy * s)), (r * s) - inset, (r * s) - inset);
        var foot = new RectangleGeometry(new Rect(new Point(x + (7.4 * s), y + (10 * s)), new Point(x + (17.8 * s), y + (16.8 * s) - inset)));
        return Join(Join(Join(Circle(7.4, 12.6, 4.2), Circle(12.6, 9.4, 5.6)), Circle(17.8, 12.7, 4.1)), foot);
    }

    private static Geometry Sun(double x, double y, double r, double from, double to, double width)
    {
        Geometry sun = new EllipseGeometry(new Point(x, y), r, r);
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4, c = Math.Cos(a), s = Math.Sin(a), h = width / 2;
            sun = Join(sun, Bar(x + (c * (from + h)), y + (s * (from + h)), x + (c * (to - h)), y + (s * (to - h)), width));
        }

        return sun;
    }

    /// <summary>A crescent open to the upper right.</summary>
    private static Geometry Moon(double x, double y, double r) => Cut(
        new EllipseGeometry(new Point(x, y), r, r),
        new EllipseGeometry(new Point(x + (r * .50), y - (r * .38)), r * .80, r * .80));

    private static Geometry Flake(double x, double y)
    {
        Geometry flake = Bar(x, y - 1.9, x, y + 1.9, 1.25);
        foreach (var a in new[] { Math.PI / 6, -Math.PI / 6 })
            flake = Join(flake, Bar(x - (1.9 * Math.Cos(a)), y - (1.9 * Math.Sin(a)), x + (1.9 * Math.Cos(a)), y + (1.9 * Math.Sin(a)), 1.25));
        return flake;
    }

    private static Geometry Bar(double x1, double y1, double x2, double y2, double width) =>
        new LineGeometry(new Point(x1, y1), new Point(x2, y2)).GetWidenedPathGeometry(new Pen(Brushes.Black, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, .01, ToleranceType.Absolute);

    private static Geometry Join(Geometry a, Geometry b) => Geometry.Combine(a, b, GeometryCombineMode.Union, null, .01, ToleranceType.Absolute);

    private static Geometry Cut(Geometry a, Geometry b) => Geometry.Combine(a, b, GeometryCombineMode.Exclude, null, .01, ToleranceType.Absolute);
}
