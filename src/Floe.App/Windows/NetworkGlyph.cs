using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Floe.App.Services;

namespace Floe.App.Windows;

public enum NetworkGlyphStyle
{
    Glass,
    Cyber,
    Br,
}

/// <summary>
/// The network as one live line: a wave as tall as the signal on Wi-Fi, a taut cable with a burst running to its plug
/// on Ethernet, two loose ends when the link is gone. Drawn on an 80 x 48 board, scaled to the element.
/// </summary>
public sealed class NetworkGlyph : FrameworkElement
{
    private const double BoardWidth = 80, BoardHeight = 48, Middle = 26;
    private static readonly double[] Heights = { 0, 4, 10, 14, 18 };

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Render);
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Dictionary<(Color, double, bool), Pen> _pens = new();
    private NetworkState _state = new(NetworkLink.Ethernet, true, true);
    private NetworkGlyphStyle _style;
    private Color _ink = Colors.White, _alert = Colors.Orange, _wave = Colors.White, _body = Colors.Black;

    public NetworkGlyph(double width)
    {
        Width = width;
        Height = width * BoardHeight / BoardWidth;
        IsHitTestVisible = false;
        _timer.Tick += (_, _) => Tick();
        Loaded += (_, _) => UpdateMotion();
        Unloaded += (_, _) => _timer.Stop();
        IsVisibleChanged += (_, _) => UpdateMotion();
    }

    /// <summary>Asked on every tick: false while nobody can see the dock.</summary>
    public Func<bool>? Awake { get; set; }

    /// <summary>A still at this second, for the preview renders; null runs.</summary>
    public double? Still { get; set; }

    public NetworkState State
    {
        get => _state;
        set
        {
            _state = value;
            UpdateMotion();
            InvalidateVisual();
        }
    }

    public void Paint(NetworkGlyphStyle style, Color ink, Color alert, Color wave, Color body)
    {
        (_style, _ink, _alert, _wave, _body) = (style, ink, alert, wave, body);
        _pens.Clear();
        InvalidateVisual();
    }

    // a link that is down on Wi-Fi, or a cable without internet, is a still picture
    private bool Moves => _state.Link == NetworkLink.Wifi ? _state.Connected : _state.Online || !_state.Connected;

    private void UpdateMotion()
    {
        if (Still is not null || !IsLoaded || !IsVisible || !Moves)
        {
            _timer.Stop();
            return;
        }
        _timer.Interval = TimeSpan.FromMilliseconds(50);
        _timer.Start();
    }

    private void Tick()
    {
        if (Awake?.Invoke() == false || !Performance.AmbientMotion)
        {
            // asleep: look again now and then, draw nothing
            _timer.Interval = TimeSpan.FromMilliseconds(500);
            return;
        }
        _timer.Interval = TimeSpan.FromSeconds(1 / Math.Clamp(Performance.AmbientFps, 5, 24));
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var t = Still ?? _clock.Elapsed.TotalSeconds;
        dc.PushTransform(new ScaleTransform(ActualWidth / BoardWidth, ActualHeight / BoardHeight));
        if (_state.Link == NetworkLink.Wifi) DrawWifi(dc, t);
        else DrawCable(dc, t);
        dc.Pop();
    }

    private void DrawWifi(DrawingContext dc, double t)
    {
        if (!_state.Connected)
        {
            dc.PushOpacity(.55);
            Stroke(dc, Line(3, 27), _ink, 2.6);
            Stroke(dc, Line(53, 77), _ink, 2.6);
            dc.Pop();
            Cross(dc, 40);
            return;
        }

        var height = Heights[Math.Clamp(_state.Signal, 1, 4)];
        if (!_state.Online)
        {
            dc.PushOpacity(.5);
            dc.PushTransform(new ScaleTransform(.82, 1));
        }
        switch (_style)
        {
            case NetworkGlyphStyle.Br:
                dc.PushOpacity(.35);
                dc.DrawLine(Pen(_ink, .8), new Point(3, Middle), new Point(77, Middle));
                for (var x = 8; x < 76; x += 8) dc.DrawLine(Pen(_ink, .8), new Point(x, Middle - 1.5), new Point(x, Middle + 1.5));
                dc.Pop();
                Stroke(dc, Curve(2, 78, 1, x => Wave(x, t * 2.6, 9.5, height)), _wave, 2.6);
                break;
            case NetworkGlyphStyle.Cyber:
                double Step(double x) => Middle - Snap(height * 1.05 * Math.Sin(((x - 2) * Math.PI / 12) - (Math.Floor(t * 7) * .42)) * Math.Min(1, Envelope(x) * 1.5));
                Ghosted(dc, Stairs(2, 78, Step));
                break;
            default:
                Stroke(dc, Curve(2, 78, 1.5, x => Wave(x, (t * 1.05) - 3.8, 20, height * .5)), Color.FromRgb(0xC9, 0xA8, 0xFF), 2, .75);
                Stroke(dc, Curve(2, 78, 1.5, x => Wave(x, (t * 1.4) - 1.9, 14, height * .72)), Color.FromRgb(0x7F, 0xD0, 0xFF), 2.2, .9);
                Stroke(dc, Curve(2, 78, 1.5, x => Wave(x, t * 1.9, 17, height * .95)), _ink, 2.8);
                break;
        }
        if (_state.Online) return;
        dc.Pop();
        dc.Pop();
        Bang(dc, 73, _alert);
    }

    private void DrawCable(DrawingContext dc, double t)
    {
        bool cyber = _style == NetworkGlyphStyle.Cyber;
        if (!_state.Connected)
        {
            if (cyber)
            {
                var jump = Snap(9 * Math.Sin(Math.Floor(t * 6) * 1.7));
                Ghosted(dc, Stairs(0, 20, x => Middle + (x > 9 ? jump : 0)));
            }
            else
            {
                // the loose end shivers, in bursts
                var shake = Math.Sin(t * 2.3) > .2 ? 4.0 : .6;
                Stroke(dc, Curve(0, 20, 1, x => Middle + (Math.Pow(x / 20, 3) * (3 + (shake * Math.Sin((t * 17) + (x * .9)))))), _ink, 2.6);
            }
            dc.PushOpacity(.6);
            Stroke(dc, Line(42, 50), _ink, cyber ? 3.6 : 2.6);
            Plug(dc, _ink);
            Contacts(dc);
            dc.Pop();
            Cross(dc, 31);
            return;
        }

        if (!_state.Online)
        {
            dc.PushOpacity(.6);
            Stroke(dc, Line(0, 50), _ink, cyber ? 3.6 : 2.6);
            dc.Pop();
            Plug(dc, _alert);
            Bang(dc, 63, cyber ? _body : _alert);
            return;
        }

        // the burst: a short wave that runs along the cable into the plug, then a pause
        var at = ((t * 26) % 84) - 16;
        double Burst(double x) => Math.Exp(-((x - at) * (x - at)) / 70) * Math.Min(1, (50 - x) / 8);
        if (cyber) Ghosted(dc, Stairs(0, 50, x => Middle - Snap(11 * Math.Sin((x - at) * .65) * Burst(x))));
        else Stroke(dc, Curve(0, 50, 1, x => Middle - (10 * Math.Sin((x - at) * .62) * Burst(x))), _ink, 2.6);
        Plug(dc, _ink);
        Contacts(dc);
    }

    // the plug from the side: its latch above, the contacts at the front; the latch takes the alert colour
    private void Plug(DrawingContext dc, Color latch)
    {
        if (_style == NetworkGlyphStyle.Cyber)
        {
            dc.DrawGeometry(Solid(_ink), null, Path(true, (49, 14), (72, 14), (78, 20), (78, 38), (55, 38), (49, 32)));
            dc.DrawGeometry(Solid(latch), null, Path(true, (52, 14), (56, 7.5), (67, 7.5), (67, 14)));
            return;
        }
        double round = _style == NetworkGlyphStyle.Glass ? 5 : 1.2;
        var box = new RectangleGeometry(new Rect(49, 14.5, 28.5, 23), round, round);
        dc.PushOpacity(.13);
        dc.DrawGeometry(Solid(_ink), null, box);
        dc.Pop();
        Stroke(dc, box, _ink, 2.4);
        Stroke(dc, Path(false, (54, 14.5), (57.5, 9), (67.5, 9)), _ink, 2.4);
    }

    private void Contacts(DrawingContext dc)
    {
        var pen = Pen(_style == NetworkGlyphStyle.Cyber ? _body : _ink, 2.4);
        foreach (var y in new[] { 20.5, 26, 31.5 }) dc.DrawLine(pen, new Point(63, y), new Point(72.5, y));
    }

    private void Bang(DrawingContext dc, double x, Color color)
    {
        var pen = Pen(color, 3.8, flat: true);
        dc.DrawLine(pen, new Point(x, 17.5), new Point(x, 27));
        dc.DrawLine(pen, new Point(x, 30.5), new Point(x, 34));
    }

    private void Cross(DrawingContext dc, double x)
    {
        if (_style == NetworkGlyphStyle.Cyber)
        {
            dc.DrawGeometry(Solid(_alert), null, Path(true, (x + 3, 11), (x + 8, 11), (x - 3, 41), (x - 8, 41)));
            return;
        }
        Stroke(dc, Path(false, (x - 5.5, 20.5), (x + 5.5, 31.5)), _alert, 3.2);
        Stroke(dc, Path(false, (x + 5.5, 20.5), (x - 5.5, 31.5)), _alert, 3.2);
    }

    // the cyber line keeps a slipped print of itself in the accent behind it
    private void Ghosted(DrawingContext dc, Geometry line)
    {
        dc.PushTransform(new TranslateTransform(2.2, 2.6));
        dc.DrawGeometry(null, Pen(_alert, 2.6, flat: true), line);
        dc.Pop();
        dc.DrawGeometry(null, Pen(_ink, 3.6, flat: true), line);
    }

    // wide faint strokes stand in for a blur: an effect would be rendered again on every tick
    private void Stroke(DrawingContext dc, Geometry line, Color color, double width, double opacity = 1)
    {
        if (opacity < 1) dc.PushOpacity(opacity);
        if (_style != NetworkGlyphStyle.Cyber)
        {
            dc.DrawGeometry(null, Pen(Color.FromArgb(0x16, color.R, color.G, color.B), width + 7), line);
            dc.DrawGeometry(null, Pen(Color.FromArgb(0x30, color.R, color.G, color.B), width + 3.2), line);
        }
        dc.DrawGeometry(null, Pen(color, width), line);
        if (opacity < 1) dc.Pop();
    }

    private Pen Pen(Color color, double width, bool flat = false)
    {
        flat |= _style == NetworkGlyphStyle.Cyber;
        if (_pens.TryGetValue((color, width, flat), out var pen)) return pen;
        var cap = flat ? PenLineCap.Flat : PenLineCap.Round;
        pen = new Pen(Solid(color), width) { StartLineCap = cap, EndLineCap = cap, LineJoin = flat ? PenLineJoin.Miter : PenLineJoin.Round };
        pen.Freeze();
        return _pens[(color, width, flat)] = pen;
    }

    private static Brush Solid(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static double Envelope(double x) => Math.Max(0, Math.Sin(Math.PI * (x - 2) / 76));

    private static double Wave(double x, double phase, double half, double height)
        => Middle - (height * Math.Sin(((x - 2) * Math.PI / half) - phase) * Envelope(x));

    private static double Snap(double value) => Math.Round(value / 4.5) * 4.5;

    private static Geometry Line(double from, double to) => Path(false, (from, Middle), (to, Middle));

    private static Geometry Curve(double from, double to, double step, Func<double, double> y)
    {
        var points = new List<(double, double)>();
        for (var x = from; x < to; x += step) points.Add((x, y(x)));
        points.Add((to, y(to)));
        return Path(false, points.ToArray());
    }

    private static Geometry Stairs(double from, double to, Func<double, double> y)
    {
        var level = y(from);
        var points = new List<(double, double)> { (from, level) };
        for (var x = from + 5; x < to; x += 5)
        {
            points.Add((x, level));
            level = y(x);
            points.Add((x, level));
        }
        points.Add((to, level));
        return Path(false, points.ToArray());
    }

    private static Geometry Path(bool closed, params (double X, double Y)[] points)
    {
        var shape = new StreamGeometry();
        using (var path = shape.Open())
        {
            path.BeginFigure(new Point(points[0].X, points[0].Y), closed, closed);
            for (var i = 1; i < points.Length; i++) path.LineTo(new Point(points[i].X, points[i].Y), true, true);
        }
        shape.Freeze();
        return shape;
    }
}
