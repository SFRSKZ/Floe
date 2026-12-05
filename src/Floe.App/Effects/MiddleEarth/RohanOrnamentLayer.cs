using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Floe.App.Services;

namespace Floe.App.Effects.MiddleEarth;

/// <summary>
/// Engraved Middle-earth metalwork along the dock's top and bottom edges (Rohan braided gold knotwork,
/// Gondor silver Gothic cornice, or Mordor black-iron ember runes), baked into a
/// <see cref="RenderTargetBitmap"/> at a width rounded up to a device-pixel step so 180Hz hover updates
/// only re-clip one frozen bitmap: both end caps keep their baked pixels, the middle is cropped.
/// </summary>
internal sealed class RohanOrnamentLayer : Canvas
{
    private const double Period = 18.0;
    private const double RailHeight = 10.0;
    private const double SheenWidth = 136.0;
    // Bake width granularity in device pixels: a capsule that shrinks by a fraction of a pixel
    // inside one step keeps the previous bake instead of re-rasterizing the whole rail.
    private const int BakeStepPx = 16;

    // Rohan (Meduseld gold & bronze)
    private static readonly Pen RohanGroovePen = MakePen(Color.FromArgb(0x78, 0x3D, 0x22, 0x08), 3.6);
    private static readonly Pen RohanFramePen = MakePen(Color.FromArgb(0xC8, 0xD8, 0xA6, 0x3E), 0.9);
    private static readonly Brush RohanBottomBrush = MakeBrush(Color.FromArgb(0x96, 0xC4, 0x90, 0x30));
    private static readonly Pen RohanShadowPen = MakePen(Color.FromArgb(0x88, 0x22, 0x10, 0x04), 2.3);
    private static readonly Pen RohanBraidPen = MakePen(Color.FromArgb(0xD4, 0xE8, 0xB8, 0x4B), 1.15);
    private static readonly Pen RohanClaspPen = MakePen(Color.FromArgb(0xE0, 0xF0, 0xC4, 0x5A), 1.2);
    private static readonly Brush RohanStudBrush = MakeBrush(Color.FromArgb(0xDC, 0xFF, 0xE7, 0x9A));
    private static readonly Brush RohanSheenBrush = MakeSheenBrush(Color.FromRgb(0xE8, 0xB8, 0x4B), Color.FromRgb(0xFF, 0xF1, 0xB8));

    // Gondor (Minas Tirith brushed silver & slate)
    private static readonly Pen GondorGroovePen = MakePen(Color.FromArgb(0x84, 0x12, 0x1B, 0x2C), 3.6);
    private static readonly Pen GondorFramePen = MakePen(Color.FromArgb(0xD4, 0xDC, 0xE6, 0xF5), 0.95);
    private static readonly Brush GondorBottomBrush = MakeBrush(Color.FromArgb(0xA0, 0xB6, 0xC6, 0xDC));
    private static readonly Pen GondorArchPen = MakePen(Color.FromArgb(0xCC, 0xE6, 0xEE, 0xFA), 1.1);
    private static readonly Pen GondorClaspPen = MakePen(Color.FromArgb(0xE4, 0xF0, 0xF5, 0xFF), 1.25);
    private static readonly Brush GondorStarBrush = MakeBrush(Color.FromArgb(0xE6, 0xFF, 0xF3, 0xD1));
    private static readonly Brush GondorSheenBrush = MakeSheenBrush(Color.FromRgb(0xC8, 0xD8, 0xEE), Color.FromRgb(0xFF, 0xFF, 0xFF));

    // Mordor (Barad-dûr black iron & molten embers)
    private static readonly Pen MordorGroovePen = MakePen(Color.FromArgb(0xB8, 0x10, 0x04, 0x03), 3.8);
    private static readonly Pen MordorFramePen = MakePen(Color.FromArgb(0xCC, 0x5A, 0x4C, 0x48), 0.95);
    private static readonly Brush MordorBottomBrush = MakeBrush(Color.FromArgb(0xA4, 0xC4, 0x38, 0x14));
    private static readonly Pen MordorIronPen = MakePen(Color.FromArgb(0xDC, 0x7A, 0x6A, 0x64), 1.15);
    private static readonly Pen MordorEmberPen = MakePen(Color.FromArgb(0xDC, 0xFF, 0x6E, 0x1A), 1.1);
    private static readonly Pen MordorClaspPen = MakePen(Color.FromArgb(0xE8, 0xFF, 0x7A, 0x24), 1.25);
    private static readonly Brush MordorEmberBrush = MakeBrush(Color.FromArgb(0xEA, 0xFF, 0xB0, 0x3A));
    private static readonly Brush MordorSheenBrush = MakeSheenBrush(Color.FromRgb(0xFF, 0x5A, 0x14), Color.FromRgb(0xFF, 0xDE, 0x7A));

    // Dwarves (Erebor gold fretwork & Arkenstone ice-blue/violet)
    private static readonly Pen DwarvesGroovePen = MakePen(Color.FromArgb(0x9C, 0x08, 0x10, 0x1E), 3.8);
    private static readonly Pen DwarvesFramePen = MakePen(Color.FromArgb(0xD4, 0xD8, 0xA6, 0x44), 0.95);
    private static readonly Brush DwarvesBottomBrush = MakeBrush(Color.FromArgb(0xA0, 0x7B, 0xE4, 0xFF));
    private static readonly Pen DwarvesFretPen = MakePen(Color.FromArgb(0xD0, 0xE0, 0xB0, 0x4E), 1.1);
    private static readonly Pen DwarvesClaspPen = MakePen(Color.FromArgb(0xE4, 0x8E, 0xEB, 0xFF), 1.25);
    private static readonly Brush DwarvesCrystalBrush = MakeBrush(Color.FromArgb(0xE8, 0x8A, 0xEB, 0xFF));
    private static readonly Brush DwarvesVioletBrush = MakeBrush(Color.FromArgb(0xD8, 0xC6, 0x9C, 0xFF));
    private static readonly Brush DwarvesSheenBrush = MakeSheenBrush(Color.FromRgb(0x7B, 0xE4, 0xFF), Color.FromRgb(0xF0, 0xE8, 0xFF));

    private sealed record FrameSlices(BitmapSource LeftCap, BitmapSource MidStrip, BitmapSource RightCap, BitmapSource TopBar);
    private static readonly Dictionary<DockTheme, FrameSlices?> s_frameCache = new();

    private static FrameSlices? GetFrameSlices(DockTheme theme)
    {
        if (s_frameCache.TryGetValue(theme, out var cached)) return cached;

        string? resName = theme switch
        {
            DockTheme.Rohan => "Floe.MiddleEarth.rohan-frame.png",
            DockTheme.Gondor => "Floe.MiddleEarth.gondor-frame.png",
            DockTheme.Mordor => "Floe.MiddleEarth.mordor-frame.png",
            DockTheme.Dwarves => "Floe.MiddleEarth.dwarves-frame.png",
            _ => null,
        };
        if (resName is null)
        {
            s_frameCache[theme] = null;
            return null;
        }

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resName);
        if (stream is null)
        {
            s_frameCache[theme] = null;
            return null;
        }

        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = stream;
        bmp.EndInit();
        bmp.Freeze();

        int srcW = bmp.PixelWidth;
        int srcH = bmp.PixelHeight;
        double capRatio = theme switch
        {
            DockTheme.Mordor => 1.15,
            DockTheme.Dwarves => 0.92,
            _ => 0.72,
        };
        int capPx = Math.Clamp((int)Math.Round(srcH * capRatio), 16, srcW / 3);
        int midPx = theme == DockTheme.Dwarves
            ? Math.Max(8, (srcW / 2) - capPx - 18)
            : Math.Max(8, srcW - (capPx * 2));
        int topH = Math.Max(8, (int)Math.Round(srcH * 0.24));

        var leftCap = new CroppedBitmap(bmp, new Int32Rect(0, 0, capPx, srcH));
        leftCap.Freeze();
        var midStrip = new CroppedBitmap(bmp, new Int32Rect(capPx, 0, midPx, srcH));
        midStrip.Freeze();
        var rightCap = new CroppedBitmap(bmp, new Int32Rect(srcW - capPx, 0, capPx, srcH));
        rightCap.Freeze();
        var topBar = new CroppedBitmap(bmp, new Int32Rect(capPx, 0, midPx, topH));
        topBar.Freeze();

        var slices = new FrameSlices(leftCap, midStrip, rightCap, topBar);
        s_frameCache[theme] = slices;
        return slices;
    }

    private readonly Image _railLeft = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly Image _railMid = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly Image _railRight = new() { Stretch = Stretch.Fill, IsHitTestVisible = false };
    private readonly Rectangle _bottomRail = new() { Height = 0.85, Fill = RohanBottomBrush, IsHitTestVisible = false };
    private readonly TranslateTransform _sheenShift = new();
    private readonly Rectangle _sheen;
    private readonly RectangleGeometry _sheenClip = new();
    private readonly RectangleGeometry _leftClip = new();
    private readonly RectangleGeometry _midClip = new();
    private readonly RectangleGeometry _rightClip = new();

    private double _corner;
    private bool _taskbar;
    private DockTheme _theme;
    private double _railStart;
    private double _railEnd;
    private double _railTop;

    // One frozen bake backs the rail. Between bakes the bitmap is only re-clipped (end caps keep
    // their baked pixels), so hover frames never allocate a RenderTargetBitmap or rasterize.
    private int _bakeMode; // 0 = hidden, 1 = one clipped pattern, 2 = left cap + middle + right cap
    private bool _bakeKeyValid;
    private int _bakeWidthPx;
    private int _bakeHeightPx;
    private double _bakeWidthDip;
    private double _bakeHeightDip;
    private double _capDip; // width of one preserved end cap
    private double _bakeImageW;
    private double _bakeImageH;
    private double _bakeClipH;
    private double _bakeOriginX; // bitmap x = 0 relative to the capsule's left edge
    private double _bakeClipInset; // where the pattern stops, from the capsule's left edge

    public RohanOrnamentLayer()
    {
        IsHitTestVisible = false;
        Visibility = Visibility.Collapsed;

        _sheen = new Rectangle
        {
            Width = SheenWidth,
            Height = 2.4,
            RadiusX = 1.2,
            RadiusY = 1.2,
            Fill = RohanSheenBrush,
            RenderTransform = _sheenShift,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };
        var sheenHost = new Canvas { IsHitTestVisible = false, Clip = _sheenClip };
        sheenHost.Children.Add(_sheen);

        RenderOptions.SetBitmapScalingMode(_railLeft, BitmapScalingMode.HighQuality);
        RenderOptions.SetBitmapScalingMode(_railMid, BitmapScalingMode.HighQuality);
        RenderOptions.SetBitmapScalingMode(_railRight, BitmapScalingMode.HighQuality);
        _railLeft.Clip = _leftClip;
        _railMid.Clip = _midClip;
        _railRight.Clip = _rightClip;
        _railMid.Visibility = Visibility.Collapsed;
        _railRight.Visibility = Visibility.Collapsed;
        Children.Add(_railLeft);
        Children.Add(_railMid);
        Children.Add(_railRight);
        Children.Add(_bottomRail);
        Children.Add(sheenHost);
    }

    public void Update(Rect capsule, double corner, double hoverX, bool hovered, bool taskbar, DockTheme theme = DockTheme.Rohan)
    {
        double dpi = Math.Max(0.1, VisualTreeHelper.GetDpi(this).DpiScaleX);
        int widthPx = Math.Clamp((int)Math.Ceiling(capsule.Width * dpi / BakeStepPx) * BakeStepPx, BakeStepPx, 8192);
        int heightPx = Math.Clamp((int)Math.Ceiling(capsule.Height * dpi), 1, 512);

        // Hover grows the capsule by sub-pixel amounts, so the bake uses the width rounded UP to a
        // 16 device-pixel step: a slightly narrower capsule reuses it, only a real step re-bakes.
        if (!_bakeKeyValid
            || widthPx != _bakeWidthPx
            || heightPx != _bakeHeightPx
            || Math.Abs(_corner - corner) >= 0.1
            || _taskbar != taskbar
            || _theme != theme
            || (_bakeMode == 0 && capsule.Width >= 40 && capsule.Height >= 16))
        {
            _corner = corner;
            _taskbar = taskbar;
            _theme = theme;
            RebuildBakedRail(dpi, widthPx, heightPx);
        }

        LayoutRail(capsule);

        if (!hovered || _railEnd <= _railStart + 2)
        {
            if (_sheen.Visibility != Visibility.Collapsed) _sheen.Visibility = Visibility.Collapsed;
            return;
        }

        if (_sheen.Visibility != Visibility.Visible) _sheen.Visibility = Visibility.Visible;
        double hx = Math.Clamp(hoverX, _railStart, _railEnd);
        double shift = hx - (SheenWidth * 0.5);
        if (_sheenShift.X != shift) _sheenShift.X = shift;
    }

    private static void DrawPingPongTiles(DrawingContext dc, BitmapSource src, double startX, double endX, double height)
    {
        double tileW = Math.Max(16.0, height * (src.PixelWidth / (double)src.PixelHeight));
        int idx = 0;
        for (double x = startX; x < endX; x += tileW, idx++)
        {
            if ((idx & 1) == 1)
            {
                dc.PushTransform(new ScaleTransform(-1, 1, x + (tileW * 0.5), 0));
                dc.DrawImage(src, new Rect(x, 0, tileW, height));
                dc.Pop();
            }
            else
            {
                dc.DrawImage(src, new Rect(x, 0, tileW, height));
            }
        }
    }

    private void RebuildBakedRail(double dpi, int widthPx, int heightPx)
    {
        _bakeKeyValid = true;
        _bakeMode = 0;
        _bakeWidthPx = widthPx;
        _bakeHeightPx = heightPx;
        _bakeWidthDip = widthPx / dpi;
        _bakeHeightDip = heightPx / dpi;
        _capDip = 0;
        _bakeOriginX = 0;
        _bakeClipInset = 0;

        double capW = _bakeWidthDip;
        double capH = _bakeHeightDip;
        _bakeImageW = capW;
        _bakeImageH = capH;
        _bakeClipH = capH;

        if (capW < 40 || capH < 16)
        {
            HideRail();
            return;
        }

        double pillR = Math.Min(capH * 0.5, Math.Max(_corner, capH * 0.45));
        double inset = _taskbar ? 14.0 : Math.Min(capW * 0.25, pillR + 6.0);
        double span = capW - (inset * 2);
        int cells = Math.Max(1, (int)Math.Floor(span / Period));
        var slices = GetFrameSlices(_theme);

        _sheen.Fill = _theme switch
        {
            DockTheme.Gondor => GondorSheenBrush,
            DockTheme.Mordor => MordorSheenBrush,
            DockTheme.Dwarves => DwarvesSheenBrush,
            _ => RohanSheenBrush,
        };

        if (_taskbar)
        {
            _bottomRail.Fill = _theme switch
            {
                DockTheme.Gondor => GondorBottomBrush,
                DockTheme.Mordor => MordorBottomBrush,
                DockTheme.Dwarves => DwarvesBottomBrush,
                _ => RohanBottomBrush,
            };

            if (slices is not null)
            {
                const double barH = 11.0;
                int barPxW = Math.Clamp((int)Math.Ceiling(capW * dpi), 1, 8192);
                int barPxH = Math.Clamp((int)Math.Ceiling(barH * dpi), 1, 128);

                var barDv = new DrawingVisual();
                using (var dc = barDv.RenderOpen())
                {
                    DrawPingPongTiles(dc, slices.TopBar, 0, capW, barH);
                }

                var barRtb = new RenderTargetBitmap(barPxW, barPxH, 96.0 * dpi, 96.0 * dpi, PixelFormats.Pbgra32);
                barRtb.Render(barDv);
                barRtb.Freeze();

                // repeating pattern: between bakes the frozen bake is clipped at the capsule edge
                SetSingleBake(barRtb, barPxW, barPxH, dpi, originX: 0.0, clipInset: 0.0, clipH: barH);
                return;
            }

            const double padX = 10.0;
            double bmpW = span + (padX * 2);
            int pxW = Math.Clamp((int)Math.Ceiling(bmpW * dpi), 1, 8192);
            int pxH = Math.Clamp((int)Math.Ceiling(RailHeight * dpi), 1, 128);

            double startX = padX + ((span - (cells * Period)) * 0.5);
            double localTopY = RailHeight * 0.5;

            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                DrawFactionRail(dc, _theme, padX, span, startX, cells, localTopY, drawFrame: true);
            }

            var rtb = new RenderTargetBitmap(pxW, pxH, 96.0 * dpi, 96.0 * dpi, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();

            SetSingleBake(rtb, pxW, pxH, dpi, originX: -padX, clipInset: inset, clipH: RailHeight);
            return;
        }

        _bottomRail.Visibility = Visibility.Collapsed;

        if (slices is not null)
        {
            // the frame art already is a 9-slice: both caps stay whole, the middle tiles
            double destCapW = Math.Min(capW * 0.45, capH * (slices.LeftCap.PixelWidth / (double)slices.LeftCap.PixelHeight));
            int capPx = Math.Clamp((int)Math.Ceiling(destCapW * dpi), 1, Math.Max(1, widthPx / 2));
            _capDip = capPx / dpi;

            var frameDv = new DrawingVisual();
            using (var dc = frameDv.RenderOpen())
            {
                dc.DrawImage(slices.LeftCap, new Rect(0, 0, _capDip, capH));
                dc.DrawImage(slices.RightCap, new Rect(capW - _capDip, 0, _capDip, capH));

                double midSpan = capW - (_capDip * 2);
                if (midSpan > 0.5)
                {
                    var clip = new RectangleGeometry(new Rect(_capDip - 0.5, 0, midSpan + 1.0, capH));
                    clip.Freeze();
                    dc.PushClip(clip);

                    DrawPingPongTiles(dc, slices.MidStrip, _capDip, capW - _capDip, capH);

                    dc.Pop();
                }
            }

            var frameRtb = new RenderTargetBitmap(widthPx, heightPx, 96.0 * dpi, 96.0 * dpi, PixelFormats.Pbgra32);
            frameRtb.Render(frameDv);
            frameRtb.Freeze();

            SetCapBake(frameRtb);
            return;
        }

        double pillStartX = inset + ((span - (cells * Period)) * 0.5);
        const double pillTopY = 3.2;

        (Pen groovePen, Pen framePen) = _theme switch
        {
            DockTheme.Gondor => (GondorGroovePen, GondorFramePen),
            DockTheme.Mordor => (MordorGroovePen, MordorFramePen),
            DockTheme.Dwarves => (DwarvesGroovePen, DwarvesFramePen),
            _ => (RohanGroovePen, RohanFramePen),
        };

        var capDv = new DrawingVisual();
        using (var dc = capDv.RenderOpen())
        {
            double outerR = Math.Max(1.0, pillR - 2.5);
            double innerR = Math.Max(1.0, pillR - 4.5);
            dc.DrawRoundedRectangle(null, groovePen, new Rect(2.5, 2.5, Math.Max(1.0, capW - 5.0), Math.Max(1.0, capH - 5.0)), outerR, outerR);
            dc.DrawRoundedRectangle(null, framePen, new Rect(4.5, 4.5, Math.Max(1.0, capW - 9.0), Math.Max(1.0, capH - 9.0)), innerR, innerR);

            DrawFactionRail(dc, _theme, inset, span, pillStartX, cells, pillTopY, drawFrame: false);
        }

        var capRtb = new RenderTargetBitmap(widthPx, heightPx, 96.0 * dpi, 96.0 * dpi, PixelFormats.Pbgra32);
        capRtb.Render(capDv);
        capRtb.Freeze();

        // vector fallback (no frame png): keep the rounded corners as caps, crop the braid between
        _capDip = Math.Min(capW * 0.45, Math.Max(pillR + 4.0, inset + 10.0));
        SetCapBake(capRtb);
    }

    private void SetSingleBake(BitmapSource source, int pxW, int pxH, double dpi, double originX, double clipInset, double clipH)
    {
        _railLeft.Source = source;
        _railMid.Source = null;
        _railRight.Source = null;
        _bakeImageW = pxW / dpi;
        _bakeImageH = pxH / dpi;
        _bakeClipH = clipH;
        _bakeOriginX = originX;
        _bakeClipInset = clipInset;
        _bakeMode = 1;
    }

    private void SetCapBake(BitmapSource source)
    {
        _railLeft.Source = source;
        _railMid.Source = source;
        _railRight.Source = source;
        _bakeImageW = _bakeWidthDip;
        _bakeImageH = _bakeHeightDip;
        _bakeClipH = _bakeHeightDip;
        _bakeOriginX = 0;
        _bakeClipInset = 0;
        _bakeMode = 2;
    }

    private void HideRail()
    {
        _bakeMode = 0;
        HideRailImages();
        if (_bottomRail.Visibility != Visibility.Collapsed) _bottomRail.Visibility = Visibility.Collapsed;
    }

    private void HideRailImages()
    {
        if (_railLeft.Visibility != Visibility.Collapsed) _railLeft.Visibility = Visibility.Collapsed;
        if (_railMid.Visibility != Visibility.Collapsed) _railMid.Visibility = Visibility.Collapsed;
        if (_railRight.Visibility != Visibility.Collapsed) _railRight.Visibility = Visibility.Collapsed;
    }

    // Fits the frozen bake over the current capsule. Only clips, positions and sizes change here:
    // no bitmap is allocated or rasterized, and both end caps keep their baked pixels unstretched.
    private void LayoutRail(Rect capsule)
    {
        double pillR = Math.Min(capsule.Height * 0.5, Math.Max(_corner, capsule.Height * 0.45));
        double inset = _taskbar ? 14.0 : Math.Min(capsule.Width * 0.25, pillR + 6.0);
        _railStart = capsule.Left + inset;
        _railEnd = capsule.Right - inset;
        _railTop = capsule.Top + 3.2;

        double span = _railEnd - _railStart;
        bool show = _bakeMode != 0 && span >= 24;

        var sheenRect = new Rect(_railStart, _railTop - 2, Math.Max(0, span), 4);
        if (!_sheenClip.Rect.Equals(sheenRect)) _sheenClip.Rect = sheenRect;
        if (Canvas.GetTop(_sheen) != _railTop - 1.2) SetTop(_sheen, _railTop - 1.2);

        if (_taskbar)
        {
            if (_bottomRail.Width != Math.Max(1, span - 12)) _bottomRail.Width = Math.Max(1, span - 12);
            if (Canvas.GetLeft(_bottomRail) != _railStart + 6) SetLeft(_bottomRail, _railStart + 6);
            if (Canvas.GetTop(_bottomRail) != capsule.Bottom - 2.6) SetTop(_bottomRail, capsule.Bottom - 2.6);
            Visibility bottom = show ? Visibility.Visible : Visibility.Collapsed;
            if (_bottomRail.Visibility != bottom) _bottomRail.Visibility = bottom;
        }
        else if (_bottomRail.Visibility != Visibility.Collapsed)
        {
            _bottomRail.Visibility = Visibility.Collapsed;
        }

        if (!show)
        {
            HideRailImages();
            return;
        }

        if (_bakeMode == 1)
        {
            double clipW = Math.Min(_bakeImageW, Math.Max(0, capsule.Width - _bakeClipInset - _bakeOriginX));
            PlaceRailImage(_railLeft, _leftClip, capsule.Left + _bakeOriginX, capsule.Top,
                new Rect(0, 0, clipW, Math.Min(_bakeImageH, _bakeClipH)));
            if (_railMid.Visibility != Visibility.Collapsed) _railMid.Visibility = Visibility.Collapsed;
            if (_railRight.Visibility != Visibility.Collapsed) _railRight.Visibility = Visibility.Collapsed;
            return;
        }

        double visibleW = Math.Min(capsule.Width, _bakeWidthDip);
        double visibleH = Math.Min(capsule.Height, _bakeHeightDip);
        double midW = Math.Max(0, visibleW - (_capDip * 2));

        // clips are in element-local space, so each element is shifted to keep its bake pixels 1:1
        PlaceRailImage(_railLeft, _leftClip, capsule.Left, capsule.Top, new Rect(0, 0, _capDip, visibleH));
        PlaceRailImage(_railMid, _midClip, capsule.Left, capsule.Top, new Rect(_capDip, 0, midW, visibleH));
        PlaceRailImage(_railRight, _rightClip, capsule.Left + visibleW - _bakeWidthDip, capsule.Top,
            new Rect(_bakeWidthDip - _capDip, 0, _capDip, visibleH));

        Visibility mid = midW > 0.5 ? Visibility.Visible : Visibility.Collapsed;
        if (_railMid.Visibility != mid) _railMid.Visibility = mid;
    }

    private void PlaceRailImage(Image image, RectangleGeometry clip, double left, double top, Rect clipRect)
    {
        // compare before writing: an unchanged value would only box another double
        if (image.Width != _bakeImageW) image.Width = _bakeImageW;
        if (image.Height != _bakeImageH) image.Height = _bakeImageH;
        if (Canvas.GetLeft(image) != left) SetLeft(image, left);
        if (Canvas.GetTop(image) != top) SetTop(image, top);
        if (!clip.Rect.Equals(clipRect)) clip.Rect = clipRect;
        if (image.Visibility != Visibility.Visible) image.Visibility = Visibility.Visible;
    }

    private static void DrawFactionRail(DrawingContext dc, DockTheme theme, double padX, double span, double startX, int cells, double localTopY, bool drawFrame)
    {
        switch (theme)
        {
            case DockTheme.Gondor:
                DrawGondorRail(dc, padX, span, startX, cells, localTopY, drawFrame);
                break;
            case DockTheme.Mordor:
                DrawMordorRail(dc, padX, span, startX, cells, localTopY, drawFrame);
                break;
            case DockTheme.Dwarves:
                DrawDwarvesRail(dc, padX, span, startX, cells, localTopY, drawFrame);
                break;
            default:
                DrawRohanRail(dc, padX, span, startX, cells, localTopY, drawFrame);
                break;
        }
    }

    private static void DrawRohanRail(DrawingContext dc, double padX, double span, double startX, int cells, double localTopY, bool drawFrame)
    {
        if (drawFrame)
        {
            dc.DrawLine(RohanGroovePen, new Point(padX, localTopY), new Point(padX + span, localTopY));
            dc.DrawLine(RohanFramePen, new Point(padX, localTopY - 1.8), new Point(padX + span, localTopY - 1.8));
            dc.DrawLine(RohanFramePen, new Point(padX, localTopY + 1.8), new Point(padX + span, localTopY + 1.8));
        }

        const double amp = 1.65;
        var strandA = new StreamGeometry();
        var strandB = new StreamGeometry();
        using (var ca = strandA.Open())
        using (var cb = strandB.Open())
        {
            const int subSteps = 4;
            for (int c = 0; c <= cells * subSteps; c++)
            {
                double t = c / (double)subSteps;
                double x = startX + (t * Period);
                double phase = t * Math.PI * 2.0;
                double ya = localTopY + (Math.Sin(phase) * amp);
                double yb = localTopY - (Math.Sin(phase) * amp);
                if (c == 0)
                {
                    ca.BeginFigure(new Point(x, ya), false, false);
                    cb.BeginFigure(new Point(x, yb), false, false);
                }
                else
                {
                    ca.LineTo(new Point(x, ya), true, true);
                    cb.LineTo(new Point(x, yb), true, true);
                }
            }
        }
        strandA.Freeze();
        strandB.Freeze();

        var diamonds = new StreamGeometry();
        using (var cd = diamonds.Open())
        {
            for (int c = 0; c < cells; c++)
            {
                double kx = startX + ((c + 0.5) * Period);
                cd.BeginFigure(new Point(kx, localTopY - 1.15), true, true);
                cd.LineTo(new Point(kx + 1.15, localTopY), true, false);
                cd.LineTo(new Point(kx, localTopY + 1.15), true, false);
                cd.LineTo(new Point(kx - 1.15, localTopY), true, false);
            }
        }
        diamonds.Freeze();

        dc.DrawGeometry(null, RohanShadowPen, strandA);
        dc.DrawGeometry(null, RohanBraidPen, strandA);
        dc.DrawGeometry(null, RohanShadowPen, strandB);
        dc.DrawGeometry(null, RohanBraidPen, strandB);
        dc.DrawGeometry(RohanStudBrush, null, diamonds);

        DrawRohanClasp(dc, startX - 2, localTopY, dir: -1);
        DrawRohanClasp(dc, startX + (cells * Period) + 2, localTopY, dir: 1);
    }

    private static void DrawGondorRail(DrawingContext dc, double padX, double span, double startX, int cells, double localTopY, bool drawFrame)
    {
        if (drawFrame)
        {
            dc.DrawLine(GondorGroovePen, new Point(padX, localTopY), new Point(padX + span, localTopY));
            dc.DrawLine(GondorFramePen, new Point(padX, localTopY - 1.9), new Point(padX + span, localTopY - 1.9));
            dc.DrawLine(GondorFramePen, new Point(padX, localTopY + 1.9), new Point(padX + span, localTopY + 1.9));
        }

        var arches = new StreamGeometry();
        var stars = new StreamGeometry();
        using (var ca = arches.Open())
        using (var cs = stars.Open())
        {
            for (int c = 0; c < cells; c++)
            {
                double x0 = startX + (c * Period);
                double xm = x0 + (Period * 0.5);
                double x1 = x0 + Period;
                ca.BeginFigure(new Point(x0 + 1.5, localTopY + 1.4), false, false);
                ca.QuadraticBezierTo(new Point(xm, localTopY - 2.3), new Point(x1 - 1.5, localTopY + 1.4), true, true);

                // 4-point Elendil star diamond inside each arch
                cs.BeginFigure(new Point(xm, localTopY - 1.1), true, true);
                cs.LineTo(new Point(xm + 1.1, localTopY + 0.1), true, false);
                cs.LineTo(new Point(xm, localTopY + 1.3), true, false);
                cs.LineTo(new Point(xm - 1.1, localTopY + 0.1), true, false);
            }
        }
        arches.Freeze();
        stars.Freeze();

        dc.DrawGeometry(null, GondorArchPen, arches);
        dc.DrawGeometry(GondorStarBrush, null, stars);

        DrawWingClasp(dc, startX - 2, localTopY, dir: -1);
        DrawWingClasp(dc, startX + (cells * Period) + 2, localTopY, dir: 1);
    }

    private static void DrawMordorRail(DrawingContext dc, double padX, double span, double startX, int cells, double localTopY, bool drawFrame)
    {
        if (drawFrame)
        {
            dc.DrawLine(MordorGroovePen, new Point(padX, localTopY), new Point(padX + span, localTopY));
            dc.DrawLine(MordorFramePen, new Point(padX, localTopY - 1.9), new Point(padX + span, localTopY - 1.9));
            dc.DrawLine(MordorFramePen, new Point(padX, localTopY + 1.9), new Point(padX + span, localTopY + 1.9));
        }

        var teeth = new StreamGeometry();
        var runes = new StreamGeometry();
        using (var ct = teeth.Open())
        using (var cr = runes.Open())
        {
            for (int c = 0; c < cells; c++)
            {
                double x0 = startX + (c * Period);
                double xm = x0 + (Period * 0.5);
                double x1 = x0 + Period;
                ct.BeginFigure(new Point(x0, localTopY + 1.5), false, false);
                ct.LineTo(new Point(x0 + (Period * 0.25), localTopY - 1.5), true, false);
                ct.LineTo(new Point(xm, localTopY + 1.5), true, false);
                ct.LineTo(new Point(x0 + (Period * 0.75), localTopY - 1.5), true, false);
                ct.LineTo(new Point(x1, localTopY + 1.5), true, false);

                // Glowing ember rune slant
                cr.BeginFigure(new Point(xm - 2.2, localTopY + 1.1), false, false);
                cr.LineTo(new Point(xm + 1.4, localTopY - 1.2), true, false);
                cr.BeginFigure(new Point(xm + 0.5, localTopY + 0.8), true, true);
                cr.LineTo(new Point(xm + 1.5, localTopY + 0.1), true, false);
                cr.LineTo(new Point(xm + 2.5, localTopY + 0.8), true, false);
                cr.LineTo(new Point(xm + 1.5, localTopY + 1.5), true, false);
            }
        }
        teeth.Freeze();
        runes.Freeze();

        dc.DrawGeometry(null, MordorIronPen, teeth);
        dc.DrawGeometry(MordorEmberBrush, MordorEmberPen, runes);

        DrawSpikeClasp(dc, startX - 2, localTopY, dir: -1);
        DrawSpikeClasp(dc, startX + (cells * Period) + 2, localTopY, dir: 1);
    }

    private static void DrawDwarvesRail(DrawingContext dc, double padX, double span, double startX, int cells, double localTopY, bool drawFrame)
    {
        if (drawFrame)
        {
            dc.DrawLine(DwarvesGroovePen, new Point(padX, localTopY), new Point(padX + span, localTopY));
            dc.DrawLine(DwarvesFramePen, new Point(padX, localTopY - 1.9), new Point(padX + span, localTopY - 1.9));
            dc.DrawLine(DwarvesFramePen, new Point(padX, localTopY + 1.9), new Point(padX + span, localTopY + 1.9));
        }

        var fret = new StreamGeometry();
        var iceGems = new StreamGeometry();
        var violetGems = new StreamGeometry();
        using (var cf = fret.Open())
        using (var ci = iceGems.Open())
        using (var cv = violetGems.Open())
        {
            for (int c = 0; c < cells; c++)
            {
                double x0 = startX + (c * Period);
                double xm = x0 + (Period * 0.5);
                double x1 = x0 + Period;

                // Angular Khuzdul stepped geometric fretwork
                cf.BeginFigure(new Point(x0, localTopY + 1.4), false, false);
                cf.LineTo(new Point(x0 + 3.0, localTopY + 1.4), true, false);
                cf.LineTo(new Point(x0 + 3.0, localTopY - 1.4), true, false);
                cf.LineTo(new Point(x1 - 3.0, localTopY - 1.4), true, false);
                cf.LineTo(new Point(x1 - 3.0, localTopY + 1.4), true, false);
                cf.LineTo(new Point(x1, localTopY + 1.4), true, false);

                var cg = (c % 2 == 0) ? ci : cv;
                cg.BeginFigure(new Point(xm, localTopY - 1.0), true, true);
                cg.LineTo(new Point(xm + 1.2, localTopY + 0.1), true, false);
                cg.LineTo(new Point(xm, localTopY + 1.2), true, false);
                cg.LineTo(new Point(xm - 1.2, localTopY + 0.1), true, false);
            }
        }
        fret.Freeze();
        iceGems.Freeze();
        violetGems.Freeze();

        dc.DrawGeometry(null, DwarvesFretPen, fret);
        dc.DrawGeometry(DwarvesCrystalBrush, null, iceGems);
        dc.DrawGeometry(DwarvesVioletBrush, null, violetGems);

        DrawAnvilClasp(dc, startX - 2, localTopY, dir: -1);
        DrawAnvilClasp(dc, startX + (cells * Period) + 2, localTopY, dir: 1);
    }

    private static void DrawAnvilClasp(DrawingContext dc, double x, double y, int dir)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x, y - 2.3), false, false);
            c.LineTo(new Point(x + (dir * 5.0), y - 2.3), true, false);
            c.LineTo(new Point(x + (dir * 7.0), y - 0.8), true, false);
            c.LineTo(new Point(x + (dir * 7.0), y + 0.8), true, false);
            c.LineTo(new Point(x + (dir * 5.0), y + 2.3), true, false);
            c.LineTo(new Point(x, y + 2.3), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, DwarvesClaspPen, g);
    }

    private static void DrawRohanClasp(DrawingContext dc, double x, double y, int dir)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x, y - 2.4), false, false);
            c.BezierTo(new Point(x + (dir * 5.5), y - 2.4), new Point(x + (dir * 7.5), y + 2.4), new Point(x + (dir * 2.5), y + 2.4), true, true);
            c.BezierTo(new Point(x + (dir * 0.5), y + 2.4), new Point(x + (dir * 0.5), y), new Point(x + (dir * 3.5), y), true, true);
        }
        g.Freeze();
        dc.DrawGeometry(null, RohanClaspPen, g);
    }

    private static void DrawWingClasp(DrawingContext dc, double x, double y, int dir)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x, y), false, false);
            c.LineTo(new Point(x + (dir * 6.5), y - 2.5), true, false);
            c.LineTo(new Point(x + (dir * 4.0), y), true, false);
            c.LineTo(new Point(x + (dir * 6.5), y + 2.5), true, false);
            c.LineTo(new Point(x, y), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, GondorClaspPen, g);
    }

    private static void DrawSpikeClasp(DrawingContext dc, double x, double y, int dir)
    {
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new Point(x, y - 2.3), false, false);
            c.LineTo(new Point(x + (dir * 7.5), y), true, false);
            c.LineTo(new Point(x, y + 2.3), true, false);
        }
        g.Freeze();
        dc.DrawGeometry(null, MordorClaspPen, g);
    }

    private static Brush MakeSheenBrush(Color mid, Color hot)
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0.5),
            EndPoint = new Point(1, 0.5),
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, hot.R, hot.G, hot.B), 0.0));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0xB8, mid.R, mid.G, mid.B), 0.35));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0xF0, hot.R, hot.G, hot.B), 0.5));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0xB8, mid.R, mid.G, mid.B), 0.65));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, hot.R, hot.G, hot.B), 1.0));
        brush.Freeze();
        return brush;
    }

    private static Pen MakePen(Color color, double thickness)
    {
        var pen = new Pen(MakeBrush(color), thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    private static Brush MakeBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
