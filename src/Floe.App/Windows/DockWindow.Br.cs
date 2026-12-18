using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Floe.App.Services;

namespace Floe.App.Windows;

/// <summary>
/// The 2049 dock's body (Obsidian Ziggurat): a slab of matte black that rises in two steps over the clock, with fine
/// scanlines, a pale hairline along its top and an amber one along its foot. Drawn over the cyber plate in the BR profile only.
/// </summary>
public partial class DockWindow
{
    private const double BrStep = 8;
    private const double BrStepRun = 10;

    private readonly Path _brScan = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Path _brTop = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, StrokeThickness = 1 };
    private readonly Rectangle _brFoot = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Height = 1 };
    private readonly Path _brDots = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    // film dust and scratches (scanned textures) over the slab, and the amber airbrush glow along its foot
    private readonly Path _brDust = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Opacity = 0.4 };
    private readonly Path _brScratch = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Opacity = 0.2 };
    private readonly Rectangle _brGlow = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Height = 20, Opacity = 0.45 };
    private static DrawingBrush? _brScanBrush;
    private Floe.App.Effects.Glass.CrtEffect? _brCrt;

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ImageSource, ImageSource> BrightParts = new();

    /// <summary>
    /// The icon's brightest marks alone (the white splash of a tile, the white strokes of a logo), so light can leave them
    /// rather than the tile's own edge. Null when the icon is bright almost everywhere and has no mark to speak of.
    /// </summary>
    internal static ImageSource? BrightPart(ImageSource icon)
    {
        if (icon is not BitmapSource source) return null;
        if (BrightParts.TryGetValue(icon, out var known)) return known;

        var bgra = new System.Windows.Media.Imaging.FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
        var px = new byte[stride * h];
        bgra.CopyPixels(px, stride, 0);
        double max = 0;
        int opaque = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            if (px[i + 3] < 128) continue;
            opaque++;
            max = Math.Max(max, (0.114 * px[i]) + (0.587 * px[i + 1]) + (0.299 * px[i + 2]));
        }

        ImageSource? result = null;
        if (opaque > 0 && max > 150)
        {
            double cut = max * 0.86;
            int lit = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                double lum = (0.114 * px[i]) + (0.587 * px[i + 1]) + (0.299 * px[i + 2]);
                bool on = px[i + 3] >= 128 && lum >= cut;
                if (on) lit++;
                else { px[i] = px[i + 1] = px[i + 2] = px[i + 3] = 0; }
            }

            // a mostly bright icon has no mark to speak of: the caller falls back to the whole icon
            if (lit > 0 && lit < opaque * 0.45)
            {
                var marks = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, stride);
                marks.Freeze();
                result = marks;
            }
        }

        if (result is not null) BrightParts.Add(icon, result);
        return result;
    }

    internal static ImageBrush BrTexture(string name, double tileWidth, double tileHeight, bool tile)
    {
        var image = new System.Windows.Media.Imaging.BitmapImage(new Uri($"pack://application:,,,/{Floe.Core.Services.Product.Exe};component/Assets/Br/{name}"));
        var brush = new ImageBrush(image) { Stretch = Stretch.Fill };
        if (tile)
        {
            brush.TileMode = TileMode.Tile;
            brush.ViewportUnits = BrushMappingMode.Absolute;
            brush.Viewport = new Rect(0, 0, tileWidth, tileHeight);
        }

        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        brush.Freeze();
        return brush;
    }

    private static bool BrOn => GlassSettings.Cyber && Floe.Core.Services.Product.Br && !DockSettings.Vertical;

    private void InitBr()
    {
        // the 1982 dock is a Trinitron picture: one effect over everything on it
        if (Floe.Core.Services.Product.Br && Floe.App.Effects.Glass.CrtEffect.IsAvailable)
        {
            var crt = new Floe.App.Effects.Glass.CrtEffect();
            crt.Size(Stage.ActualWidth, Stage.ActualHeight);
            Stage.SizeChanged += (_, e) => crt.Size(e.NewSize.Width, e.NewSize.Height);
            // on the stage, not the root: the click effects are drawn over the icons, and the screen's pixels lie over them too
            Stage.Effect = crt;
            crt.Run(true);
            _brCrt = crt;
            // Degauss answers a click anywhere on the dock, empty glass included (an icon's own click plays it too; the pulse just restarts)
            Root.PreviewMouseLeftButtonDown += (_, _) =>
            {
                if (AuraSettings.CyberClick == CyberClickStyle.Degauss && AuraSettings.ClickEffect && !FxAsleep) crt.Degauss();
            };
        }

        _brScan.Data = _shapeGeometry;
        _brScan.Fill = BrScanBrush();
        ShapeLayer.Children.Add(_brScan);
        _brDust.Data = _brScratch.Data = _shapeGeometry;
        try
        {
            _brDust.Fill = BrTexture("BrDust.png", 640, 160, true);
            _brScratch.Fill = BrTexture("BrScratch.png", 800, 200, true);
            _brGlow.Fill = BrTexture("BrGlow.png", 0, 0, false);
        }
        catch
        {
            // a missing texture leaves the slab plain
        }

        ShapeLayer.Children.Add(_brDust);
        ShapeLayer.Children.Add(_brScratch);
        ShapeLayer.Children.Add(_brGlow);
        ShapeLayer.Children.Add(_brTop);
        ShapeLayer.Children.Add(_brFoot);
        ShapeLayer.Children.Add(_brDots);

        // the amber light along the foot swells and sinks in patches, drifting along the dock, instead of lying still
        _brGlowTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(70) };
        _brGlowTimer.Tick += (_, _) => WaveBrGlow();
        _brGlowTimer.Start();
    }

    private System.Windows.Threading.DispatcherTimer? _brGlowTimer;
    private readonly System.Diagnostics.Stopwatch _brGlowClock = System.Diagnostics.Stopwatch.StartNew();

    private void WaveBrGlow()
    {
        if (_brGlow.Visibility != Visibility.Visible || _brGlow.Width < 20) return;
        double t = _brGlowClock.Elapsed.TotalSeconds;
        double w = _brGlow.Width, h = _brGlow.Height;
        // thin strands side by side, each with its own height, like the hologram visualizer's filaments: a patch of them climbs
        // while the next sinks, and every strand also flickers on its own
        const double pitch = 4, bar = 3;
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            int index = 0;
            for (double x = 0; x < w; x += pitch, index++)
            {
                double own = (Math.Sin((t * (0.7 + (1.9 * Hash(index, 1)))) + (6.283 * Hash(index, 2))) + 1) / 2;
                double patch = 0.5 + (0.5 * Math.Sin((0.55 * t) + (x / 95))) * 0.6 + (0.4 * Math.Sin((0.9 * t) - (x / 41) + 2)) * 0.5;
                double level = Math.Clamp((0.10 + (0.55 * Math.Clamp(patch, 0, 1))) * (0.35 + (0.65 * own)) + (0.08 * Hash(index, 3)), 0.03, 1);
                double top = h - (h * level);
                context.BeginFigure(new Point(x, h), true, true);
                context.LineTo(new Point(x, top), false, false);
                context.LineTo(new Point(Math.Min(x + bar, w), top), false, false);
                context.LineTo(new Point(Math.Min(x + bar, w), h), false, false);
            }
        }

        geometry.Freeze();
        _brGlow.Clip = geometry;
    }

    private static double Hash(int i, int seed)
    {
        uint v = ((uint)i * 374761393u) + ((uint)seed * 668265263u);
        v = (v ^ (v >> 13)) * 1274126177u;
        v ^= v >> 16;
        return (v & 0xFFFFFF) / 16777215.0;
    }

    // 1 px of pale light every 3 px: the faint lines of a screen, 3 % strong
    internal static DrawingBrush BrScanBrush()
    {
        if (_brScanBrush is not null) return _brScanBrush;
        var line = new SolidColorBrush(Color.FromArgb(0x08, 0xFF, 0xFF, 0xFF));
        line.Freeze();
        var drawing = new GeometryDrawing(line, null, new RectangleGeometry(new Rect(0, 0, 3, 1)));
        drawing.Freeze();
        _brScanBrush = new DrawingBrush(drawing)
        {
            TileMode = TileMode.Tile,
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, 3, 3),
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 3, 3),
        };
        _brScanBrush.Freeze();
        return _brScanBrush;
    }

    /// <summary>The cyber plate for the Blade Runner dock: a flat black slab; true when it drew it.</summary>
    private bool BuildBrShape(double left, double top, double right, double bottom)
    {
        if (!BrOn)
        {
            _brScan.Visibility = _brTop.Visibility = _brFoot.Visibility = _brDots.Visibility = Visibility.Collapsed;
            _brDust.Visibility = _brScratch.Visibility = _brGlow.Visibility = Visibility.Collapsed;
            return false;
        }

        var figure = new PathFigure { IsClosed = true, IsFilled = true, StartPoint = new Point(left, top) };
        var points = new System.Collections.Generic.List<Point>();
        points.Add(new Point(right, top));
        points.Add(new Point(right, bottom));
        points.Add(new Point(left, bottom));
        figure.Segments.Add(new PolyLineSegment(points, true));
        _shapeGeometry.Figures.Clear();
        _shapeGeometry.Figures.Add(figure);

        var look = CyberLook.Current;
        var ink = look.Ink;
        _brTop.Stroke = new SolidColorBrush(Color.FromArgb(0x38, ink.R, ink.G, ink.B));
        _brTop.Data = new LineGeometry(new Point(left, top + .5), new Point(right, top + .5));
        _brFoot.Fill = new SolidColorBrush(Color.FromArgb(0xD8, look.Accent.R, look.Accent.G, look.Accent.B));
        Canvas.SetLeft(_brFoot, left);
        Canvas.SetTop(_brFoot, bottom - 1);
        _brFoot.Width = right - left;

        _brDots.Data = Geometry.Empty;
        Canvas.SetLeft(_brGlow, left);
        Canvas.SetTop(_brGlow, bottom - _brGlow.Height);
        _brGlow.Width = right - left;
        _brScan.Visibility = _brTop.Visibility = _brFoot.Visibility = _brDots.Visibility = Visibility.Visible;
        _brDust.Visibility = _brScratch.Visibility = _brGlow.Visibility = Visibility.Visible;
        return true;
    }
}
