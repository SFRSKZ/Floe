using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Floe.App.Effects.Glass;

/// <summary>
/// Tron Identity Disc for the Start button: renders in original cyan for Tron: Legacy and
/// in matching Ares red for Tron: Ares, with a neon hover halo and press feedback.
/// </summary>
internal sealed class TronStartGlyph : FrameworkElement
{
    private static readonly ImageSource? LegacyDisc = Load("Floe.Tron.tron-legacy-start.png");
    private static readonly ImageSource? AresDisc = Load("Floe.Tron.tron-ares-start.png");
    private static readonly Brush LegacyGlowBrush = MakeGlow(Color.FromArgb(0x66, 0x5F, 0xF4, 0xFF), Color.FromArgb(0x00, 0x5F, 0xF4, 0xFF));
    private static readonly Brush AresGlowBrush = MakeGlow(Color.FromArgb(0x66, 0xFF, 0x2A, 0x1C), Color.FromArgb(0x00, 0xFF, 0x2A, 0x1C));

    private double _size;
    private bool _engaged;
    private bool _pressed;
    private bool _ares;

    public TronStartGlyph(double size)
    {
        IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        SetSize(size);
    }

    public void SetSize(double size)
    {
        _size = size;
        Width = size;
        Height = size;
        InvalidateVisual();
    }

    public void SetAres(bool ares)
    {
        if (_ares == ares) return;
        _ares = ares;
        InvalidateVisual();
    }

    public void Engage(bool hovered)
    {
        if (_engaged == hovered) return;
        _engaged = hovered;
        InvalidateVisual();
    }

    public void Pressed(bool down)
    {
        if (_pressed == down) return;
        _pressed = down;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double s = Math.Max(16, _size);
        double cx = s * 0.5;
        double cy = s * 0.5;

        if (_engaged)
        {
            double glowR = s * 0.54;
            dc.DrawEllipse(_ares ? AresGlowBrush : LegacyGlowBrush, null, new Point(cx, cy), glowR, glowR);
        }

        if (_pressed)
        {
            dc.PushTransform(new ScaleTransform(0.93, 0.93, cx, cy));
        }

        var disc = _ares ? AresDisc : LegacyDisc;
        if (disc is not null)
        {
            dc.DrawImage(disc, new Rect(0, 0, s, s));
        }

        if (_pressed) dc.Pop();
    }

    private static ImageSource? Load(string resourceName)
    {
        using var stream = typeof(TronStartGlyph).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null) return null;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.StreamSource = stream;
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private static RadialGradientBrush MakeGlow(Color inner, Color outer)
    {
        var b = new RadialGradientBrush(inner, outer);
        b.Freeze();
        return b;
    }
}
