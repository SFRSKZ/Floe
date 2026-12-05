using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Floe.App.Services;

namespace Floe.App.Effects.MiddleEarth;

/// <summary>
/// Middle-earth faction Start medallion: renders Rohan, Gondor, Mordor, or the Dwarves' 30-frame
/// animated Arkenstone sprite sheet with a faction-matched hover halo and press feedback.
/// </summary>
internal sealed class RohanStartGlyph : FrameworkElement
{
    private static readonly ImageSource? RohanMedallion = Load("Floe.MiddleEarth.rohan-start.png");
    private static readonly ImageSource? GondorMedallion = Load("Floe.MiddleEarth.gondor-start.png");
    private static readonly ImageSource? MordorMedallion = Load("Floe.MiddleEarth.mordor-start.png");
    private static readonly ImageSource? DwarvesMedallion = Load("Floe.MiddleEarth.dwarves-start.png");
    private static readonly ImageSource[] ArkenFrames = LoadSheet("Floe.MiddleEarth.dwarves-start-sheet.png", 128);

    private static readonly Brush RohanGlow = MakeHoverGlow(Color.FromArgb(0x66, 0xF2, 0xC9, 0x63));
    private static readonly Brush GondorGlow = MakeHoverGlow(Color.FromArgb(0x66, 0xDC, 0xE6, 0xF5));
    private static readonly Brush MordorGlow = MakeHoverGlow(Color.FromArgb(0x70, 0xFF, 0x55, 0x14));
    private static readonly Brush DwarvesGlow = MakeHoverGlow(Color.FromArgb(0x66, 0x7B, 0xE4, 0xFF));

    private readonly DispatcherTimer _arkenTimer;
    private double _size;
    private bool _engaged;
    private bool _pressed;
    private DockTheme _theme = DockTheme.Rohan;
    private int _arkenFrame;

    public RohanStartGlyph(double size)
    {
        IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

        _arkenTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(100) };
        _arkenTimer.Tick += (_, _) =>
        {
            if (ArkenFrames.Length == 0) return;
            _arkenFrame = (_arkenFrame + 1) % ArkenFrames.Length;
            InvalidateVisual();
        };
        IsVisibleChanged += (_, _) => SyncTimer();
        Unloaded += (_, _) => _arkenTimer.Stop();

        SetSize(size);
    }

    public void SetSize(double size)
    {
        _size = size;
        Width = size;
        Height = size;
        InvalidateVisual();
    }

    public void SetTheme(DockTheme theme)
    {
        if (_theme != theme)
        {
            _theme = theme;
            InvalidateVisual();
        }

        SyncTimer();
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

    private void SyncTimer()
    {
        if (_theme == DockTheme.Dwarves && IsVisible && ArkenFrames.Length > 1)
        {
            if (!_arkenTimer.IsEnabled) _arkenTimer.Start();
        }
        else if (_arkenTimer.IsEnabled)
        {
            _arkenTimer.Stop();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        double s = Math.Max(16, _size);
        double cx = s * 0.5;
        double cy = s * 0.5;

        if (_engaged)
        {
            double glowR = s * 0.54;
            var glow = _theme switch
            {
                DockTheme.Gondor => GondorGlow,
                DockTheme.Mordor => MordorGlow,
                DockTheme.Dwarves => DwarvesGlow,
                _ => RohanGlow,
            };
            dc.DrawEllipse(glow, null, new Point(cx, cy), glowR, glowR);
        }

        if (_pressed)
        {
            dc.PushTransform(new ScaleTransform(0.93, 0.93, cx, cy));
        }

        var emblem = _theme switch
        {
            DockTheme.Gondor => GondorMedallion,
            DockTheme.Mordor => MordorMedallion,
            DockTheme.Dwarves => ArkenFrames.Length > 0 ? ArkenFrames[_arkenFrame % ArkenFrames.Length] : DwarvesMedallion,
            _ => RohanMedallion,
        };
        if (emblem is not null)
        {
            dc.DrawImage(emblem, new Rect(0, 0, s, s));
        }

        if (_pressed) dc.Pop();
    }

    private static BitmapSource? Load(string resourceName)
    {
        using var stream = typeof(RohanStartGlyph).Assembly.GetManifestResourceStream(resourceName);
        if (stream is null) return null;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.StreamSource = stream;
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private static ImageSource[] LoadSheet(string resourceName, int frameSize)
    {
        var sheet = Load(resourceName);
        if (sheet is null || sheet.PixelWidth < frameSize || sheet.PixelHeight < frameSize) return Array.Empty<ImageSource>();
        int count = sheet.PixelWidth / frameSize;
        var frames = new ImageSource[count];
        for (int i = 0; i < count; i++)
        {
            var crop = new CroppedBitmap(sheet, new Int32Rect(i * frameSize, 0, frameSize, frameSize));
            crop.Freeze();
            frames[i] = crop;
        }
        return frames;
    }

    private static RadialGradientBrush MakeHoverGlow(Color center)
    {
        var b = new RadialGradientBrush(center, Color.FromArgb(0x00, center.R, center.G, center.B));
        b.Freeze();
        return b;
    }
}
