using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Floe.App.Effects.Visualizer;
using Floe.App.Services;

namespace Floe.App.Windows;

public enum NetworkGlyphStyle
{
    Glass,
    Cyber,
    Br,
}

/// <summary>
/// The network as one live line: a wave as tall as the signal on Wi-Fi, a taut cable with a burst running down it
/// on Ethernet, two loose ends when the link is gone. Drawn on an 80 x 52 board
/// that is turned upright: the line runs down.
/// </summary>
public sealed class NetworkGlyph : FrameworkElement
{
    private const double BoardWidth = 80, Middle = 26, Cable = 2.6, CyberCable = 3.6;
    // what the faint strokes round the cable add to the thickness the eye sees
    private const double Glow = 1.1;
    private static readonly double[] Heights = { 0, 3.5, 8, 11.5, 15 };

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Dictionary<(Color, double, bool), Pen> _pens = new();
    private NetworkState _state = new(NetworkLink.Ethernet, true, true);
    private NetworkGlyphStyle _style;
    private bool _dockVisible = true, _moving, _odd;
    private Color _ink = Colors.White, _alert = Colors.Orange, _wave = Colors.White;

    public NetworkGlyph(double length)
    {
        Width = length / 2;
        Height = length;
        IsHitTestVisible = false;
        Loaded += (_, _) => UpdateMotion();
        Unloaded += (_, _) => UpdateMotion();
        IsVisibleChanged += (_, _) => UpdateMotion();
    }

    /// <summary>How thick the cable of a line this long looks, its glow counted in: the dock's dividers are cut to it.</summary>
    public static double CableWidth(NetworkGlyphStyle style, double length) => (style == NetworkGlyphStyle.Cyber ? CyberCable : Cable + Glow) * length / BoardWidth;

    /// <summary>Asked on every beat: false while the dock dozes.</summary>
    public Func<bool>? Awake { get; set; }

    /// <summary>The dock is on the screen; hidden, the line leaves the beat.</summary>
    public bool DockVisible
    {
        get => _dockVisible;
        set
        {
            _dockVisible = value;
            UpdateMotion();
        }
    }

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

    public void Paint(NetworkGlyphStyle style, Color ink, Color alert, Color wave)
    {
        (_style, _ink, _alert, _wave) = (style, ink, alert, wave);
        _pens.Clear();
        InvalidateVisual();
    }

    // a link that is down on Wi-Fi, or a cable without internet, is a still picture
    private bool Moves => _state.Link == NetworkLink.Wifi ? _state.Connected : _state.Online || !_state.Connected;

    private void UpdateMotion()
    {
        bool move = Still is null && IsLoaded && IsVisible && _dockVisible && Moves;
        if (move == _moving) return;
        _moving = move;
        if (move) DecorBeat.Beat += OnBeat;
        else DecorBeat.Beat -= OnBeat;
    }

    // the slow line needs no more than 15 pictures a second, and they fall on the dock's shared beat
    private void OnBeat()
    {
        _odd = !_odd && Performance.AmbientFps > 20;
        if (_odd || Awake?.Invoke() == false) return;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var t = Still ?? _clock.Elapsed.TotalSeconds;
        var scale = ActualHeight / BoardWidth;
        dc.PushTransform(new MatrixTransform(0, scale, -scale, 0, (ActualWidth / 2) + (Middle * scale), 0));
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
        double width = cyber ? CyberCable : Cable;
        if (!_state.Connected)
        {
            if (cyber)
            {
                var jump = Snap(9 * Math.Sin(Math.Floor(t * 6) * 1.7));
                Ghosted(dc, Stairs(3, 28, x => Middle + (x > 16 ? jump : 0)));
            }
            else
            {
                // the loose end shivers, in bursts
                var shake = Math.Sin(t * 2.3) > .2 ? 4.0 : .6;
                Stroke(dc, Curve(3, 28, 1, x => Middle + (Math.Pow((x - 3) / 25, 3) * (3 + (shake * Math.Sin((t * 17) + (x * .9)))))), _ink, width);
            }
            dc.PushOpacity(.55);
            Stroke(dc, Line(52, 77), _ink, width);
            dc.Pop();
            Cross(dc, 40);
            return;
        }

        if (!_state.Online)
        {
            dc.PushOpacity(.6);
            Stroke(dc, Line(3, 60), _ink, width);
            dc.Pop();
            Bang(dc, 73, _alert);
            return;
        }

        // the burst: a short wave that runs down the cable, then a pause
        var at = ((t * 30) % 125) - 20;
        double Burst(double x) => Math.Exp(-((x - at) * (x - at)) / 90) * Math.Clamp(Math.Min(x - 3, 77 - x) / 8, 0, 1);
        if (cyber) Ghosted(dc, Stairs(3, 77, x => Middle - Snap(12 * Math.Sin((x - at) * .35) * Burst(x))));
        else Stroke(dc, Curve(3, 77, 1, x => Middle - (12 * Math.Sin((x - at) * .56) * Burst(x))), _ink, width);
    }

    private void Bang(DrawingContext dc, double x, Color color)
    {
        // the board is turned: the mark turns back to be read
        var pen = Pen(color, 3.8, flat: true);
        dc.PushTransform(new RotateTransform(-90, x, Middle));
        dc.DrawLine(pen, new Point(x, 17.75), new Point(x, 27.25));
        dc.DrawLine(pen, new Point(x, 30.75), new Point(x, 34.25));
        dc.Pop();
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
        dc.DrawGeometry(null, Pen(_ink, CyberCable, flat: true), line);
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
